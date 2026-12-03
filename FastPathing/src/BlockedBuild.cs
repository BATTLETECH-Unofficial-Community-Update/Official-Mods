using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BattleTech;
using HarmonyLib;

namespace FastPathing
{
    /// <summary>
    /// PathingManager.Update builds movement grids a fixed number of nodes per frame. While the player is waiting for the
    /// selected unit's grid (BlockingPaths), that's 250 nodes per frame; a large BTA sprint grid takes many frames, each
    /// slowed by the terrain checks. This keeps calling the same UpdateBuild(250) step within one frame until the grid is
    /// done or BlockedBuildMs is spent, so the identical grid is ready in fewer frames. The background branch
    /// (PathsToBuild) is left to the game. removeDeadPaths (which CustomUnits patches) runs first, as in the game.
    /// Every blocking build is logged (ms, frames, nodes) when LogBlockedBuilds is on, also with BlockedBuildMs = 0, so
    /// the game's pacing and this one can be compared.
    /// </summary>
    [HarmonyPatch(typeof(PathingManager), "Update")]
    internal static class PathingManager_Update
    {
        private const int Step = 250; // the game's numNodesPerFrameWhileBlocked
        private static readonly MethodInfo RemoveDeadPaths = AccessTools.Method(typeof(PathingManager), "removeDeadPaths");
        private static WeakReference<Pathing> _current;
        private static readonly Stopwatch Wait = new Stopwatch();
        private static int _frames, _nodes;
        internal static int Builds; internal static double TotalMs; internal static int TotalFrames;

        internal static void ClearCurrentBuild()
        {
            _current = null;
            Wait.Reset();
        }

        public static bool Prepare() => RemoveDeadPaths != null;

        public static bool Prefix(PathingManager __instance)
        {
            try
            {
                if (__instance.BlockingPaths.Count == 0)
                {
                    if (_current != null) ClearCurrentBuild();
                    if (GridWorkers.OnFor(__instance))
                    {
                        RemoveDeadPaths.Invoke(__instance, null);
                        GridWorkers.Tick(__instance);
                        if (GridWorkers.OnFor(__instance)) return false;
                    }
                    float bg = Core.Settings.BackgroundBuildMs;
                    bool order = PathOrder.On;
                    if (__instance.PathsToBuild.Count == 0 || (bg <= 0 && !order)) return true; // the game's own pacing and order
                    RemoveDeadPaths.Invoke(__instance, null);
                    var sw = Stopwatch.StartNew();
                    while (__instance.PathsToBuild.Count > 0 && __instance.BlockingPaths.Count == 0)
                    {
                        int eligible = __instance.PathsToBuild.Count, dist = 0;
                        if (order) eligible = PathOrder.Order(__instance, out dist); // turn order; far / done units deferred
                        if (eligible == 0) break;
                        int num = (int)(25f * UnityEngine.Mathf.Sqrt(eligible)); // the game's step size
                        var step = order ? Stopwatch.StartNew() : null;
                        int built = __instance.PathsToBuild[0].UpdateBuild(num);
                        if (order) PathOrder.Built(dist, built, step.Elapsed.TotalMilliseconds);
                        if (built < num) __instance.PathsToBuild.RemoveAt(0);
                        if (bg <= 0 || sw.Elapsed.TotalMilliseconds >= bg) break; // bg 0: one game-sized step per frame
                    }
                    return false;
                }
                RemoveDeadPaths.Invoke(__instance, null);
                if (__instance.BlockingPaths.Count == 0) { _current = null; return true; }
                var p = __instance.BlockingPaths[0];
                if (_current == null || !_current.TryGetTarget(out var previous) || !ReferenceEquals(p, previous))
                {
                    _current = new WeakReference<Pathing>(p);
                    if (GridWorkers.Owns(__instance)) GridWorkers.PromoteBlocking(p);
                    _frames = 0;
                    _nodes = 0;
                    Wait.Restart();
                }
                _frames++;
                float budget = Core.Settings.BlockedBuildMs;
                var frame = Stopwatch.StartNew();
                while (true)
                {
                    int n = p.UpdateBuild(Step);
                    _nodes += n;
                    if (n < Step)
                    {
                        __instance.PathsToBuild.Remove(p);
                        __instance.BlockingPaths.RemoveAt(0);
                        Wait.Stop();
                        Builds++; TotalMs += Wait.Elapsed.TotalMilliseconds; TotalFrames += _frames;
                        if (Core.Settings.LogBlockedBuilds)
                            Log.Info($"movement grid ready: {Wait.Elapsed.TotalMilliseconds:0} ms over {_frames} frame(s), {_nodes:N0} nodes " +
                                     $"({p.OwningActor?.DisplayName ?? "?"}; budget {(budget > 0 ? budget + " ms" : "game pacing")})");
                        _current = null;
                        break;
                    }
                    if (budget <= 0 || frame.Elapsed.TotalMilliseconds >= budget) break;
                }
                return false;
            }
            catch (Exception e)
            {
                if (GridWorkers.Owns(__instance)) GridWorkers.Stop("pathing update failure");
                Log.Error("blocking grid build failed; leaving it to the game", e);
                _current = null;
                return true;
            }
        }
    }
}
