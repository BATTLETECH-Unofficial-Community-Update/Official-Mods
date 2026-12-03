using System;
using System.Collections.Generic;
using System.Diagnostics;
using BattleTech;
using HarmonyLib;

namespace FastPathing
{
    /// <summary>
    /// The number every version is compared on: main-thread time spent in PathingManager.Update (all grid building the game
    /// schedules, background and blocking) per frame. Distribution at battle end: frames with any work, total, median,
    /// 95th percentile, max, frames over 2 / 5 / 10 ms. Together with the per-selection waits (movement grid ready lines)
    /// this compares versions without needing identical fights.
    /// </summary>
    internal static class FrameCost
    {
        private static readonly List<float> Ms = new List<float>(65536);
        private static long Frames;
        private static readonly Stopwatch Sw = new Stopwatch();

        internal static void Begin() => Sw.Restart();
        internal static void End()
        {
            Sw.Stop();
            Frames++;
            double ms = Sw.Elapsed.TotalMilliseconds;
            if (ms >= 0.05 && Ms.Count < 1000000) Ms.Add((float)ms); // frames with real work
        }

        internal static string Summary()
        {
            if (Frames == 0) return " no frames";
            var a = Ms.ToArray(); Array.Sort(a);
            double total = 0; int o2 = 0, o5 = 0, o10 = 0;
            foreach (var v in a) { total += v; if (v > 2) o2++; if (v > 5) o5++; if (v > 10) o10++; }
            float P(double q) => a.Length == 0 ? 0 : a[Math.Min(a.Length - 1, (int)(q * a.Length))];
            return $" {Frames:N0} frames, {a.Length:N0} with grid work, {total / 1000:0.00} s total; per working frame median {P(0.5):0.00} ms, " +
                   $"p95 {P(0.95):0.00} ms, max {(a.Length > 0 ? a[a.Length - 1] : 0):0.0} ms; frames over 2 ms {o2:N0}, over 5 ms {o5:N0}, over 10 ms {o10:N0}";
        }

        internal static void Reset() { Ms.Clear(); Frames = 0; }
    }

    [HarmonyPatch(typeof(PathingManager), "Update")]
    internal static class PathingManager_Update_FrameCost
    {
        [HarmonyPriority(Priority.First)] public static void Prefix() => FrameCost.Begin();
        [HarmonyPriority(Priority.Last)] public static void Postfix() => FrameCost.End(); // runs even when a prefix skipped the original
    }
}
