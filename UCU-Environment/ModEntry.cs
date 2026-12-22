using System.Reflection;
using BattleTech.Rendering.Trees;
using HarmonyLib;
using UnityEngine;

namespace UCUEnvironment
{
    public static class ModEntry
    {
        public static ModSettings Settings { get; private set; }

        public static void Init(string directory, string settingsJSON)
        {
            Settings = ModSettings.Load(directory, settingsJSON);
            if (!Settings.Enabled)
            {
                Debug.Log("[UCU-Environment] Disabled via settings.");
                return;
            }

            // Guard against older UCU builds lacking multi-submesh tree rendering support.
            if (typeof(QuadTreePrototype).GetMethod("GetMaterial", new[] { typeof(int), typeof(int) }) == null)
            {
                Debug.LogError("[UCU-Environment] This version of UCU does not support multi-submesh trees (requires UCU 3.x with multi-submesh tree support). Disabling UCU-Environment so retail trees remain intact.");
                return;
            }

            TreeReplacer.Initialize(directory, Settings);

            var harmony = new Harmony("com.btucu.ucu.environment");
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Debug.Log(
                $"[UCU-Environment] Initialized (Highlands={Settings.ReplaceHighlandsTrees}, Lowlands={Settings.ReplaceLowlandsTrees}, " +
                $"TundraPolar={Settings.ReplaceTundraPolarTrees}, Jungle={Settings.ReplaceJungleTrees}, Desert={Settings.ReplaceDesertTrees}, " +
                $"Badlands={Settings.ReplaceBadlandsTrees}, ExcludeAiGeneratedAssets={Settings.ExcludeAiGeneratedAssets}).");
        }
    }
}
