using System;
using System.Collections.Generic;
using System.Diagnostics;
using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace FastPathing
{
    /// <summary>
    /// Which movement grids does a move really invalidate?
    ///
    /// When a unit starts a move (or jumps, is displaced, dies, a building falls) the game sends RecomputePathingMessage with
    /// small rectangles around the places that changed, and every other unit runs Pathing.ResetPathGridIfTouching: each of its
    /// walk / sprint / backward grids is thrown away if PathNodeGrid.TouchesRectangle says the grid overlaps a rectangle.
    /// That test is a square of half-width 2 x MaxDistance around the grid origin -- twice the grid's own extent (the node
    /// array is sized maxDistance * 2 wide, i.e. +-MaxDistance, and GetPathNode refuses anything outside it).
    ///
    /// Tighter tests, from the grid's actual reached nodes, recorded when its build finishes:
    ///   box    -- axis-aligned box around every node the build created (reached or blocked), padded
    ///   circle -- farthest such node from the origin, padded; tested against the closest point of each rectangle
    ///   both   -- box first (four comparisons), circle only if the box touches
    /// Padding: a node is blocked by another unit only when both are in the same hex (PathNode.HasCollisionAt; CustomUnits only
    /// filters the actor list), so a change can only affect nodes within one hex (2 / sqrt(3) x hex spacing) of the changed
    /// spot, and newly reachable area must start next to an existing node (one diagonal step). Grids still building have no
    /// extent and use the game's test.
    ///
    /// Mode "vanilla" (default): the game decides; every test is evaluated and counted, and whenever a tighter test would have
    /// kept a grid the game resets, the old grid is fingerprinted and compared with its rebuild (MATCH = keeping it would have
    /// been right). Other modes apply the chosen test. Timing: each test is replayed over the recorded inputs at battle end.
    /// </summary>
    internal static class TouchTest
    {
        internal struct Extent { public float MinX, MaxX, MinZ, MaxZ, Ox, Oz, R2; }

        private struct Sample { public float Ox, Oz, Half; public Extent E; public Rect R; }

        private static readonly AccessTools.FieldRef<PathNodeGrid, PathNode[,]> f_nodes = AccessTools.FieldRefAccess<PathNodeGrid, PathNode[,]>("pathNodes");
        private static readonly AccessTools.FieldRef<PathNodeGrid, MoveType> f_moveType = AccessTools.FieldRefAccess<PathNodeGrid, MoveType>("moveType");
        private static readonly AccessTools.FieldRef<PathNodeGrid, AbstractActor> f_owner = AccessTools.FieldRefAccess<PathNodeGrid, AbstractActor>("owningActor");
        private static readonly AccessTools.FieldRef<PathNodeGrid, float> f_diag = AccessTools.FieldRefAccess<PathNodeGrid, float>("oneUnitDiag");
        private static readonly Func<Pathing, PathingCapabilitiesDef> g_caps =
            AccessTools.MethodDelegate<Func<Pathing, PathingCapabilitiesDef>>(AccessTools.PropertyGetter(typeof(Pathing), "PathingCaps"));
        private static readonly Action<Pathing, bool> s_locked =
            AccessTools.MethodDelegate<Action<Pathing, bool>>(AccessTools.PropertySetter(typeof(Pathing), nameof(Pathing.IsLockedToDest)));

        internal static bool Ready => f_nodes != null && f_moveType != null && f_owner != null && f_diag != null && g_caps != null && s_locked != null;

        // Cleared at battle end (CombatGameState_OnCombatGameDestroyed): plain dictionaries, never ConditionalWeakTable (strong on Boehm).
        private static readonly Dictionary<PathNodeGrid, Extent> Extents = new Dictionary<PathNodeGrid, Extent>();

        // Caller holds GridStats.Gate.
        internal static void Discard(PathNodeGrid grid) => Extents.Remove(grid);

        private const int MaxSamples = 100000;
        private static readonly List<Sample> Samples = new List<Sample>(4096);

        private static readonly MoveType[] Types = { MoveType.Walking, MoveType.Sprinting, MoveType.Backward };

        // counters per battle, index by move type slot (0 walk, 1 sprint, 2 backward)
        private sealed class Counts
        {
            public long Checks, NoExtent, Vanilla, Box, Circle, Both, Applied;
            public long DoneThisRound, OtherPhase, MidBuild;
            public long VerifyStarted, Match, Mismatch, Dropped;
        }
        private static readonly Counts[] C = { new Counts(), new Counts(), new Counts() };
        private static long Calls; private static double CallMs, ExtentMs; private static long ExtentScans, ExtentNodes;

        private static int Slot(MoveType mt) => mt == MoveType.Sprinting ? 1 : mt == MoveType.Backward ? 2 : 0;

        // ---- the tests (pure; also replayed for timing) ----

        internal static bool VanillaTouch(float ox, float oz, float half, Rect r) =>
            Rect.MinMaxRect(ox - half, oz - half, ox + half, oz + half).Overlaps(r);

        internal static bool BoxTouch(Extent e, Rect r) =>
            r.xMin <= e.MaxX && r.xMax >= e.MinX && r.yMin <= e.MaxZ && r.yMax >= e.MinZ;

        internal static bool CircleTouch(Extent e, Rect r)
        {
            float cx = e.Ox < r.xMin ? r.xMin : (e.Ox > r.xMax ? r.xMax : e.Ox);
            float cz = e.Oz < r.yMin ? r.yMin : (e.Oz > r.yMax ? r.yMax : e.Oz);
            float dx = cx - e.Ox, dz = cz - e.Oz;
            return dx * dx + dz * dz <= e.R2;
        }

        internal static bool BothTouch(Extent e, Rect r) => BoxTouch(e, r) && CircleTouch(e, r);

        // ---- extent, recorded when a build finishes ----

        internal static void BuildFinished(PathNodeGrid g)
        {
            var sw = Stopwatch.StartNew();
            var nodes = f_nodes(g);
            var owner = f_owner(g);
            if (nodes == null || owner?.Combat == null) return;
            float ox = g.WorldPosOrigin.x, oz = g.WorldPosOrigin.z;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, r2 = 0f;
            int n = 0, w = nodes.GetLength(0), d = nodes.GetLength(1);
            for (int x = 0; x < w; x++)
                for (int z = 0; z < d; z++)
                {
                    var p = nodes[x, z];
                    if (p == null) continue;
                    n++;
                    float px = p.Position.x, pz = p.Position.z;
                    if (px < minX) minX = px; if (px > maxX) maxX = px;
                    if (pz < minZ) minZ = pz; if (pz > maxZ) maxZ = pz;
                    float dx = px - ox, dz = pz - oz, dd = dx * dx + dz * dz;
                    if (dd > r2) r2 = dd;
                }
            if (n == 0) return;
            float hex = owner.Combat.Constants.MoveConstants.ExperimentalGridDistance;
            float pad = hex * 1.1547f + f_diag(g) + 0.5f; // same hex (2/sqrt3 x spacing) + one step + rounding slack
            float r = Mathf.Sqrt(r2) + pad;
            Extents[g] = new Extent { MinX = minX - pad, MaxX = maxX + pad, MinZ = minZ - pad, MaxZ = maxZ + pad, Ox = ox, Oz = oz, R2 = r * r };
            ExtentScans++; ExtentNodes += n; ExtentMs += sw.Elapsed.TotalMilliseconds;

        }

        /// <summary>Any reset of a grid: its extent is gone; a pending verify survives only its own (armed) reset.</summary>
        internal static void GridReset(PathNodeGrid g)
        {
            lock (GridStats.Gate) GridResetLocked(g);
        }

        private static void GridResetLocked(PathNodeGrid g)
        {
            if (InShadow) return; // a private verification copy, not the unit's grid
            PathOrder.GridReset(f_owner(g)?.Pathing);
            if (Core.Settings.TouchTest == null) return;
            if (g.OpenCount > 0) C[Slot(f_moveType(g))].MidBuild++; // thrown away before it finished
            Extents.Remove(g);
        }

        /// <summary>True on this thread while a private verification copy is being built: every bookkeeping hook ignores it.</summary>
        [ThreadStatic] internal static bool InShadow;

        private struct VerifyItem { public int T; public KeyValuePair<int, ulong> Before; public Vector3 Origin; public float Max, Angle; }
        [ThreadStatic] private static List<VerifyItem> _verify;

        /// <summary>A tight test kept a grid the game resets: build a private copy now (same unit, origin, distance, current world)
        /// and compare it with the grid the tight test would have kept. Main thread, outside GridStats.Gate (lock order).</summary>
        private static void VerifyNow(Pathing pathing, AbstractActor actor, Vector3 origin, float beginAngle, VerifyItem v)
        {
            var mt = Types[v.T];
            var c = C[v.T];
            var shadow = new PathNodeGrid(actor);
            InShadow = true;
            try
            {
                shadow.ResetPathGrid(origin, beginAngle, g_caps(pathing), v.Max, mt);
                if (shadow.WorldPosOrigin != v.Origin || Mathf.Abs(Mathf.DeltaAngle(shadow.StartAngle, v.Angle)) > 0.01f) { c.Dropped++; return; } // not the same grid
                while (shadow.UpdateBuild(100000) >= 100000) { }
            }
            finally { InShadow = false; }
            var after = KeepGrid.Fingerprint(shadow);
            lock (GridStats.Gate)
            {
                if (after.Value == v.Before.Value) c.Match++;
                else
                {
                    c.Mismatch++;
                    Log.Info($"touch verify {actor.DisplayName} {mt}: MISMATCH (kept {v.Before.Key:N0} nodes, fresh build {after.Key:N0}): a tight test would have kept a stale grid");
                }
            }
        }

        // ---- the decision ----

        /// <summary>Returns true to let the game's ResetPathGridIfTouching run (vanilla mode), false when it was done here.</summary>
        // Lock order everywhere: a unit's Pathing lock, then GridStats.Gate. So grids are reset only after Gate is released.
        [ThreadStatic] private static List<int> _toReset;

        internal static bool Decide(Pathing pathing, List<Rect> rects, Vector3 origin, float beginAngle, AbstractActor actor)
        {
            var toReset = _toReset ?? (_toReset = new List<int>(3));
            toReset.Clear();
            var verify = _verify ?? (_verify = new List<VerifyItem>(3));
            verify.Clear();
            bool runGame;
            lock (GridStats.Gate) runGame = DecideLocked(pathing, rects, origin, beginAngle, actor, toReset, verify);
            foreach (var v in verify)
                try { VerifyNow(pathing, actor, origin, beginAngle, v); } catch (Exception e) { Log.Error("touch verify failed", e); }
            if (toReset.Count > 0)
            {
                foreach (int t in toReset)
                {
                    float max = Types[t] == MoveType.Sprinting ? actor.MaxSprintDistance : Types[t] == MoveType.Backward ? actor.MaxBackwardDistance : actor.MaxWalkDistance;
                    pathing.getGrid(Types[t]).ResetPathGrid(origin, beginAngle, g_caps(pathing), max, Types[t]);
                }
                s_locked(pathing, false);
                actor.Combat.PathingManager.AddPathing(pathing);
            }
            return runGame;
        }

        private static bool DecideLocked(Pathing pathing, List<Rect> rects, Vector3 origin, float beginAngle, AbstractActor actor, List<int> toReset, List<VerifyItem> verifyList)
        {
            var sw = Stopwatch.StartNew();
            string mode = Core.Settings.TouchTest ?? "vanilla";
            bool apply = mode != "vanilla";
            Calls++;
            var combat = actor.Combat;
            bool done = actor.HasActivatedThisRound;
            bool otherPhase = combat?.TurnDirector != null && actor.Initiative != combat.TurnDirector.CurrentPhase;

            for (int t = 0; t < Types.Length; t++)
            {
                var g = pathing.getGrid(Types[t]);
                if (g == null) continue;
                var c = C[t];
                c.Checks++;
                float half = g.MaxDistance * 2f;
                bool hasExtent = Extents.TryGetValue(g, out var e);
                bool van = false, box = false, cir = false, both = false;
                for (int i = 0; i < rects.Count; i++)
                {
                    var r = rects[i];
                    if (VanillaTouch(g.WorldPosOrigin.x, g.WorldPosOrigin.z, half, r)) van = true;
                    if (hasExtent)
                    {
                        bool b = BoxTouch(e, r), ci = CircleTouch(e, r);
                        box |= b; cir |= ci; both |= b && ci;
                        if (Samples.Count < MaxSamples)
                            Samples.Add(new Sample { Ox = g.WorldPosOrigin.x, Oz = g.WorldPosOrigin.z, Half = half, E = e, R = r });
                    }
                }
                if (!hasExtent) { c.NoExtent++; box = cir = both = van; }
                if (van) { c.Vanilla++; if (done) c.DoneThisRound++; if (otherPhase) c.OtherPhase++; }
                if (box) c.Box++;
                if (cir) c.Circle++;
                if (both) c.Both++;

                bool chosen = mode == "box" ? box : mode == "circle" ? cir : mode == "both" ? both : van;
                // A tight test would keep a grid the game throws away: compare the old grid with the rebuild.
                bool verify = van && !both && hasExtent && c.VerifyStarted < Core.Settings.VerifyTouch;
                if (verify)
                {
                    c.VerifyStarted++;
                    verifyList.Add(new VerifyItem { T = t, Before = KeepGrid.Fingerprint(g), Origin = g.WorldPosOrigin, Max = g.MaxDistance, Angle = g.StartAngle });
                }
                if (apply && chosen)
                {
                    toReset.Add(t); // done by Decide after the lock is released
                    c.Applied++;
                }
            }
            CallMs += sw.Elapsed.TotalMilliseconds;
            return !apply;
        }

        // ---- timing: replay every test over the recorded inputs ----

        private static string Bench()
        {
            int n = Samples.Count;
            if (n == 0) return "no samples";
            var arr = Samples.ToArray();
            int reps = Math.Max(1, 4000000 / n);
            // direct calls, no delegate in the inner loop; the hit count keeps the work observable
            double Loop(int which)
            {
                int hits = 0;
                var sw = Stopwatch.StartNew();
                for (int k = 0; k < reps; k++)
                    for (int i = 0; i < arr.Length; i++)
                    {
                        bool h;
                        switch (which)
                        {
                            case 0: h = VanillaTouch(arr[i].Ox, arr[i].Oz, arr[i].Half, arr[i].R); break;
                            case 1: h = BoxTouch(arr[i].E, arr[i].R); break;
                            case 2: h = CircleTouch(arr[i].E, arr[i].R); break;
                            default: h = BothTouch(arr[i].E, arr[i].R); break;
                        }
                        if (h) hits++;
                    }
                double ns = sw.Elapsed.TotalMilliseconds * 1e6 / ((double)reps * n);
                if (hits == int.MinValue) Log.Info(".");
                return ns;
            }
            Loop(0); Loop(1); Loop(2); Loop(3); // JIT + cache warm-up
            double baseline = BaselineLoop(arr, reps);
            // two rounds in alternating order; report the faster of each (less noise from the game's other threads)
            double v = Loop(0), b = Loop(1), c = Loop(2), bc = Loop(3);
            v = Math.Min(v, Loop(0)); bc = Math.Min(bc, Loop(3)); c = Math.Min(c, Loop(2)); b = Math.Min(b, Loop(1));
            return $"{n:N0} recorded tests x {reps} reps: vanilla {v:0.0} ns, box {b:0.0} ns, circle {c:0.0} ns, box-then-circle {bc:0.0} ns " +
                   $"(loop overhead {baseline:0.0} ns included in each)";
        }

        private static double BaselineLoop(Sample[] arr, int reps)
        {
            int hits = 0;
            var sw = Stopwatch.StartNew();
            for (int k = 0; k < reps; k++)
                for (int i = 0; i < arr.Length; i++) if (arr[i].R.xMin > float.MaxValue) hits++;
            double ns = sw.Elapsed.TotalMilliseconds * 1e6 / ((double)reps * arr.Length);
            if (hits == int.MinValue) Log.Info(".");
            return ns;
        }

        internal static string Summary()
        {
            lock (GridStats.Gate) return SummaryLocked();
        }

        private static string SummaryLocked()
        {
            var sb = new System.Text.StringBuilder();
            string[] names = { "Walking", "Sprinting", "Backward" };
            for (int t = 0; t < 3; t++)
            {
                var c = C[t];
                if (c.Checks == 0) continue;
                sb.Append($"\n  {names[t]}: {c.Checks:N0} grid checks ({c.NoExtent:N0} still building, game's test used); resets: game {c.Vanilla:N0}, " +
                          $"box {c.Box:N0}, circle {c.Circle:N0}, box-then-circle {c.Both:N0}; applied {c.Applied:N0}. " +
                          $"Of the game's resets: {c.DoneThisRound:N0} for units already done this round, {c.OtherPhase:N0} for units outside the current phase. " +
                          $"Thrown away mid-build: {c.MidBuild:N0}. Verify: {c.VerifyStarted:N0} started, {c.Match:N0} MATCH, {c.Mismatch:N0} MISMATCH, {c.Dropped:N0} not comparable (unit turned or moved)");
            }
            sb.Append($"\n  decision cost: {Calls:N0} calls, {CallMs:0.0} ms total ({(Calls > 0 ? CallMs * 1000 / Calls : 0):0.0} us/call incl. Stopwatch); " +
                      $"extent scans: {ExtentScans:N0}, {ExtentNodes:N0} nodes, {ExtentMs:0.0} ms total ({(ExtentScans > 0 ? ExtentMs * 1000 / ExtentScans : 0):0.0} us/grid)");
            try { sb.Append("\n  test timing: " + Bench()); } catch (Exception e) { sb.Append("\n  test timing failed: " + e.Message); }
            return sb.ToString();
        }

        internal static void Reset()
        {
            Extents.Clear(); Samples.Clear();
            for (int t = 0; t < 3; t++) C[t] = new Counts();
            Calls = 0; CallMs = ExtentMs = 0; ExtentScans = ExtentNodes = 0;
        }
    }

    [HarmonyPatch(typeof(Pathing), nameof(Pathing.ResetPathGridIfTouching))]
    internal static class Pathing_ResetPathGridIfTouching
    {
        public static bool Prepare() => Core.Settings.TouchTest != null && TouchTest.Ready;

        [HarmonyPriority(Priority.Last)] // after CustomUnits' two prefixes (caps fix-up, stored-path clear), which always continue
        public static bool Prefix(ref bool __runOriginal, Pathing __instance, List<Rect> Rectangles, Vector3 origin, float beginAngle, AbstractActor actor)
        {
            if (!__runOriginal || Rectangles == null || actor == null) return true;
            try { return TouchTest.Decide(__instance, Rectangles, origin, beginAngle, actor); }
            catch (Exception e) { Log.Error("touch test failed; leaving it to the game", e); return true; }
        }
    }

    [HarmonyPatch(typeof(PathNodeGrid), nameof(PathNodeGrid.ResetPathGrid))]
    internal static class PathNodeGrid_ResetPathGrid
    {
        public static bool Prepare() => (Core.Settings.TouchTest != null || Core.Settings.PathOrder) && TouchTest.Ready;
        public static void Prefix(PathNodeGrid __instance)
        {
            try { TouchTest.GridReset(__instance); } catch (Exception e) { Log.Error("touch test reset hook failed", e); }
        }
    }
}
