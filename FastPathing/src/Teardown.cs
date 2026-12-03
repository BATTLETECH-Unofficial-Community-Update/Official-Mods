using System;
using BattleTech;
using HarmonyLib;

namespace FastPathing
{

    [HarmonyPatch(typeof(CombatGameState), nameof(CombatGameState.OnCombatGameDestroyed))]
    internal static class CombatGameState_OnCombatGameDestroyed
    {
        public static bool Prepare() => true;
        private static void ReleaseBlockerCache()
        {
            int nativeRegions = NativeBlockerSlots.LiveRegions;
            BlockerCache.Clear();
            if (nativeRegions != 0 && Core.Settings.ReportStats)
                Log.Info($"blocker cache native regions at teardown: {nativeRegions} before clear, {NativeBlockerSlots.LiveRegions} after");
        }

        public static void Finalizer(Exception __exception)
        {
            if (__exception == null) return;
            // An earlier failing prefix can prevent the normal stop hook from running.
            try { GridWorkers.Stop("combat destruction failure"); }
            finally { ResetBattle(); }
        }

        public static void Postfix()
        {
            try
            {
                if (Core.Settings.ReportStats)
                {
                    Log.Info("battle ended: " + BlockerCache.Summary());
                    if (PathingManager_Update.Builds > 0)
                        Log.Info($"battle ended: {PathingManager_Update.Builds} movement grid wait(s), average {PathingManager_Update.TotalMs / PathingManager_Update.Builds:0} ms " +
                                 $"over {(double)PathingManager_Update.TotalFrames / PathingManager_Update.Builds:0.0} frames");
                    Log.Info("battle ended: grid builds by type" + GridStats.Summary());
                    Log.Info($"battle ended: re-selection kept grids {KeepGrid.Kept} time(s), rebuilt {KeepGrid.Rebuilt} time(s); " +
                             $"verified {KeepGrid.Verifying} would-keeps: {KeepGrid.Matched} grid(s) matched, {KeepGrid.Mismatched} mismatched");
                    Log.Info("battle ended: main-thread grid building per frame:" + FrameCost.Summary());
                    if (Core.Settings.WorkerThreads > 0) Log.Info("battle ended: grid workers:" + GridWorkers.Summary());
                    if (Core.Settings.PathOrder)
                        Log.Info($"battle ended: background grid order (lookahead {Core.Settings.PathLookahead} populated phases)" + PathOrder.Summary());
                    if (Core.Settings.TouchTest != null)
                        Log.Info($"battle ended: grid invalidation by other units' moves (mode {Core.Settings.TouchTest})" + TouchTest.Summary());
                }
            }
            finally { ResetBattle(); }
        }

        private static void ResetBattle()
        {
            PathingManager_Update.ClearCurrentBuild();
            PathingManager_Update.Builds = 0;
            PathingManager_Update.TotalMs = 0;
            PathingManager_Update.TotalFrames = 0;
            KeepGrid.ResetBattle();
            TouchTest.Reset();
            PathOrder.Reset();
            FrameCost.Reset();
            GridWorkers.ResetStats();
            GridStats.Reset();
            ReleaseBlockerCache();
            BlockerCache.ResetStats();
        }
    }
}
