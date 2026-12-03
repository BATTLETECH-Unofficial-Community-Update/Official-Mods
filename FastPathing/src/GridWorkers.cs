using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using UnityEngine;

namespace FastPathing
{
    /// <summary>
    /// Build bounded slices of private movement grids in parallel. The game thread prepares the whole
    /// batch before releasing workers and waits for every slice before returning to combat. Actor movement,
    /// building destruction and map updates therefore cannot interleave with HBS grid reads.
    /// </summary>
    internal static class GridWorkers
    {
        internal sealed class Entry { public int Gen; public Job Job; public bool MainOnly; public int MainGen = -1; }

        internal sealed class Job
        {
            public Pathing P; public Entry E; public int Gen;
            public PathNodeGrid[] Grids;
            public List<AbstractActor> Actors;
            public BehaviorVariableValue Route;
            public int GridIndex;
            public double CpuMs;
            public Exception Error;
        }

        private static readonly MoveType[] Types = { MoveType.Walking, MoveType.Sprinting, MoveType.Backward };
        private static readonly Action<Pathing, PathNodeGrid>[] SetGrid =
        {
            Setter("WalkingGrid"), Setter("SprintingGrid"), Setter("BackwardGrid"),
        };
        private static Action<Pathing, PathNodeGrid> Setter(string prop)
        {
            var m = AccessTools.PropertySetter(typeof(Pathing), prop);
            return m == null ? null : AccessTools.MethodDelegate<Action<Pathing, PathNodeGrid>>(m);
        }
        private static readonly Func<Pathing, PathingCapabilitiesDef> GetCaps =
            AccessTools.MethodDelegate<Func<Pathing, PathingCapabilitiesDef>>(AccessTools.PropertyGetter(typeof(Pathing), "PathingCaps"));

        [ThreadStatic] internal static bool IsWorker;
        [ThreadStatic] internal static Job Current;

        private static readonly object QueueGate = new object();
        private static readonly Queue<Job> Queue = new Queue<Job>();
        private static readonly List<Job> Batch = new List<Job>();
        private static readonly List<Thread> Threads = new List<Thread>();
        private static bool _stopping;
        private static int _outstanding;

        // main thread only
        private static readonly Dictionary<Pathing, Entry> Entries = new Dictionary<Pathing, Entry>();

        internal static long Dispatched, Accepted, Dropped, Failed, MainOnlyBuilds, Waits, VerifyMatch, VerifyMismatch, Chunks;
        internal static double WorkerMs;

        private static PathingManager _manager;

        internal static bool Owns(PathingManager manager) => ReferenceEquals(_manager, manager);

        internal static bool OnFor(PathingManager manager) => Owns(manager) && EnsureResolved();

        internal static void Begin(PathingManager manager)
        {
            Stop("new combat");
            if (manager == null) return;
            _manager = manager;
            try
            {
                StartWorkers();
            }
            catch (Exception e)
            {
                Stop("worker startup failure");
                Log.Error("grid workers could not start; using main-thread pathing", e);
            }
        }
        private static bool _resolved, _disabled;

        private static bool EnsureResolved()
        {
            if (_resolved) return !_disabled;
            _resolved = true;
            _disabled = true; // resolving or installing a compatibility hook can throw
            bool setters = SetGrid[0] != null && SetGrid[1] != null && SetGrid[2] != null && GetCaps != null;
            if (!setters || !CacMask.Resolve() || !Snap.Ready || !Snap.RedirectsMatched
                || !BresenhamLineUtil_BresenhamLine.Redirected || !MashupCollision.Install() || !PatchAudit.Clean())
            {
                Log.Info("worker threads off: a required hook was not found, or an unaudited mod patches the grid build (see above)");
                return false;
            }
            _disabled = false;
            Log.Info($"worker threads active (CAC design-mask correction {(CacMask.Present ? "on" : "not needed")})");
            return true;
        }

        private static void StartWorkers()
        {
            int n = Core.Settings.WorkerThreads;
            _stopping = false;
            for (int i = 0; i < n; i++)
            {
                var t = new Thread(Run) { IsBackground = true, Name = "FastPathing grid worker " + i, Priority = System.Threading.ThreadPriority.Normal };
                t.Start();
                Threads.Add(t);
            }
            Log.Info($"worker threads: {n}, chunk {Core.Settings.WorkerChunk} nodes (experimental)");
        }

        private static Entry EntryFor(Pathing p)
        {
            if (!Entries.TryGetValue(p, out var e)) Entries[p] = e = new Entry();
            return e;
        }

        internal static void Reset(Pathing p)
        {
            if (_manager == null || _disabled || p == null) return;
            var entry = EntryFor(p);
            entry.Gen++;
            Discard(entry);
        }

        private static void Discard(Entry entry)
        {
            if (entry.Job == null) return;
            foreach (var grid in entry.Job.Grids) GridStats.Discard(grid);
            entry.Job = null;
            Dropped++;
        }

        /// <summary>Main thread: private grids reset from the unit's current state (hooks skip them: TouchTest.InShadow).</summary>
        private static PathNodeGrid[] PrivateGrids(Pathing p)
        {
            var a = p.OwningActor;
            var caps = GetCaps(p);
            var grids = new PathNodeGrid[3];
            TouchTest.InShadow = true;
            try
            {
                for (int t = 0; t < 3; t++)
                {
                    var g = new PathNodeGrid(a);
                    float max = t == 1 ? a.MaxSprintDistance : t == 2 ? a.MaxBackwardDistance : a.MaxWalkDistance;
                    g.ResetPathGrid(a.CurrentPosition, a.CurrentRotation.eulerAngles.y, caps, max, Types[t]);
                    grids[t] = g;
                }
            }
            finally { TouchTest.InShadow = false; }
            // The game's own reset may have used a different origin/facing (e.g. a reset at the move destination). Only publish
            // grids that match what the live grids were reset to.
            for (int t = 0; t < 3; t++)
            {
                var live = p.getGrid(Types[t]);
                if (live == null || grids[t].WorldPosOrigin != live.WorldPosOrigin ||
                    Mathf.Abs(Mathf.DeltaAngle(grids[t].StartAngle, live.StartAngle)) > 0.01f ||
                    Mathf.Abs(live.MaxDistance - grids[t].MaxDistance) > 0.001f) return null;
            }
            return grids;
        }

        private static bool HasPatrolRoute(Pathing p)
        {
            var tree = p.OwningActor.BehaviorTree;
            return tree != null && !string.IsNullOrEmpty(Snap.ReadRoute(tree)?.StringVal);
        }

        private static bool JobIsCurrent(Job job)
        {
            return job.Gen == job.E.Gen && !job.P.OwningActor.IsDead &&
                HasPatrolRoute(job.P) == !string.IsNullOrEmpty(job.Route.StringVal);
        }

        private static Job PrepareJob(Pathing p, Entry entry)
        {
            if (entry.Job != null && !JobIsCurrent(entry.Job)) Discard(entry);
            if (entry.Job != null) return entry.Job;
            if (entry.MainOnly || entry.MainGen == entry.Gen) return null;
            var grids = PrivateGrids(p);
            if (grids == null) { entry.MainGen = entry.Gen; return null; }
            var tree = p.OwningActor.BehaviorTree;
            entry.Job = new Job
            {
                P = p, E = entry, Gen = entry.Gen, Grids = grids,
                Route = new BehaviorVariableValue(tree == null ? null : Snap.ReadRoute(tree)?.StringVal)
            };
            Dispatched++;
            return entry.Job;
        }

        // Both completed and partly built jobs have the same origin, generation and patrol semantics.
        // A new blocking selection can continue these private grids directly on the main thread.
        internal static void PromoteBlocking(Pathing p)
        {
            if (!Entries.TryGetValue(p, out var entry) || entry.Job == null) return;
            var job = entry.Job;
            if (p.ArePathGridsComplete || !JobIsCurrent(job)) { Discard(entry); return; }
            Waits++;
            Publish(job);
        }

        private static void Publish(Job job)
        {
            for (int i = 0; i < Types.Length; i++)
            {
                GridStats.Discard(job.P.getGrid(Types[i]));
                SetGrid[i](job.P, job.Grids[i]);
            }
            job.E.Job = null;
        }

        internal static void Tick(PathingManager pm)
        {
            var list = pm.PathsToBuild;
            // removeDeadPaths, synchronous AI builds and selection can all remove an entry between frames.
            foreach (var entry in Entries.Values)
                if (entry.Job != null && (!list.Contains(entry.Job.P) || entry.Job.P.ArePathGridsComplete))
                    Discard(entry);

            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].ArePathGridsComplete) list.RemoveAt(i);
            if (list.Count == 0) return;

            int eligible = PathOrder.On ? PathOrder.Order(pm, out _) : list.Count;
            Pathing mainOnly = null;
            Batch.Clear();
            for (int i = 0; i < eligible && Batch.Count < Threads.Count; i++)
            {
                var p = list[i];
                var job = PrepareJob(p, EntryFor(p));
                if (job != null) Batch.Add(job);
                else if (mainOnly == null) mainOnly = p;
            }
            if (Batch.Count > 0)
            {
                // HBS removes the owning unit from its actor list. Snap.Actors copies this per call.
                var actors = Batch[0].P.OwningActor.Combat.AllActors;
                foreach (var job in Batch) job.Actors = actors;
                RunBatch();
                foreach (var job in Batch)
                {
                    WorkerMs += job.CpuMs;
                    job.Actors = null;
                    if (job.Error != null)
                    {
                        Failed++;
                        if (job.Error is MashupCollision.MainThreadRequired)
                        {
                            job.E.MainOnly = true;
                            Discard(job.E);
                            continue;
                        }
                        Log.Error("grid worker failed; returning to main-thread pathing for this battle", job.Error);
                        Stop("worker failure");
                        return;
                    }
                    if (job.GridIndex < Types.Length) continue;
                    if (!JobIsCurrent(job)) { Discard(job.E); continue; }
                    if (!Verify(job)) { Stop("grid verification mismatch"); return; }
                    Publish(job);
                    Accepted++;
                    list.Remove(job.P);
                }
                Batch.Clear();
            }
            if (mainOnly != null)
            {
                int num = (int)(25f * Mathf.Sqrt(Math.Max(1, eligible)));
                if (mainOnly.UpdateBuild(num) < num) list.Remove(mainOnly);
                MainOnlyBuilds++;
            }
        }

        // No Unity/game calls on this thread between releasing and joining the batch.
        private static void RunBatch()
        {
            lock (QueueGate)
            {
                foreach (var job in Batch) Queue.Enqueue(job);
                _outstanding = Batch.Count;
                Monitor.PulseAll(QueueGate);
                while (_outstanding != 0) Monitor.Wait(QueueGate);
            }
        }

        private static void Run()
        {
            IsWorker = true;
            while (true)
            {
                Job job;
                lock (QueueGate)
                {
                    while (!_stopping && Queue.Count == 0) Monitor.Wait(QueueGate);
                    if (_stopping) return;
                    job = Queue.Dequeue();
                }
                Current = job;
                long started = Stopwatch.GetTimestamp();
                try
                {
                    int remaining = Math.Max(10, Core.Settings.WorkerChunk);
                    while (remaining > 0 && job.GridIndex < job.Grids.Length)
                    {
                        int n = job.Grids[job.GridIndex].UpdateBuild(remaining);
                        Interlocked.Increment(ref Chunks);
                        if (n < remaining) job.GridIndex++;
                        remaining -= n;
                    }
                }
                catch (Exception ex) { job.Error = ex; }
                finally
                {
                    Current = null;
                    job.CpuMs = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
                    lock (QueueGate)
                    {
                        if (--_outstanding == 0) Monitor.PulseAll(QueueGate);
                    }
                }
            }
        }

        /// <summary>Compare sampled worker grids with a private main-thread build before publishing.</summary>
        private static bool Verify(Job j)
        {
            if (VerifyMatch + VerifyMismatch >= Core.Settings.VerifyThreaded) return true;
            var fresh = PrivateGrids(j.P);
            if (fresh == null) return false;
            TouchTest.InShadow = true;
            try { foreach (var g in fresh) while (g.UpdateBuild(100000) >= 100000) { } }
            finally { TouchTest.InShadow = false; }
            for (int t = 0; t < 3; t++)
            {
                var a = KeepGrid.Fingerprint(j.Grids[t]); var b = KeepGrid.Fingerprint(fresh[t]);
                if (a.Key == b.Key && a.Value == b.Value) VerifyMatch++;
                else
                {
                    VerifyMismatch++;
                    Log.Info($"threaded verify {j.P.OwningActor?.DisplayName} {Types[t]}: MISMATCH (worker {a.Key:N0} nodes, main thread {b.Key:N0})");
                    return false;
                }
            }
            return true;
        }

        /// <summary>Close the battle, cancel queued work and wait for active chunks before releasing combat state.</summary>
        internal static void Stop(string reason)
        {
            if (_manager == null) return;
            _manager = null;
            var timer = Stopwatch.StartNew();
            lock (QueueGate)
            {
                while (_outstanding > 0) Monitor.Wait(QueueGate);
                _stopping = true;
                Monitor.PulseAll(QueueGate);
            }
            foreach (var thread in Threads) thread.Join();
            foreach (var entry in Entries.Values) Discard(entry);
            Batch.Clear();
            Entries.Clear();
            Log.Info($"grid workers drained before {reason}: 0 remaining ({timer.ElapsedMilliseconds} ms)" + Summary());
            Threads.Clear();
        }

        internal static string Summary() =>
            $" {Threads.Count} thread(s): {Dispatched:N0} jobs, {Accepted:N0} published, {Dropped:N0} dropped (grid reset meanwhile), {Failed:N0} failed, " +
            $"{MainOnlyBuilds:N0} main-only build steps, {Chunks:N0} chunks, {WorkerMs / 1000:0.00} s worker CPU; selections whose grid a worker was still building: {Waits:N0}; " +
            $"verify: {VerifyMatch:N0} MATCH, {VerifyMismatch:N0} MISMATCH";

        internal static void ResetStats() { Dispatched = Accepted = Dropped = Failed = MainOnlyBuilds = Waits = VerifyMatch = VerifyMismatch = Chunks = 0; WorkerMs = 0; }
    }

    internal static class MashupCollision
    {
        internal sealed class MainThreadRequired : Exception { }

        internal static bool Install()
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MonsterMashup");
            if (assembly == null) return true;
            var type = assembly.GetType("MonsterMashup.Patch.PathNode_HasCollisionAt");
            var postfix = type == null ? null : AccessTools.Method(type, "Postfix");
            var collision = AccessTools.Method(typeof(PathNode), "HasCollisionAt");
            var patches = collision == null ? null : Harmony.GetPatchInfo(collision);
            if (postfix == null || patches == null || !patches.Postfixes.Any(p => p.PatchMethod == postfix))
                return false;

            new Harmony(Core.HarmonyId).Patch(postfix, prefix: new HarmonyMethod(typeof(MashupCollision), nameof(Prefix)));
            Log.Info("MonsterMashup collision hook guarded for grid workers");
            return true;
        }

        private static bool Prefix(bool __0, List<AbstractActor> __3)
        {
            if (!GridWorkers.IsWorker) return true;
            // MonsterMashup leaves this result alone for normal-size units. Its oversized-unit logic
            // reads live combat state, so hand that grid back to the main thread.
            if (!__0 && __3 != null && __3.Any(actor => actor.Radius > 12f))
                throw new MainThreadRequired();
            return false;
        }
    }

    /// <summary>
    /// Workers only run when every Harmony patch on the methods a grid build can reach comes from a mod whose patch was read
    /// for thread safety. Anything else -> workers off, with the method and patch named in the log.
    /// </summary>
    internal static class PatchAudit
    {
        private static readonly HashSet<string> Audited = new HashSet<string>
            { "CustomUnits", "CustomAmmoCategories", "MissionControl", "MonsterMashup", "IRTweaks", "FastPathing" };

        // Methods of those types that a grid build never calls: readers of a finished grid (AI move sampling, debug draw) and
        // spawn placement. Checked 2026-11-21: BuildPathNetwork and every patch on its path call none of them.
        private static readonly HashSet<string> NotOnBuildPath = new HashSet<string>
            { "GetSampledPathNodes", "DebugDrawNetwork", "GetGridPointsAroundPointWithinRadius" };

        private static IEnumerable<MethodBase> BuildPath()
        {
            foreach (var t in new[] { typeof(PathNodeGrid), typeof(PathNode), typeof(PathingUtil), typeof(BresenhamLineUtil), typeof(HexGrid) })
            {
                foreach (var m in AccessTools.GetDeclaredMethods(t)) if (!NotOnBuildPath.Contains(m.Name)) yield return m;
                foreach (var c in AccessTools.GetDeclaredConstructors(t)) yield return c;
            }
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(MapMetaData)))
                if (m.Name == "GetCellAt" || m.Name == "GetPriorityDesignMask" || m.Name == "GetIndex" || m.Name == "IsWithinBounds"
                    || m.Name == "GetPriorityTerrainMaskFlags" || m.Name == "GetXIndex" || m.Name == "GetZIndex") yield return m;
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(AbstractActor))) if (m.Name == "IsFriendly") yield return m;
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(HostilityMatrix))) if (m.Name == "IsFriendly") yield return m;
            var ui = AccessTools.Method(typeof(Pathing), nameof(Pathing.UpdateBuild));
            if (ui != null) yield return ui;
        }

        internal static bool Clean()
        {
            bool ok = true; int methods = 0, patches = 0;
            foreach (var m in BuildPath())
            {
                var info = Harmony.GetPatchInfo(m);
                if (info == null) continue;
                methods++;
                foreach (var p in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).Concat(info.ILManipulators))
                {
                    patches++;
                    string asm = p.PatchMethod.DeclaringType?.Assembly.GetName().Name ?? "?";
                    if (Audited.Contains(asm)) continue;
                    ok = false;
                    Log.Info($"patch audit: {m.DeclaringType?.Name}.{m.Name} is patched by {asm} ({p.PatchMethod.DeclaringType?.FullName}.{p.PatchMethod.Name}), not audited for threads");
                }
            }
            Log.Info($"patch audit: {patches} patch(es) on {methods} build-path method(s); {(ok ? "all from audited mods" : "UNAUDITED patches found")}");
            return ok;
        }
    }

    /// <summary>Snapshot accessors swapped into BuildPathNetwork.</summary>
    internal static class Snap
    {
        private static readonly MethodInfo m_allActors = AccessTools.PropertyGetter(typeof(CombatGameState), nameof(CombatGameState.AllActors));
        private static readonly MethodInfo m_getVar = AccessTools.Method(typeof(BehaviorTree), "GetBehaviorVariableValue", new[] { typeof(BehaviorVariableName) });
        private static readonly Func<BehaviorTree, BehaviorVariableName, BehaviorVariableValue> getVar =
            m_getVar == null ? null : AccessTools.MethodDelegate<Func<BehaviorTree, BehaviorVariableName, BehaviorVariableValue>>(m_getVar);

        internal static bool RedirectsMatched;
        internal static bool Ready => m_allActors != null && getVar != null;

        internal static BehaviorVariableValue ReadRoute(BehaviorTree bt) => getVar(bt, BehaviorVariableName.String_RouteGUID);

        public static List<AbstractActor> Actors(CombatGameState combat)
        {
            var j = GridWorkers.Current;
            return j != null ? new List<AbstractActor>(j.Actors) : combat.AllActors; // BuildPathNetwork removes from it: a copy
        }

        public static BehaviorVariableValue Var(BehaviorTree bt, BehaviorVariableName name)
        {
            var j = GridWorkers.Current;
            if (j != null && name == BehaviorVariableName.String_RouteGUID) return j.Route;
            return getVar(bt, name);
        }

        internal static MethodInfo AllActorsGetter => m_allActors;
        internal static MethodInfo GetVar => m_getVar;
    }

    [HarmonyPatch(typeof(PathNodeGrid), "BuildPathNetwork")]
    internal static class PathNodeGrid_BuildPathNetwork_Snapshot
    {
        public static bool Prepare() => Core.Settings.WorkerThreads > 0 && Snap.Ready;

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            int a = 0, v = 0;
            foreach (var ci in instructions)
            {
                if ((ci.opcode == OpCodes.Callvirt || ci.opcode == OpCodes.Call) && ci.operand is MethodInfo m)
                {
                    if (m == Snap.AllActorsGetter) { ci.opcode = OpCodes.Call; ci.operand = AccessTools.Method(typeof(Snap), nameof(Snap.Actors)); a++; }
                    else if (m == Snap.GetVar) { ci.opcode = OpCodes.Call; ci.operand = AccessTools.Method(typeof(Snap), nameof(Snap.Var)); v++; }
                }
                yield return ci;
            }
            Snap.RedirectsMatched = a == 1 && v == 1;
            Log.Info($"BuildPathNetwork snapshot redirects: AllActors {a}, GetBehaviorVariableValue {v} (expected 1 and 1)");
        }
    }

    /// <summary>The game's BresenhamLine fills one shared static list. A Harmony reverse patch copies the game's own method
    /// at run time and gives the copy a list per thread; workers get their line from that copy.</summary>
    [HarmonyPatch(typeof(BresenhamLineUtil), nameof(BresenhamLineUtil.BresenhamLine))]
    internal static class BresenhamLineUtil_BresenhamLine
    {
        [ThreadStatic] private static List<Point> _line;

        /// <summary>True once every use of the shared list in the copy points at the per-thread one. Workers need it.</summary>
        internal static bool Redirected;

        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        private static List<Point> ThreadLine() => _line ?? (_line = new List<Point>(64));

        [HarmonyReversePatch]
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<Point> Copy(Point from, Point to)
        {
            IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var own = AccessTools.Method(typeof(BresenhamLineUtil_BresenhamLine), nameof(ThreadLine));
                int redirected = 0, other = 0;
                foreach (var ci in instructions)
                {
                    if (ci.operand is FieldInfo f && f.DeclaringType == typeof(BresenhamLineUtil) && f.FieldType == typeof(List<Point>))
                    {
                        if (ci.opcode == OpCodes.Ldsfld) { ci.opcode = OpCodes.Call; ci.operand = own; redirected++; }
                        else other++;
                    }
                    yield return ci;
                }
                Redirected = redirected > 0 && other == 0;
                Log.Info($"BresenhamLine per-thread copy: {redirected} shared-list read(s) redirected, {other} other use(s)");
            }
            _ = Transpiler(null);
            throw new NotImplementedException("Harmony replaces this body");
        }

        [HarmonyPriority(Priority.First)]
        public static bool Prefix(Point from, Point to, ref List<Point> __result)
        {
            if (!GridWorkers.IsWorker) return true;
            __result = Copy(from, to);
            return false;
        }
    }

    /// <summary>CustomAmmoCategories' design-mask rule, minus its main-thread-only "hide masks while moving" flag.</summary>
    internal static class CacMask
    {
        private static Func<bool> _flag;
        private static Type _cellEx;
        private static FieldInfo _temp, _custom;
        private static readonly AccessTools.FieldRef<MapMetaData, Dictionary<int, DesignMaskDef>> f_defs =
            AccessTools.FieldRefAccess<MapMetaData, Dictionary<int, DesignMaskDef>>("designMaskDefs");

        internal static bool Present;

        internal static bool Resolve()
        {
            Assembly cac = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n; try { n = a.GetName().Name; } catch { continue; }
                if (n == "CustomAmmoCategories") { cac = a; break; }
            }
            if (cac == null) { Present = false; return true; } // no CAC: nothing to correct
            var flagField = cac.GetType("CustAmmoCategoriesPatches.ActorMovementSequence_UpdateSticky")?.GetField("bHIDE_DESIGN_MASK_FLAG", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            _cellEx = cac.GetType("CustAmmoCategories.MapTerrainDataCellEx");
            _temp = _cellEx?.GetField("tempDesignMask");
            _custom = _cellEx?.GetField("CustomDesignMask");
            if (flagField == null || _cellEx == null || _temp == null || _custom == null || f_defs == null) return false;
            _flag = () => (bool)flagField.GetValue(null);
            Present = true;
            return true;
        }

        internal static bool Hidden => Present && _flag();

        /// <summary>What GetPriorityDesignMask returns with the flag clear: vanilla lookup, then CAC's temp/custom masks.</summary>
        internal static DesignMaskDef Unhidden(MapMetaData map, MapTerrainDataCell cell)
        {
            DesignMaskDef result = null;
            if (cell != null && _cellEx.IsInstanceOfType(cell))
            {
                var temp = (DesignMaskDef)_temp.GetValue(cell);
                if (temp != null) return temp;
            }
            var flags = MapMetaData.GetPriorityTerrainMaskFlags(cell);
            if (flags != TerrainMaskFlags.None && f_defs(map).TryGetValue((int)flags, out var d)) result = d;
            if (cell != null && _cellEx.IsInstanceOfType(cell))
            {
                var custom = (DesignMaskDef)_custom.GetValue(cell);
                if (custom != null && SplatMapInfo.IsCustom(flags)) result = custom;
            }
            return result;
        }
    }

    [HarmonyPatch(typeof(MapMetaData), nameof(MapMetaData.GetPriorityDesignMask), new[] { typeof(MapTerrainDataCell) })]
    internal static class MapMetaData_GetPriorityDesignMask_Worker
    {
        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        [HarmonyPriority(Priority.Last)] // after CAC's postfix
        public static void Postfix(MapMetaData __instance, MapTerrainDataCell cell, ref DesignMaskDef __result)
        {
            if (GridWorkers.IsWorker && CacMask.Hidden) __result = CacMask.Unhidden(__instance, cell);
        }
    }

    /// <summary>Any reset of a unit's live grid (main thread): queued or running jobs for that unit become stale.</summary>
    [HarmonyPatch(typeof(PathNodeGrid), nameof(PathNodeGrid.ResetPathGrid))]
    internal static class PathNodeGrid_ResetPathGrid_Generation
    {
        private static readonly AccessTools.FieldRef<PathNodeGrid, AbstractActor> f_owner = AccessTools.FieldRefAccess<PathNodeGrid, AbstractActor>("owningActor");

        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        [HarmonyPriority(Priority.First)]
        public static void Prefix(PathNodeGrid __instance)
        {
            if (GridWorkers.IsWorker || TouchTest.InShadow) return; // private grids
            GridWorkers.Reset(f_owner(__instance)?.Pathing);
        }
    }

    [HarmonyPatch(typeof(CombatGameState), "_Init")]
    internal static class CombatGameState_Init_StartWorkers
    {
        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        public static void Postfix(CombatGameState __instance) => GridWorkers.Begin(__instance.PathingManager);
    }

    [HarmonyPatch(typeof(CombatHUDMissionEnd), nameof(CombatHUDMissionEnd.ReceiveButtonPress))]
    internal static class CombatHUDMissionEnd_Exit_StopWorkers
    {
        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        [HarmonyPriority(Priority.First)]
        public static void Prefix(string button)
        {
            if (button == "Exit") GridWorkers.Stop("mission exit");
        }
    }

    [HarmonyPatch]
    internal static class CombatGameState_StopWorkers
    {
        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CombatGameState), nameof(CombatGameState.ShutdownCombatState));
            yield return AccessTools.Method(typeof(CombatGameState), nameof(CombatGameState.ShutdownCombatAudio));
            yield return AccessTools.Method(typeof(CombatGameState), nameof(CombatGameState.OnCombatGameDestroyed));
        }

        [HarmonyPriority(Priority.First)]
        public static void Prefix(MethodBase __originalMethod) => GridWorkers.Stop(__originalMethod.Name);
    }
}

namespace FastPathing
{
    /// <summary>
    /// The game's PathNodeGrid.GetTerrainCost(cell, unit, moveType) uses static scratch fields. CustomUnits replaces it, but falls
    /// back to the game's body when its own code throws; whenever the game's body does run, it runs under one lock.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(BattleTech.PathNodeGrid), nameof(BattleTech.PathNodeGrid.GetTerrainCost),
        new[] { typeof(BattleTech.MapTerrainDataCell), typeof(BattleTech.AbstractActor), typeof(BattleTech.MoveType) })]
    internal static class PathNodeGrid_GetTerrainCost_Scratch
    {
        private static readonly object Gate = new object();

        public static bool Prepare() => Core.Settings.WorkerThreads > 0;

        [HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Last)] // after CustomUnits' replacement decided
        public static void Prefix(bool __runOriginal, out bool __state)
        {
            __state = __runOriginal;
            if (__runOriginal) System.Threading.Monitor.Enter(Gate);
        }

        public static System.Exception Finalizer(System.Exception __exception, bool __state)
        {
            if (__state) System.Threading.Monitor.Exit(Gate);
            return __exception;
        }
    }
}
