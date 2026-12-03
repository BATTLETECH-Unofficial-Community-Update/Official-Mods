using System.Collections.Generic;
using System.Diagnostics;
using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace FastPathing
{
    /// <summary>
    /// Measurement: each PathNodeGrid build (walk, sprint, backward) is timed across all its slices: nodes built, CPU ms
    /// actually spent in UpdateBuild, number of slices (frames), and elapsed ms from the first slice to the last. Jump
    /// destinations are computed per cursor position in JumpPathing.Update, timed per call.
    /// </summary>
    internal static class GridStats
    {
        internal sealed class Build { public int Nodes, Slices; public double CpuMs; public Stopwatch Since = Stopwatch.StartNew(); }
        private static readonly Dictionary<PathNodeGrid, Build> Active = new Dictionary<PathNodeGrid, Build>();
        private static readonly AccessTools.FieldRef<PathNodeGrid, MoveType> f_moveType = AccessTools.FieldRefAccess<PathNodeGrid, MoveType>("moveType");
        private static readonly AccessTools.FieldRef<PathNodeGrid, AbstractActor> f_owner = TryRef<AbstractActor>("owningActor");
        private static AccessTools.FieldRef<PathNodeGrid, T> TryRef<T>(string n) { try { return AccessTools.FieldRefAccess<PathNodeGrid, T>(n); } catch { return null; } }

        // per-battle totals by move type
        private static readonly Dictionary<MoveType, double[]> Totals = new Dictionary<MoveType, double[]>(); // builds, nodes, cpuMs, maxCpuMs
        internal static int JumpCalls; internal static double JumpMs, JumpMaxMs;

        /// <summary>Shared with worker threads: grid bookkeeping (this, KeepGrid's verify, TouchTest's extents) goes through it.</summary>
        internal static readonly object Gate = new object();

        internal static void Slice(PathNodeGrid g, int requested, int built, double ms)
        {
            if (TouchTest.InShadow) return; // private verification copy
            lock (Gate) SliceLocked(g, requested, built, ms);
        }

        private static void SliceLocked(PathNodeGrid g, int requested, int built, double ms)
        {
            if (!Active.TryGetValue(g, out var b)) Active[g] = b = new Build();
            b.Nodes += built; b.Slices++; b.CpuMs += ms;
            if (built >= requested) return; // not finished yet
            Active.Remove(g);
            if (!GridWorkers.IsWorker) try { KeepGrid.BuildFinished(g); } catch (System.Exception e) { Log.Error("grid verify failed", e); }
            try { if (Core.Settings.TouchTest != null) TouchTest.BuildFinished(g); } catch (System.Exception e) { Log.Error("grid extent failed", e); }
            var mt = f_moveType(g);
            if (!Totals.TryGetValue(mt, out var t)) Totals[mt] = t = new double[4];
            t[0]++; t[1] += b.Nodes; t[2] += b.CpuMs; if (b.CpuMs > t[3]) t[3] = b.CpuMs;
            if (Core.Settings.LogGridBuilds && b.Nodes > 0)
                Log.Info($"grid {mt}: {b.Nodes:N0} nodes, {b.CpuMs:0.0} ms CPU over {b.Slices} slice(s), done {b.Since.Elapsed.TotalMilliseconds:0} ms after start " +
                         $"({(f_owner != null ? f_owner(g)?.DisplayName : null) ?? "?"})");
        }

        internal static void Discard(PathNodeGrid grid)
        {
            lock (Gate)
            {
                Active.Remove(grid);
                if (Core.Settings.TouchTest != null) TouchTest.Discard(grid);
            }
        }

        internal static string Summary()
        {
            lock (Gate) return SummaryLocked();
        }

        private static string SummaryLocked()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in Totals)
            {
                var t = kv.Value;
                sb.Append($"\n  {kv.Key}: {t[0]:0} builds, avg {t[1] / t[0]:N0} nodes and {t[2] / t[0]:0.0} ms CPU, max {t[3]:0.0} ms, total {t[2] / 1000:0.0} s");
            }
            if (JumpCalls > 0) sb.Append($"\n  jump destination updates: {JumpCalls:N0}, avg {JumpMs / JumpCalls:0.00} ms, max {JumpMaxMs:0.0} ms");
            return sb.ToString();
        }

        internal static void Reset() { lock (Gate) ResetLocked(); }
        private static void ResetLocked() { Active.Clear(); Totals.Clear(); JumpCalls = 0; JumpMs = JumpMaxMs = 0; }
    }

    [HarmonyPatch(typeof(PathNodeGrid), nameof(PathNodeGrid.UpdateBuild))]
    internal static class PathNodeGrid_UpdateBuild
    {
        public static void Prefix(out Stopwatch __state) { __state = Stopwatch.StartNew(); }
        public static void Postfix(PathNodeGrid __instance, int numThisFrame, int __result, Stopwatch __state)
        {
            try { GridStats.Slice(__instance, numThisFrame, __result, __state.Elapsed.TotalMilliseconds); } catch { }
        }
    }

    [HarmonyPatch(typeof(JumpPathing), nameof(JumpPathing.Update))]
    internal static class JumpPathing_Update
    {
        public static void Prefix(out Stopwatch __state) { __state = Stopwatch.StartNew(); }
        public static void Postfix(Stopwatch __state)
        {
            double ms = __state.Elapsed.TotalMilliseconds;
            GridStats.JumpCalls++; GridStats.JumpMs += ms; if (ms > GridStats.JumpMaxMs) GridStats.JumpMaxMs = ms;
        }
    }
}
