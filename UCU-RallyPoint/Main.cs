using System;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using HBS.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using UnityEngine;

namespace UCU_RallyPoint
{
    public sealed class Settings
    {
        [JsonConverter(typeof(StringEnumConverter))]
        public KeyCode MoveKey = KeyCode.R;

        public bool RequireAlt = true;

        [JsonConverter(typeof(StringEnumConverter))]
        public KeyCode SetKey = KeyCode.None;

        public bool AllowJump = true;

        internal string FormatMoveShortcut()
        {
            if (MoveKey == KeyCode.None) return string.Empty;
            string keyName = MoveKey.ToString().ToUpperInvariant();
            return RequireAlt ? "ALT+" + keyName : keyName;
        }
    }

    public static class Main
    {
        internal static readonly ILog Log = HBS.Logging.Logger.GetLogger("UCU-RallyPoint");

        internal static Settings Settings { get; private set; } = new Settings();

        public static void Init(string directory, string settings)
        {
            ModStrings.Init(directory);
            if (!string.IsNullOrWhiteSpace(settings))
            {
                try
                {
                    Settings = JsonConvert.DeserializeObject<Settings>(settings) ?? new Settings();
                }
                catch (JsonException e)
                {
                    Log.LogError("Could not read settings from mod.json; using defaults.", e);
                    Settings = new Settings();
                }
            }

            var harmony = new Harmony("btucu.rallypoint");
            try
            {
                harmony.PatchAll(typeof(Main).Assembly);
                UcuCompat.RegisterCoopRallySuppression();
            }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Log.LogError("UCU-RallyPoint could not patch this game build and was disabled.", e);
            }
        }
    }

    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.Init))]
    internal static class HudInitPatch
    {
        private static void Postfix(CombatHUD __instance, CombatGameState Combat)
        {
            if (__instance == null || Combat == null) return;
            RallyCameraGuard.Clear();
            RallyVoGuard.Clear();
            var controller = __instance.GetComponent<RallyController>() ?? __instance.gameObject.AddComponent<RallyController>();
            controller.Init(__instance, Combat);
        }
    }

    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.OnCombatGameDestroyed))]
    internal static class HudDestroyedPatch
    {
        private static void Prefix(CombatHUD __instance)
        {
            RallyCameraGuard.Clear();
            RallyVoGuard.Clear();
            if (__instance == null) return;
            var controller = __instance.GetComponent<RallyController>();
            if (controller != null) UnityEngine.Object.DestroyImmediate(controller);
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "ProcessLeftClick")]
    internal static class SelectionLeftClickPatch
    {
        private static bool Prefix(Vector3 worldPos, ref bool __result)
        {
            if (!RallyController.TryConsumePickLeftClick(worldPos)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "ProcessClickedActor")]
    internal static class SelectionClickedActorPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!RallyController.IsPickingActive) return true;
            if (CameraControl.Instance != null)
            {
                RallyController.TryConsumePickLeftClick(CameraControl.Instance.ScreenToGroundPosition);
            }
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "ProcessRightRelease")]
    internal static class SelectionRightReleasePatch
    {
        private static bool Prefix(ref float ___timeRightButtonHeld)
        {
            if (___timeRightButtonHeld < 0.15f && RallyController.TryConsumePickCancel())
            {
                ___timeRightButtonHeld = 0f;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "BackOutOneStep")]
    internal static class SelectionBackOutPatch
    {
        private static bool Prefix()
        {
            return !RallyController.TryConsumePickCancel();
        }
    }

    [HarmonyPatch(typeof(ActorMovementSequence), "ShowCamera")]
    internal static class MoveCameraPatch
    {
        private static bool Prefix(ActorMovementSequence __instance)
        {
            return __instance == null || !RallyCameraGuard.ShouldSuppress(__instance.owningActor);
        }
    }

    [HarmonyPatch(typeof(MechJumpSequence), "ShowCamera")]
    internal static class JumpCameraPatch
    {
        private static bool Prefix(MechJumpSequence __instance)
        {
            return __instance == null || !RallyCameraGuard.ShouldSuppress(__instance.owningActor);
        }
    }

    [HarmonyPatch(typeof(ActorMovementSequence), nameof(ActorMovementSequence.OnAdded))]
    internal static class MoveOnAddedVoPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ActorMovementSequence __instance, out bool __state)
        {
            __state = __instance != null && RallyCameraGuard.ShouldSuppress(__instance.owningActor);
            if (__state)
            {
                int rootGuid = __instance.RootSequenceGUID == -1 ? __instance.SequenceGUID : __instance.RootSequenceGUID;
                RallyVoGuard.BeginScope($"MechMovementSequence_{rootGuid}_{__instance.SequenceGUID}");
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static Exception Finalizer(bool __state, Exception __exception)
        {
            if (__state) RallyVoGuard.EndScope(invokePendingCallback: __exception == null);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(MechJumpSequence), nameof(MechJumpSequence.OnAdded))]
    internal static class JumpOnAddedVoPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(MechJumpSequence __instance, out bool __state)
        {
            __state = __instance != null && RallyCameraGuard.ShouldSuppress(__instance.owningActor);
            if (__state)
            {
                int rootGuid = __instance.RootSequenceGUID == -1 ? __instance.SequenceGUID : __instance.RootSequenceGUID;
                RallyVoGuard.BeginScope($"MechJumpSequence_{rootGuid}_{__instance.SequenceGUID}");
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static Exception Finalizer(bool __state, Exception __exception)
        {
            if (__state) RallyVoGuard.EndScope(invokePendingCallback: __exception == null);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(AbstractActor), nameof(AbstractActor.PlayDoneVO))]
    internal static class PlayDoneVoPatch
    {
        private static bool Prefix(AbstractActor __instance)
        {
            return __instance == null || !RallyCameraGuard.ShouldSuppress(__instance);
        }
    }

    [HarmonyPatch(typeof(AudioEventManager), nameof(AudioEventManager.CreateVOQueue))]
    internal static class CreateVoQueuePatch
    {
        private static bool Prefix(
            string id,
            MessageCenterMessage queueCompleteMessage,
            AkCallbackManager.EventCallback queueCompleteCallback,
            ref VOQueue __result)
        {
            if (!RallyVoGuard.TrySuppressCreate(id, queueCompleteMessage, queueCompleteCallback)) return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(AudioEventManager), nameof(AudioEventManager.QueueVOEvent))]
    internal static class QueueVoEventPatch
    {
        private static bool Prefix(string queueId)
        {
            return !RallyVoGuard.IsQueueSuppressed(queueId);
        }
    }

    [HarmonyPatch(typeof(AudioEventManager), nameof(AudioEventManager.StartVOQueue))]
    internal static class StartVoQueuePatch
    {
        private static bool Prefix()
        {
            if (!RallyVoGuard.TryConsumeSuppressedStart(out AkCallbackManager.EventCallback pendingCallback)) return true;
            pendingCallback?.Invoke(null, AkCallbackType.AK_EndOfEvent, null);
            return false;
        }
    }
}
