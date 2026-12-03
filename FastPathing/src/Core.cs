using System;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;

namespace FastPathing
{
    public class Settings
    {
        public bool Enabled = true;
        public bool Debug = false;

        /// <summary>Remember PathNodeGrid.FindBlockerBetween's answer per map, cell pair and climb limit.</summary>
        public bool CacheBlockerChecks = false; // measured 2026-11-19: slower in combat than the game's own check

        /// <summary>Use dedicated Windows virtual memory for the blocker cache when enabled.</summary>
        public bool NativeBlockerCache = true;

        /// <summary>For this many cache hits per battle, also run the game's own check and compare. 0 = never.</summary>
        public int VerifyHits = 2000;

        /// <summary>Clear the cache when it grows past this many entries (memory bound).</summary>
        public int MaxEntries = 3000000;

        /// <summary>While the player waits for a unit's movement grid (PathingManager's "blocking" build), keep building for up to this
        /// many ms per frame instead of the game's fixed 250 nodes per frame. Same calls in the same order, so the same grid,
        /// in fewer frames. 0 = the game's pacing (one 250-node step per frame).</summary>
        public float BlockedBuildMs = 12f;

        /// <summary>Background grid building (units the player isn't moving): spend up to this many ms per frame instead of the game's
        /// 25 x sqrt(queue) nodes. Same calls in the same order, so the same grids, finished sooner. 0 = the game's pacing.</summary>
        public float BackgroundBuildMs = 0f;

        /// <summary>Log every finished grid build (walk/sprint/backward): nodes, CPU ms, slices, elapsed ms.</summary>
        public bool LogGridBuilds = true;

        /// <summary>Log each blocking build: how long the player waited, over how many frames, how many nodes.</summary>
        public bool LogBlockedBuilds = true;

        /// <summary>Keep a unit's grids when it's selected again without having moved (fixes CustomUnits comparing the hex-snapped grid
        /// origin with the unsnapped position, which rebuilds grids on every selection).</summary>
        public bool KeepGridOnReselect = true;

        /// <summary>For this many would-keep decisions per battle, let CustomUnits rebuild anyway and compare the rebuilt grids with
        /// the old ones node by node (MATCH / MISMATCH in the log). 0 = never.</summary>
        public int VerifyKeeps = 3;

        /// <summary>Which test decides whether another unit's move invalidates a grid (Pathing.ResetPathGridIfTouching):
        /// "vanilla" = the game's (2 x MaxDistance square; every tighter test is still evaluated, counted and verified),
        /// "box" / "circle" / "both" = from the grid's reached nodes (see TouchTest). null = don't patch at all.</summary>
        public string TouchTest = "vanilla";

        /// <summary>Per battle and grid type: when a tighter test would keep a grid the game resets, compare the old grid with its
        /// rebuild this many times (MATCH / MISMATCH counts at battle end). In an applied mode those grids are rebuilt anyway.</summary>
        public int VerifyTouch = 60;

        /// <summary>Build background grids in turn order (current phase first) and defer units more than PathLookahead populated
        /// phases away or done this round (see PathOrder). Off = the game's first-come first-served queue.</summary>
        public bool PathOrder = false;

        /// <summary>Populated initiative phases ahead (0 = only the current phase) whose units still get background builds.</summary>
        public int PathLookahead = 2;

        /// <summary>Build movement grids on this many worker threads (-1 = physical cores minus one, capped at four; 0 = main thread). See GridWorkers.</summary>
        public int WorkerThreads = -1;

        /// <summary>Node budget for one private grid job in a parallel frame batch.</summary>
        public int WorkerChunk = 100;

        /// <summary>Per battle: rebuild this many worker-built units' grids on the main thread and compare fingerprints.</summary>
        public int VerifyThreaded = 30;

        /// <summary>Log a summary line at each battle's end.</summary>
        public bool ReportStats = true;
    }

    public static class Core
    {
        public const string HarmonyId = "dev.gkp.FastPathing";
        public static Settings Settings = new Settings();

        public static void Init(string modDir, string settingsJson)
        {
            Log.Setup(modDir);
            try
            {
                if (!string.IsNullOrEmpty(settingsJson))
                    Settings = JsonConvert.DeserializeObject<Settings>(settingsJson) ?? new Settings();
            }
            catch (Exception e)
            {
                Log.Error("could not parse settings; using defaults", e);
                Settings = new Settings();
            }
            if (!Settings.Enabled) { Log.Info("disabled via settings; no patches applied"); return; }
            if (!BlockerCache.Ready) { Log.Error("PathNodeGrid internals not found; not patching"); return; }
            Settings.WorkerThreads = WorkerCount.Resolve(Settings.WorkerThreads);
            var harmony = new Harmony(HarmonyId);
            var cleanup = typeof(CombatGameState_OnCombatGameDestroyed);
            try
            {
                if ((harmony.CreateClassProcessor(cleanup).Patch()?.Count ?? 0) == 0)
                    throw new InvalidOperationException("Battle cleanup was not registered.");
                foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
                {
                    if (type == cleanup || !type.IsDefined(typeof(HarmonyPatch), false)) continue;
                    harmony.CreateClassProcessor(type).Patch();
                }
            }
            catch (Exception e)
            {
                Log.Error("Harmony patching failed", e);
                try { harmony.UnpatchSelf(); }
                catch (Exception rollbackError) { Log.Error("Harmony rollback failed", rollbackError); }
                return;
            }
            Log.Info($"patched. cacheBlockerChecks={Settings.CacheBlockerChecks} verifyHits={Settings.VerifyHits} maxEntries={Settings.MaxEntries}");
        }
    }
}
