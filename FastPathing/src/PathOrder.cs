using System;
using System.Collections.Generic;
using System.Diagnostics;
using BattleTech;
using HarmonyLib;

namespace FastPathing
{
    /// <summary>
    /// Background grid building in turn order.
    ///
    /// The game keeps one queue (PathingManager.PathsToBuild) of units whose grids were thrown away, first come first served,
    /// and works on the first entry each frame (25 x sqrt(queue length) nodes). It knows nothing about the turn, so it spends
    /// time on units that already acted this round or act many phases later, and those grids are usually thrown away again
    /// by the next move before anyone uses them.
    ///
    /// Here the queue is ordered every frame by when each unit acts: current phase first, then the following populated
    /// phases (a phase counts only if some living unit still has to act in it). Units more than PathLookahead populated
    /// phases away, and units done this round (they act next round), are deferred: left in the queue, still marked for
    /// rebuilding, but not built until they come within range. Exploration (non-interleaved) turns keep the game's order.
    ///
    /// Who reads a grid: every reader in the game, CleverGirl, CBTBE and the move UI uses the grid of the unit that is acting
    /// or selected (HostileDamageFactor's "attackingUnit" is the AI's own unit). Selecting a unit already forces a blocking
    /// build. As a safety net, a unit whose activation begins with unfinished grids gets them built at once (counted; it
    /// should be rare once the lookahead covers the next phases).
    /// </summary>
    internal static class PathOrder
    {
        internal static long Frames, IdleDeferredFrames, Builds, Nodes, ActivationBuilds, ActivationNodes, SavedResets;
        internal static double BuildMs, ActivationMs;
        internal static readonly long[] NodesByDistance = new long[8]; // 0 = current phase ... 6+, 7 = done this round

        private static readonly List<int> Phases = new List<int>();
        private static readonly List<KeyValuePair<int, Pathing>> Ranked = new List<KeyValuePair<int, Pathing>>();
        private static readonly HashSet<Pathing> Deferred = new HashSet<Pathing>(); // cleared at battle end

        internal static bool On => Core.Settings.PathOrder;

        /// <summary>How many populated phases away the unit acts (0 = this phase), or int.MaxValue / 2 + n for "next round".</summary>
        private static int Distance(AbstractActor a, TurnDirector td, int dir, int remaining, List<int> nextRound)
        {
            if (a.HasActivatedThisRound)
            {
                int i = nextRound.IndexOf(a.Initiative);
                return remaining + (i < 0 ? nextRound.Count : i);
            }
            int k = Phases.IndexOf(a.Initiative);
            return k < 0 ? 0 : k; // unknown phase: treat as now (never defer by mistake)
        }

        /// <summary>Orders PathsToBuild in place; returns how many entries (from the front) may be built now.</summary>
        internal static int Order(PathingManager pm, out int firstDistance)
        {
            firstDistance = 0;
            var list = pm.PathsToBuild;
            Frames++;
            if (list.Count == 0) return 0;
            var combat = list[0]?.OwningActor?.Combat;
            var td = combat?.TurnDirector;
            if (td == null || !td.IsInterleaved) { Deferred.Clear(); return list.Count; }

            int dir = td.LastPhase > td.FirstPhase ? 1 : -1;
            int cur = td.CurrentPhase;
            // populated phases still to come this round, in turn order
            Phases.Clear();
            var nextRound = new List<int>();
            foreach (var a in combat.AllActors)
            {
                if (a == null || a.IsDead || a.IsFlaggedForDeath) continue;
                if (!nextRound.Contains(a.Initiative)) nextRound.Add(a.Initiative);
                if (a.HasActivatedThisRound) continue;
                if ((a.Initiative - cur) * dir < 0) continue; // shouldn't happen; ignore
                if (!Phases.Contains(a.Initiative)) Phases.Add(a.Initiative);
            }
            Phases.Sort((x, y) => ((x - cur) * dir).CompareTo((y - cur) * dir));
            nextRound.Sort((x, y) => ((x - td.FirstPhase) * dir).CompareTo((y - td.FirstPhase) * dir));
            int remaining = Phases.Count;

            Ranked.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                var a = p?.OwningActor;
                int d = a == null ? 0 : Distance(a, td, dir, remaining, nextRound);
                Ranked.Add(new KeyValuePair<int, Pathing>(d * 1000 + i, p)); // stable: keep the game's order within a distance
            }
            Ranked.Sort((x, y) => x.Key.CompareTo(y.Key));
            int look = Core.Settings.PathLookahead;
            int eligible = 0;
            for (int i = 0; i < Ranked.Count; i++)
            {
                list[i] = Ranked[i].Value;
                int d = Ranked[i].Key / 1000;
                if (d <= look) { eligible++; Deferred.Remove(list[i]); }
                else Deferred.Add(list[i]);
            }
            firstDistance = Ranked[0].Key / 1000;
            if (eligible == 0) IdleDeferredFrames++;
            return eligible;
        }

        internal static void Built(int distance, int nodes, double ms)
        {
            Builds++; Nodes += nodes; BuildMs += ms;
            NodesByDistance[Math.Min(distance, 6)] += nodes;
        }

        /// <summary>A grid of a deferred unit thrown away again: work the game would have done and then discarded.</summary>
        internal static void GridReset(Pathing p) { if (p != null && Deferred.Contains(p)) SavedResets++; }

        internal static string Summary() =>
            $"\n  background frames {Frames:N0} ({IdleDeferredFrames:N0} with only deferred work), {Builds:N0} build steps, {Nodes:N0} nodes, {BuildMs:0} ms" +
            $"\n  nodes by distance (populated phases away): now {NodesByDistance[0]:N0}, +1 {NodesByDistance[1]:N0}, +2 {NodesByDistance[2]:N0}, +3.. {NodesByDistance[3] + NodesByDistance[4] + NodesByDistance[5] + NodesByDistance[6]:N0}" +
            $"\n  deferred grids thrown away again before being built: {SavedResets:N0}" +
            $"\n  safety net (activation began with unfinished grids): {ActivationBuilds:N0} time(s), {ActivationNodes:N0} nodes, {ActivationMs:0} ms";

        internal static void Reset()
        {
            Frames = IdleDeferredFrames = Builds = Nodes = ActivationBuilds = ActivationNodes = SavedResets = 0;
            BuildMs = ActivationMs = 0;
            Array.Clear(NodesByDistance, 0, NodesByDistance.Length);
            Phases.Clear(); Ranked.Clear(); Deferred.Clear();
        }
    }

    /// <summary>Safety net: a unit starting its activation gets finished grids before anything decides its move.</summary>
    [HarmonyPatch(typeof(AbstractActor), nameof(AbstractActor.OnActivationBegin))]
    internal static class AbstractActor_OnActivationBegin
    {
        public static bool Prepare() => Core.Settings.PathOrder;

        public static void Postfix(AbstractActor __instance)
        {
            try
            {
                var p = __instance?.Pathing;
                if (p == null || p.ArePathGridsComplete) return;
                if (GridWorkers.Owns(__instance.Combat.PathingManager)) GridWorkers.PromoteBlocking(p);
                var sw = Stopwatch.StartNew();
                int nodes = 0, n;
                do { n = p.UpdateBuild(250); nodes += n; } while (n >= 250 && sw.ElapsedMilliseconds < 2000);
                var manager = __instance.Combat.PathingManager;
                if (p.ArePathGridsComplete) manager.PathsToBuild.Remove(p);
                else manager.AddNewBlockingPath(p);
                PathOrder.ActivationBuilds++; PathOrder.ActivationNodes += nodes; PathOrder.ActivationMs += sw.Elapsed.TotalMilliseconds;
                Log.Info($"activation of {__instance.DisplayName} began with unfinished grids: built {nodes:N0} nodes in {sw.Elapsed.TotalMilliseconds:0} ms");
            }
            catch (Exception e) { Log.Error("activation grid build failed", e); }
        }
    }
}
