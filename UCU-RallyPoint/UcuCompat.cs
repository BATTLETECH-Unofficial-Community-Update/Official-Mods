using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using UnityEngine;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Optional runtime bindings for UCU-only and third-party mod seams so the same source builds and runs on both
    /// UCU and retail 1.9.1. Delegates and reflection handles are bound once on first use.
    /// </summary>
    internal static class UcuCompat
    {
        private static bool initialized;
        private static bool coopSideDataRegistered;
        private static Func<CombatSelectionHandler, AbstractActor, bool> isOtherPlayersUnit;
        private static Func<AbstractActor, bool> isAttached;
        private static Func<AbstractActor, bool> isMovementLocked;
        private static Func<AbstractActor, bool> isMovementOnline;
        private static Func<AbstractActor, bool> isAirborne;

        private static Func<bool> isInManualDeployGetter;
        private static FieldInfo isInManualDeployField;

        private static Func<bool> hasCellOverlaysGetter;
        private static MethodInfo getOverlaysAtMethod;
        private static FieldInfo ovVisibility;
        private static FieldInfo ovOwningTeamId;
        private static FieldInfo ovStepDamage;
        private static FieldInfo ovStepHeat;
        private static FieldInfo ovStepInstability;
        private static FieldInfo ovStopOnTrigger;
        private static FieldInfo ovEndDamage;
        private static FieldInfo ovEndHeat;
        private static FieldInfo ovEndInstability;
        private static FieldInfo ovDesignMaskId;
        private static bool overlaysReady;

        private static void EnsureInit()
        {
            if (initialized) return;
            initialized = true;

            BindBoolMethod(typeof(CombatSelectionHandler), "IsOtherPlayersUnit", new[] { typeof(AbstractActor) }, out isOtherPlayersUnit);

            Type attachmentType = AccessTools.TypeByName("BattleTech.UcuAttachment");
            if (attachmentType != null)
            {
                BindStaticBool(attachmentType, "IsAttached", out isAttached);
                BindStaticBool(attachmentType, "IsMovementLocked", out isMovementLocked);
            }

            Type coldStartType = AccessTools.TypeByName("BattleTech.UcuColdStart");
            if (coldStartType != null)
            {
                BindStaticBool(coldStartType, "IsMovementOnline", out isMovementOnline);
            }

            Type waterSurfaceType = AccessTools.TypeByName("BattleTech.UcuWaterSurface");
            if (waterSurfaceType != null)
            {
                BindStaticBool(waterSurfaceType, "IsAirborne", out isAirborne);
            }

            Type deployHelperType = AccessTools.TypeByName("CustomUnits.DeployManualHelper");
            if (deployHelperType != null)
            {
                MethodInfo getter = AccessTools.PropertyGetter(deployHelperType, "IsInManualSpawnSequence");
                if (getter != null && getter.ReturnType == typeof(bool))
                {
                    try
                    {
                        isInManualDeployGetter = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);
                    }
                    catch (ArgumentException e)
                    {
                        Main.Log.LogWarning("Could not bind CustomUnits.DeployManualHelper.IsInManualSpawnSequence getter.", e);
                    }
                }
                else
                {
                    FieldInfo field = AccessTools.Field(deployHelperType, "IsInManualSpawnSequence");
                    if (field != null && field.FieldType == typeof(bool))
                    {
                        isInManualDeployField = field;
                    }
                }
            }

            InitCellOverlays();
        }

        private static void BindBoolMethod(Type type, string name, Type[] args, out Func<CombatSelectionHandler, AbstractActor, bool> target)
        {
            target = null;
            MethodInfo mi = AccessTools.Method(type, name, args);
            if (mi == null) return;
            try
            {
                target = (Func<CombatSelectionHandler, AbstractActor, bool>)Delegate.CreateDelegate(
                    typeof(Func<CombatSelectionHandler, AbstractActor, bool>), mi);
            }
            catch (ArgumentException e)
            {
                Main.Log.LogWarning("Could not bind " + type.Name + "." + name + ".", e);
            }
        }

        private static void BindStaticBool(Type type, string name, out Func<AbstractActor, bool> target)
        {
            target = null;
            MethodInfo mi = AccessTools.Method(type, name, new[] { typeof(AbstractActor) });
            if (mi == null) return;
            try
            {
                target = (Func<AbstractActor, bool>)Delegate.CreateDelegate(typeof(Func<AbstractActor, bool>), mi);
            }
            catch (ArgumentException e)
            {
                Main.Log.LogWarning("Could not bind " + type.Name + "." + name + ".", e);
            }
        }

        private static void InitCellOverlays()
        {
            Type overlaysType = AccessTools.TypeByName("BattleTech.AI.UcuCellOverlays");
            Type overlayType = AccessTools.TypeByName("BattleTech.AI.UcuCellOverlay");
            if (overlaysType == null || overlayType == null) return;

            MethodInfo hasGetter = AccessTools.PropertyGetter(overlaysType, "HasOverlays");
            MethodInfo getAt = AccessTools.Method(overlaysType, "GetAt", new[] { typeof(int), typeof(int) });
            if (hasGetter == null || getAt == null) return;

            try
            {
                hasCellOverlaysGetter = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), hasGetter);
            }
            catch (ArgumentException e)
            {
                Main.Log.LogWarning("Could not bind UcuCellOverlays.HasOverlays.", e);
                return;
            }

            getOverlaysAtMethod = getAt;
            ovVisibility = AccessTools.Field(overlayType, "Visibility");
            ovOwningTeamId = AccessTools.Field(overlayType, "OwningTeamId");
            ovStepDamage = AccessTools.Field(overlayType, "StepDamage");
            ovStepHeat = AccessTools.Field(overlayType, "StepHeat");
            ovStepInstability = AccessTools.Field(overlayType, "StepInstability");
            ovStopOnTrigger = AccessTools.Field(overlayType, "StopOnTriggerChance01");
            ovEndDamage = AccessTools.Field(overlayType, "EndOfMoveDamage");
            ovEndHeat = AccessTools.Field(overlayType, "EndOfMoveHeat");
            ovEndInstability = AccessTools.Field(overlayType, "EndOfMoveInstability");
            ovDesignMaskId = AccessTools.Field(overlayType, "DesignMaskId");
            overlaysReady = ovVisibility != null;
        }

        internal static void RegisterCoopRallySuppression()
        {
            if (coopSideDataRegistered) return;
            coopSideDataRegistered = true;

            Type sideDataType = AccessTools.TypeByName("BattleTech.CoopInvocationSideData");
            if (sideDataType == null) return;

            MethodInfo register = AccessTools.Method(
                sideDataType,
                "Register",
                new[] { typeof(string), typeof(Func<object, string>), typeof(Action<object, string>) });
            if (register == null) return;

            try
            {
                register.Invoke(null, new object[]
                {
                    "UCU_RallyPoint_Suppress",
                    (Func<object, string>)CaptureCoopRallySuppression,
                    (Action<object, string>)ApplyCoopRallySuppression
                });
            }
            catch (Exception e)
            {
                Main.Log.LogWarning("Could not register CoopInvocationSideData for Rally Point VO suppression.", e);
            }
        }

        private static string CaptureCoopRallySuppression(object invocation)
        {
            if (invocation == null) return null;
            string actorGuid = ExtractRallyActorGuid(invocation);
            if (string.IsNullOrEmpty(actorGuid)) return null;

            CombatGameState combat = UnityGameInstance.BattleTechGame != null ? UnityGameInstance.BattleTechGame.Combat : null;
            if (combat == null || combat.TurnDirector == null || combat.TurnDirector.IsInterleaved) return null;

            AbstractActor actor = combat.FindActorByGUID(actorGuid);
            if (!RallyCameraGuard.ShouldSuppress(actor)) return null;

            return combat.TurnDirector.CurrentRound.ToString(CultureInfo.InvariantCulture) + ":" + actorGuid;
        }

        private static void ApplyCoopRallySuppression(object invocation, string data)
        {
            if (invocation == null || string.IsNullOrEmpty(data)) return;
            int sep = data.IndexOf(':');
            if (sep <= 0 || sep >= data.Length - 1) return;
            if (!int.TryParse(data.Substring(0, sep), NumberStyles.Integer, CultureInfo.InvariantCulture, out int round)) return;

            string actorGuid = data.Substring(sep + 1);
            CombatGameState combat = UnityGameInstance.BattleTechGame != null ? UnityGameInstance.BattleTechGame.Combat : null;
            if (combat == null || combat.TurnDirector == null || combat.TurnDirector.IsInterleaved) return;

            AbstractActor actor = combat.FindActorByGUID(actorGuid);
            if (actor == null) return;

            RallyCameraGuard.Mark(actor, round);
        }

        private static string ExtractRallyActorGuid(object invocation)
        {
            if (invocation is AbstractActorMovementInvocation moveInv) return moveInv.ActorGUID;
            if (invocation is MechJumpInvocation jumpInv) return jumpInv.MechGUID;
            if (invocation is ReserveActorInvocation resInv && resInv.ReserveAction == ReserveActorAction.DONE) return resInv.targetGUID;
            return null;
        }

        internal static bool IsOtherPlayersUnit(CombatHUD hud, AbstractActor actor)
        {
            EnsureInit();
            if (isOtherPlayersUnit == null || hud == null || hud.SelectionHandler == null || actor == null)
            {
                return false;
            }
            return isOtherPlayersUnit(hud.SelectionHandler, actor);
        }

        internal static bool IsAttached(AbstractActor actor)
        {
            EnsureInit();
            return isAttached != null && actor != null && isAttached(actor);
        }

        internal static bool IsMovementLocked(AbstractActor actor)
        {
            EnsureInit();
            return isMovementLocked != null && actor != null && isMovementLocked(actor);
        }

        internal static bool IsMovementOnline(AbstractActor actor)
        {
            EnsureInit();
            return isMovementOnline == null || actor == null || isMovementOnline(actor);
        }

        internal static bool IsAirborne(AbstractActor actor)
        {
            EnsureInit();
            return isAirborne != null && actor != null && isAirborne(actor);
        }

        internal static bool IsInManualDeploySequence()
        {
            EnsureInit();
            if (isInManualDeployGetter != null) return isInManualDeployGetter();
            if (isInManualDeployField != null)
            {
                object val = isInManualDeployField.GetValue(null);
                return val is bool b && b;
            }
            return false;
        }

        internal static bool HasCellOverlays
        {
            get
            {
                EnsureInit();
                return overlaysReady && hasCellOverlaysGetter != null && hasCellOverlaysGetter();
            }
        }

        internal static float EvaluateCellOverlaysHazard(
            CombatGameState combat,
            AbstractActor actor,
            Point cellIndex,
            bool isEndpoint,
            Func<DesignMaskDef, bool, float> maskEvaluator)
        {
            if (!HasCellOverlays || combat == null || actor == null || getOverlaysAtMethod == null) return 0f;

            object rawList = getOverlaysAtMethod.Invoke(null, new object[] { cellIndex.X, cellIndex.Z });
            if (!(rawList is IEnumerable enumerable)) return 0f;

            float penalty = 0f;
            foreach (object ov in enumerable)
            {
                if (ov == null) continue;

                // Respect fog-of-war: Public = 0, TeamKnown = 1 (same team only), SensorDetectable = 2 (ignored).
                int vis = Convert.ToInt32(ovVisibility.GetValue(ov));
                if (vis == 1)
                {
                    string owner = ovOwningTeamId != null ? ovOwningTeamId.GetValue(ov) as string : null;
                    if (!string.Equals(owner, actor.TeamId, StringComparison.Ordinal)) continue;
                }
                else if (vis != 0)
                {
                    continue;
                }

                float stepDmg = ReadFloat(ovStepDamage, ov);
                float stepHeat = ReadFloat(ovStepHeat, ov);
                float stepStab = ReadFloat(ovStepInstability, ov);
                float stopChance = ReadFloat(ovStopOnTrigger, ov);

                if (stepDmg > 0f || stopChance > 0f) penalty += 360f;
                if (stepHeat > 0f) penalty += 240f + Mathf.Min(stepHeat * 6f, 200f);
                if (stepStab > 0f) penalty += 100f;

                if (isEndpoint)
                {
                    float endDmg = ReadFloat(ovEndDamage, ov);
                    float endHeat = ReadFloat(ovEndHeat, ov);
                    float endStab = ReadFloat(ovEndInstability, ov);
                    if (endDmg > 0f) penalty += 360f;
                    if (endHeat > 0f) penalty += 240f + Mathf.Min(endHeat * 6f, 200f);
                    if (endStab > 0f) penalty += 100f;
                }

                if (maskEvaluator != null && ovDesignMaskId != null && combat.DataManager != null && combat.DataManager.DesignMaskDefs != null)
                {
                    string maskId = ovDesignMaskId.GetValue(ov) as string;
                    if (!string.IsNullOrEmpty(maskId) && combat.DataManager.DesignMaskDefs.TryGet(maskId, out DesignMaskDef mask))
                    {
                        penalty += maskEvaluator(mask, isEndpoint);
                    }
                }
            }
            return penalty;
        }

        private static float ReadFloat(FieldInfo field, object instance)
        {
            if (field == null) return 0f;
            object val = field.GetValue(instance);
            return val is float f ? f : 0f;
        }
    }
}
