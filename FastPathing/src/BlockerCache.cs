using System;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace FastPathing
{
    /// <summary>
    /// PathNodeGrid.FindBlockerBetween(from, to) asks whether the ground between two map cells is too steep to cross: a
    /// Bresenham line between the cells, the height of every cell on it and of the 8 cells around its end, against the
    /// grid's maxGrade. Its answer depends only on the map's cell heights, the two cell indices and maxGrade (cellDelta and
    /// cellDeltaDiag are constants). Grid builds ask it twice per step (FindBlockerReciprocal), ~10 million times in a
    /// 6-round BTA fight (profiled 2026-11-21: the largest single cost of a grid build).
    ///
    /// Second version. The first (2026-11-19: a lock, nested Dictionaries, two allocations per call) was correct but slower
    /// than the ~1 us check it replaced. This one is one packed 64-bit entry per answer in a fixed open-addressing array:
    ///   bits  0-55  from X, from Z, to X, to Z (14 bits each, cell index + 4096)
    ///   bits 56-58  maxGrade slot (up to 7 distinct climb limits per battle)
    ///   bit  60     the answer (blocked)
    ///   bit  62     occupied
    /// A lookup reads packed slots and an insert uses Interlocked.CompareExchange. On Windows the 16 MiB table can
    /// occupy its own virtual-memory region. Map and height changes retire the old table, and teardown clears the
    /// current table. Active lookups or stores keep a retired region alive until they finish touching its slots.
    ///
    /// The game's own answer is stored (postfix before CustomUnits', whose "unaffected pathing" override still applies on
    /// top). For the first VerifyHits hits per battle the game's check runs anyway and is compared.
    /// </summary>
    internal static class BlockerCache
    {
        private static readonly AccessTools.FieldRef<PathNodeGrid, CombatGameState> f_combat = SafeRef<CombatGameState>("combat");
        private static readonly AccessTools.FieldRef<PathNodeGrid, float> f_maxGrade = SafeRef<float>("maxGrade");
        private static readonly AccessTools.FieldRef<PathNodeGrid, MapMetaData> f_map = SafeRef<MapMetaData>("mapMetaData");

        public static bool Ready => f_combat != null && f_maxGrade != null && f_map != null;

        private static AccessTools.FieldRef<PathNodeGrid, T> SafeRef<T>(string name)
        {
            try { return AccessTools.FieldRefAccess<PathNodeGrid, T>(name); } catch { return null; }
        }

        private const int Bits = 21;
        private const int SlotCount = 1 << Bits;
        private const int SlotBytes = SlotCount * sizeof(long);
        private const int Probe = 16;
        private const long KeyMask = (1L << 59) - 1;     // coordinates + grade slot
        private const long Answer = 1L << 60;
        private const long Occupied = 1L << 62;

        private sealed class Table
        {
            public readonly long[] ManagedSlots;
            public readonly NativeBlockerSlots NativeSlots;
            public readonly MapMetaData Map;
            public readonly int HeightsVersion;
            public readonly float[] Grades = new float[7];
            public int GradeCount;
            public int Entries;
            public Table(MapMetaData map, int heights)
            {
                Map = map;
                HeightsVersion = heights;
                if (Core.Settings.NativeBlockerCache) NativeSlots = NativeBlockerSlots.Allocate(SlotBytes);
                if (NativeSlots == null) ManagedSlots = new long[SlotCount];
            }
        }

        private static volatile Table _table;
        private static int _heightsVersion;
        private static readonly object TableGate = new object();
        private static readonly object GradeGate = new object();

        // per-battle statistics (plain increments: counts, not synchronisation)
        internal static long Calls, Hits, Misses, Uncached, Verified, Mismatches, Clears, Full;

        internal static void HeightsChanged() => Interlocked.Increment(ref _heightsVersion);

        internal static void Clear()
        {
            lock (TableGate)
            {
                var old = _table;
                _table = null;
                Retire(old);
            }
        }

        private static void Retire(Table table)
        {
            if (table == null) return;
            if (table.Entries > 0) Clears++;
            table.NativeSlots?.Dispose();
        }

        private static Table Current(MapMetaData map)
        {
            var t = _table;
            int heights = Volatile.Read(ref _heightsVersion);
            if (t != null && ReferenceEquals(t.Map, map) && t.HeightsVersion == heights) return t;
            lock (TableGate)
            {
                t = _table;
                heights = Volatile.Read(ref _heightsVersion);
                if (t != null && ReferenceEquals(t.Map, map) && t.HeightsVersion == heights) return t;

                var next = new Table(map, heights);
                _table = next;
                Retire(t);
                return next;
            }
        }

        private static int GradeSlot(Table t, float grade)
        {
            int n = Volatile.Read(ref t.GradeCount);
            for (int i = 0; i < n; i++) if (t.Grades[i] == grade) return i;
            lock (GradeGate)
            {
                for (int i = 0; i < t.GradeCount; i++) if (t.Grades[i] == grade) return i;
                if (t.GradeCount >= t.Grades.Length) return -1;
                t.Grades[t.GradeCount] = grade;
                Volatile.Write(ref t.GradeCount, t.GradeCount + 1);
                return t.GradeCount - 1;
            }
        }

        private static long Key(Point a, Point b, int slot)
        {
            int ax = a.X + 4096, az = a.Z + 4096, bx = b.X + 4096, bz = b.Z + 4096;
            if (((ax | az | bx | bz) & ~0x3FFF) != 0) return -1; // outside the packable range: don't cache
            return (long)ax | ((long)az << 14) | ((long)bx << 28) | ((long)bz << 42) | ((long)slot << 56);
        }

        private static int Home(long key) => (int)((ulong)(key * unchecked((long)0x9E3779B97F4A7C15UL)) >> (64 - Bits));

        /// <summary>0 = not cached, 1 = not blocked, 2 = blocked.</summary>
        private static unsafe int Find(Table table, long key)
        {
            var native = table.NativeSlots;
            if (native == null)
                fixed (long* slots = table.ManagedSlots) return Find(slots, key);

            if (!native.TryAcquire()) return 0;
            try { return Find((long*)native.DangerousGetHandle(), key); }
            finally { native.DangerousRelease(); }
        }

        private static unsafe int Find(long* s, long key)
        {
            const int mask = SlotCount - 1;
            int i = Home(key);
            for (int p = 0; p < Probe; p++, i = (i + 1) & mask)
            {
                long e = Volatile.Read(ref s[i]);
                if (e == 0) return 0;
                if ((e & KeyMask) == key) return (e & Answer) != 0 ? 2 : 1;
            }
            return 0;
        }

        private static unsafe void Store(Table table, long key, bool blocked, bool overwrite)
        {
            var native = table.NativeSlots;
            if (native == null)
            {
                fixed (long* slots = table.ManagedSlots) Store(slots, table, key, blocked, overwrite);
                return;
            }

            if (!native.TryAcquire()) return;
            try { Store((long*)native.DangerousGetHandle(), table, key, blocked, overwrite); }
            finally { native.DangerousRelease(); }
        }

        private static unsafe void Store(long* s, Table t, long key, bool blocked, bool overwrite)
        {
            long entry = key | Occupied | (blocked ? Answer : 0);
            const int mask = SlotCount - 1;
            int i = Home(key);
            for (int p = 0; p < Probe; p++, i = (i + 1) & mask)
            {
                long e = Volatile.Read(ref s[i]);
                if (e == 0)
                {
                    long was = Interlocked.CompareExchange(ref s[i], entry, 0);
                    if (was == 0) { Interlocked.Increment(ref t.Entries); return; }
                    e = was; // another thread took the slot: check what it holds
                }
                if ((e & KeyMask) == key)
                {
                    if (overwrite) Interlocked.CompareExchange(ref s[i], entry, e);
                    return;
                }
            }
            Full++;
        }

        /// <summary>What the prefix hands the postfix (a struct: no allocation).</summary>
        internal struct State
        {
            public object Table; // the table the key was made for (a replaced table's results are discarded)
            public long Key;    // 0 = nothing to do
            public byte Mode;   // 1 store a miss, 2 verify a hit
            public bool Expected;
        }

        internal static bool ReserveVerification(int limit)
        {
            for (long count = Interlocked.Read(ref Verified); count < limit; count = Interlocked.Read(ref Verified))
                if (Interlocked.CompareExchange(ref Verified, count + 1, count) == count) return true;
            return false;
        }

        /// <summary>Prefix body. Returns false (skip the game's check) with result set on an unverified hit.</summary>
        internal static bool Before(PathNodeGrid grid, Vector3 from, Vector3 to, ref bool result, out State state)
        {
            state = default;
            // A private verification build must get the game's original answer at every edge.
            if (TouchTest.InShadow) return true;
            var map = f_combat(grid)?.MapMetaData;
            if (map == null) return true;
            Calls++;
            var t = Current(map);
            int slot = GradeSlot(t, f_maxGrade(grid));
            long key = slot < 0 ? -1 : Key(map.GetIndex(from), map.GetIndex(to), slot);
            if (key < 0) { Uncached++; return true; }
            int known = Find(t, key);
            if (known != 0)
            {
                if (Core.Settings.VerifyHits > 0 && ReserveVerification(Core.Settings.VerifyHits))
                {
                    state = new State { Table = t, Key = key, Mode = 2, Expected = known == 2 };
                    return true; // the game's check runs too; compared in After
                }
                Hits++;
                f_map(grid) = map; // the only side effect of the game's method that outlives it
                result = known == 2;
                return false;
            }
            Misses++;
            state = new State { Table = t, Key = key, Mode = 1 };
            return true;
        }

        /// <summary>Postfix body, before other mods' postfixes: sees the game's own answer.</summary>
        internal static void After(bool result, State state)
        {
            if (state.Mode == 0) return;
            var t = state.Table as Table;
            if (t == null || !ReferenceEquals(t, _table)) return; // the map or heights changed during the call: drop it
            if (state.Mode == 1) { Store(t, state.Key, result, overwrite: false); return; }
            if (result != state.Expected)
            {
                if (Interlocked.Increment(ref Mismatches) <= 20)
                    Log.Info($"MISMATCH key {state.Key:X}: remembered {state.Expected}, the game says {result}");
                Store(t, state.Key, result, overwrite: true); // trust the game
            }
        }

        internal static string Summary()
        {
            var t = _table;
            return $"{Calls:N0} checks: {Hits:N0} answered from the cache, {Misses:N0} computed and stored, {Uncached:N0} uncacheable, " +
                   $"{Verified:N0} hits verified against the game with {Mismatches} mismatch(es); {Clears} clear(s), " +
                   $"{(t?.Entries ?? 0):N0} entries at the end ({(t?.GradeCount ?? 0)} climb limits), {Full:N0} inserts dropped (probe limit); " +
                   $"storage: {(t == null ? "none" : t.NativeSlots != null ? "native" : "managed")}";
        }

        internal static void ResetStats() { Calls = Hits = Misses = Uncached = Verified = Mismatches = Clears = Full = 0; }
    }

    [HarmonyPatch(typeof(PathNodeGrid), nameof(PathNodeGrid.FindBlockerBetween), new[] { typeof(Vector3), typeof(Vector3) })]
    internal static class PathNodeGrid_FindBlockerBetween
    {
        public static bool Prepare() => Core.Settings.CacheBlockerChecks;

        private static volatile bool _compatible;

        // HarmonyX rebuilds this wrapper when any participating mod changes its patches. Audit that
        // composition at patch time so even cache-only play pays only a flag read per slope check.
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            _compatible = false;
            BlockerCache.Clear();
            var patches = Harmony.GetPatchInfo(__originalMethod);
            if (patches != null)
            {
                var postfixes = PatchProcessor.GetSortedPatchMethods(__originalMethod, patches.Postfixes.ToArray());
                _compatible = IsCompatible(patches, postfixes);
            }
            if (!_compatible) Log.Info("terrain blocker cache disabled for this patch composition");
            return instructions;
        }

        internal static bool IsCompatible(Patches patches, List<MethodInfo> postfixes)
        {
            var ours = typeof(PathNodeGrid_FindBlockerBetween);
            if (patches.Prefixes.Count != 1 || patches.Prefixes[0].PatchMethod.DeclaringType != ours ||
                patches.Transpilers.Count != 1 || patches.Transpilers[0].PatchMethod.DeclaringType != ours ||
                patches.Finalizers.Count != 0 || patches.ILManipulators.Count != 0 ||
                postfixes.Count == 0 || postfixes[0].DeclaringType != ours) return false;
            // This CustomUnits postfix only overrides the final answer for an unaffected actor;
            // it must run on both hits and misses, after we have stored the underlying slope result.
            return postfixes.Skip(1).All(method => method.Name == "Postfix" &&
                method.DeclaringType?.FullName == "CustomUnits.PathNodeGrid_FindBlockerBetween" &&
                method.DeclaringType.Assembly.GetName().Name == "CustomUnits");
        }

        [HarmonyPriority(Priority.First)]
        public static bool Prefix(PathNodeGrid __instance, Vector3 from, Vector3 to, ref bool __result, out BlockerCache.State __state)
        {
            if (!_compatible) { __state = default; return true; }
            try { return BlockerCache.Before(__instance, from, to, ref __result, out __state); }
            catch (Exception e) { __state = default; Log.Error("blocker cache lookup failed; using the game's check", e); return true; }
        }

        // Priority.First among postfixes: runs before CustomUnits' postfix, so it records the game's own answer.
        [HarmonyPriority(Priority.First)]
        public static void Postfix(bool __result, BlockerCache.State __state)
        {
            try { BlockerCache.After(__result, __state); }
            catch (Exception e) { Log.Error("blocker cache store failed", e); }
        }
    }

    [HarmonyPatch(typeof(MapTerrainDataCell), nameof(MapTerrainDataCell.UpdateCachedValues))]
    internal static class MapTerrainDataCell_UpdateCachedValues
    {
        public static bool Prepare() => Core.Settings.CacheBlockerChecks;
        public static void Postfix() => BlockerCache.HeightsChanged();
    }
}
