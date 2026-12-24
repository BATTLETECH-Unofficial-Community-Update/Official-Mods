using System;
using BattleTech.UI;
using HarmonyLib;
using HBS.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace RadialWheels
{
    public sealed class Settings
    {
        public KeyCode ActionWheelKey = KeyCode.C;
        public KeyCode LanceWheelKey = KeyCode.X;
        public bool Controller = true;
    }

    public static class Main
    {
        internal static readonly ILog Log = HBS.Logging.Logger.GetLogger("RadialWheels");

        internal static Settings Settings { get; private set; } = new Settings();

        public static void Init(string directory, string settings)
        {
            try
            {
                Settings = JsonConvert.DeserializeObject<Settings>(settings) ?? new Settings();
            }
            catch (JsonException e)
            {
                Log.LogError("The settings in mod.json can't be read, so the defaults are used.", e);
            }
            var harmony = new Harmony("btucu.radialwheels");
            try
            {
                harmony.PatchAll(typeof(Main).Assembly);
            }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Log.LogError("Not installed: the battle screen isn't the one this version knows.", e);
            }
        }
    }

    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.Init))]
    internal static class HudInit
    {
        private static void Postfix(CombatHUD __instance)
        {
            var input = __instance.GetComponent<WheelInput>() ?? __instance.gameObject.AddComponent<WheelInput>();
            input.Init(__instance);
        }
    }

    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.OnCombatGameDestroyed))]
    internal static class HudDestroyed
    {
        private static void Prefix(CombatHUD __instance)
        {
            var input = __instance.GetComponent<WheelInput>();
            if (input != null) UnityEngine.Object.DestroyImmediate(input);
        }
    }
}
