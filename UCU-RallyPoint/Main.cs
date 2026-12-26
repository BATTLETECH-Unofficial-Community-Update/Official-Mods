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
}
