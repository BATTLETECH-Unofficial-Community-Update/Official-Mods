using System;
using System.Collections.Generic;
using BattleTech;
using HarmonyLib;

namespace AsyncBuildingLines
{
    public static class Feature
    {
        // The same-state differential reads the game's normal answer on the simulation thread.
        [ThreadStatic] internal static bool Bypass;
        [ThreadStatic] static Dictionary<AbstractActor, Dictionary<ICombatant, BuildingWorker.Ticket>> prepared;

        public static void Init(string directory, string settings) =>
            Install(new Harmony("ucu.experimental.asyncbuildinglines"), directory);

        public static void LoadForStockControl(string directory, string settings) { }

        internal static void Install(Harmony harmony, string directory)
        {
            if (BuildingWorker.Enabled) return;
            try
            {
                if (!BuildingWorker.Install(harmony, directory)) return;
                harmony.Patch(AccessTools.Method(typeof(AbstractActor), "UpdateVisibilityCacheForDeadUnit"),
                    prefix: new HarmonyMethod(typeof(Feature), nameof(Start)),
                    finalizer: new HarmonyMethod(typeof(Feature), nameof(End)));
            }
            catch (Exception ex)
            {
                harmony.UnpatchSelf();
                BuildingWorker.Log("disabled after patch setup failure: " + ex);
                return;
            }
            BuildingWorker.Enabled = true;
            BuildingWorker.Log("installed");
        }

        static void Start(AbstractActor __instance, List<ICombatant> allLivingCombatants, out bool __state)
        {
            __state = false;
            if (!BuildingWorker.Enabled || Bypass || !__instance.IsFlaggedForDeath ||
                UnityGameInstance.BattleTechGame.IsMultiplayer) return;

            var combat = __instance.Combat;
            BuildingWorker.BindCombat(combat);
            if (prepared != null) return; // A nested death can use validated work from the outer scope.
            try
            {
                var buildings = allLivingCombatants.FindAll(t => t is BattleTech.Building && !t.IsDead && !t.IsTabTarget);
                if (buildings.Count == 0 || !BuildingWorker.Begin(combat)) return;
                __state = true;
                prepared = new Dictionary<AbstractActor, Dictionary<ICombatant, BuildingWorker.Ticket>>();
                var excluded = new HashSet<string>();
                BuildingWorker.AddGarrisons(excluded);
                foreach (var actor in combat.AllActors)
                    if (!actor.IsDead && actor.BehaviorTree != null)
                        foreach (var target in actor.BehaviorTree.GetPriorityTargets())
                            if (target is BattleTech.Building) excluded.Add(target.GUID);
                buildings.RemoveAll(target => excluded.Contains(target.GUID));

                foreach (var unit in allLivingCombatants)
                {
                    if (!(unit is AbstractActor shooter) || !BuildingWorker.Ordinary(shooter)) continue;
                    Dictionary<ICombatant, BuildingWorker.Ticket> shots = null;
                    foreach (var target in buildings)
                    {
                        // Same filter as VisibilityCache.RebuildCache, including neutral buildings.
                        if (target.team != null && combat.HostilityMatrix.IsFriendly(shooter.TeamId, target.team.GUID)) continue;
                        var ticket = BuildingWorker.Capture(shooter, target);
                        if (ticket == null) continue;
                        if (shots == null) prepared[shooter] = shots = new Dictionary<ICombatant, BuildingWorker.Ticket>();
                        shots[target] = ticket;
                    }
                }
                BuildingWorker.Submit();
            }
            catch (Exception ex)
            {
                // Speculative inputs can invoke modded providers before the ordinary lookup.
                // A failed prefetch must leave the game's death rebuild intact.
                Reset();
                BuildingWorker.Log("skipped death prefetch: " + ex);
            }
        }

        internal static BuildingWorker.Ticket GetPrepared(AbstractActor shooter, ICombatant target)
        {
            if (!Bypass && prepared != null && prepared.TryGetValue(shooter, out var shots) &&
                shots.TryGetValue(target, out var ticket)) return ticket;
            return null;
        }

        static void End(AbstractActor __instance, bool __state)
        {
            if (__state && BuildingWorker.Owns(__instance.Combat)) Reset();
        }

        internal static void Reset()
        {
            prepared = null;
            BuildingWorker.EndBatch();
        }
    }
}
