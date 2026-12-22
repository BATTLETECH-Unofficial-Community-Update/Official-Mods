using System;
using System.Collections.Generic;
using System.IO;
using BattleTech.Rendering.Trees;
using Gaia;
using HarmonyLib;
using UnityEngine;

namespace UCUEnvironment
{
    public static class TreeReplacer
    {
        private sealed class ReplacementEntry
        {
            public readonly string RetailPrefabName;
            public readonly string ReplacementPrefabName;
            public readonly string Biome;
            public readonly string BundleFile;
            public readonly bool AiGenerated;

            public ReplacementEntry(string retailPrefabName, string replacementPrefabName, string biome, string bundleFile, bool aiGenerated)
            {
                RetailPrefabName = retailPrefabName;
                ReplacementPrefabName = replacementPrefabName;
                Biome = biome;
                BundleFile = bundleFile;
                AiGenerated = aiGenerated;
            }
        }

        private const string HighlandsBundle = "ucu_env_highlands";
        private const string LowlandsBundle = "ucu_env_lowlands";
        private const string TundraPolarBundle = "ucu_env_tundra_polar";
        private const string JungleBundle = "ucu_env_jungle";
        private const string DesertBundle = "ucu_env_desert";
        private const string BadlandsBundle = "ucu_env_badlands";

        // All procedural Blender + Cycles HD tree replacements covering 74/74 retail envPrfTree_* prefabs:
        // Highlands (26) + Lowlands (12) + Tundra (9) + Polar (7) + Jungle (4) + Desert (10) + Badlands (6).
        // Every asset is 100% procedural Blender + Cycles (AiGenerated = false).
        private static readonly ReplacementEntry[] Manifest =
        {
            // ---- Highlands (26 prefabs + placed-tree aliases) ----
            Entry("envPrfTree_tallPine_highland_spring_shapeA_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_spring_shapeB_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_spring_shapeC_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeC", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_spring_shapeD_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeD", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_spring_shapeE_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeE", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_spring_shapeF_destruct_whole", "ucuPrfTree_tallPine_highland_spring_shapeF", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeA_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeB_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeC_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeC", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeD_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeD", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeE_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeE", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPine_highland_fall_shapeF_destruct_whole", "ucuPrfTree_tallPine_highland_fall_shapeF", "highlands", HighlandsBundle),

            Entry("envPrfTree_tallScotsPine_highland_spring_shapeB_destruct_whole", "ucuPrfTree_tallScotsPine_highland_spring_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallScotsPine_highland_fall_shapeB_destruct_whole", "ucuPrfTree_tallScotsPine_highland_fall_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_shortScotsPine_highland_spring_shapeA_destruct_whole", "ucuPrfTree_shortScotsPine_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_shortScotsPine_highland_fall_shapeA_destruct_whole", "ucuPrfTree_shortScotsPine_highland_fall_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_singleScotsPine_highland_spring_shapeA", "ucuPrfTree_shortScotsPine_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_singleScotsPine_highland_fall_shapeA", "ucuPrfTree_shortScotsPine_highland_fall_shapeA", "highlands", HighlandsBundle),

            Entry("envPrfTree_shortOak_highland_spring_shapeA_destruct_whole", "ucuPrfTree_shortOak_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_shortOak_highland_spring_shapeB_destruct_whole", "ucuPrfTree_shortOak_highland_spring_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_shortOak_highland_fall_shapeA_destruct_whole", "ucuPrfTree_shortOak_highland_fall_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_shortOak_highland_fall_shapeB_destruct_whole", "ucuPrfTree_shortOak_highland_fall_shapeB", "highlands", HighlandsBundle),

            Entry("envPrfTree_mountainAsh_highland_spring_shapeB_destruct_whole", "ucuPrfTree_mountainAsh_highland_spring_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_mountainAsh_highland_fall_shapeB_destruct_whole", "ucuPrfTree_mountainAsh_highland_fall_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_mountainAsh_highland_spring_shapeA_destruct_whole", "ucuPrfTree_mountainAsh_highland_spring_shapeB", "highlands", HighlandsBundle),
            Entry("envPrfTree_mountainAsh_highland_fall_shapeA_destruct_whole", "ucuPrfTree_mountainAsh_highland_fall_shapeB", "highlands", HighlandsBundle),

            Entry("envPrfTree_tallFallenPine_highland_spring_shapeA", "ucuPrfTree_tallFallenPine_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallFallenPine_highland_fall_shapeA", "ucuPrfTree_tallFallenPine_highland_fall_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPineStump_highland_spring_shapeA", "ucuPrfTree_tallPineStump_highland_spring_shapeA", "highlands", HighlandsBundle),
            Entry("envPrfTree_tallPineStump_highland_fall_shapeA", "ucuPrfTree_tallPineStump_highland_fall_shapeA", "highlands", HighlandsBundle),

            // ---- Wave 1: Lowlands (Spring & Fall = 12 prefabs) ----
            Entry("envPrfTree_shortAlder_lowland_spring_shapeA_destruct_whole", "ucuPrfTree_shortAlder_lowland_spring_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortAlder_lowland_spring_shapeB_destruct_whole", "ucuPrfTree_shortAlder_lowland_spring_shapeB", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortAlder_lowland_fall_shapeA_destruct_whole", "ucuPrfTree_shortAlder_lowland_fall_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortAlder_lowland_fall_shapeB_destruct_whole", "ucuPrfTree_shortAlder_lowland_fall_shapeB", "lowlands", LowlandsBundle),

            Entry("envPrfTree_shortYew_lowland_spring_shapeA_destruct_whole", "ucuPrfTree_shortYew_lowland_spring_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortYew_lowland_spring_shapeB_destruct_whole", "ucuPrfTree_shortYew_lowland_spring_shapeB", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortYew_lowland_fall_shapeA_destruct_whole", "ucuPrfTree_shortYew_lowland_fall_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_shortYew_lowland_fall_shapeB_destruct_whole", "ucuPrfTree_shortYew_lowland_fall_shapeB", "lowlands", LowlandsBundle),

            Entry("envPrfTree_tallElm_lowland_spring_shapeA_destruct_whole", "ucuPrfTree_tallElm_lowland_spring_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_tallElm_lowland_spring_shapeB_destruct_whole", "ucuPrfTree_tallElm_lowland_spring_shapeB", "lowlands", LowlandsBundle),
            Entry("envPrfTree_tallElm_lowland_fall_shapeA_destruct_whole", "ucuPrfTree_tallElm_lowland_fall_shapeA", "lowlands", LowlandsBundle),
            Entry("envPrfTree_tallElm_lowland_fall_shapeB_destruct_whole", "ucuPrfTree_tallElm_lowland_fall_shapeB", "lowlands", LowlandsBundle),

            // ---- Wave 1: Tundra Frozen (9 prefabs) ----
            Entry("envPrfTree_shortAlder_tundra_frozen_shapeA_destruct_whole", "ucuPrfTree_shortAlder_tundra_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_shortAlder_tundra_frozen_shapeB_destruct_whole", "ucuPrfTree_shortAlder_tundra_frozen_shapeB", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_tallElm_tundra_frozen_shapeA_destruct_whole", "ucuPrfTree_tallElm_tundra_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_tallElm_tundra_frozen_shapeB_destruct_whole", "ucuPrfTree_tallElm_tundra_frozen_shapeB", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_tundra_frozen_shapeA_destruct_whole", "ucuPrfTree_snowPine_tundra_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_tundra_frozen_shapeB_destruct_whole", "ucuPrfTree_snowPine_tundra_frozen_shapeB", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_tundra_frozen_shapeC_destruct_whole", "ucuPrfTree_snowPine_tundra_frozen_shapeC", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_deadWood_tundra_frozen_shapeA_destruct_whole", "ucuPrfTree_deadWood_tundra_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_deadWood_tundra_frozen_shapeB_destruct_whole", "ucuPrfTree_deadWood_tundra_frozen_shapeB", "tundra_polar", TundraPolarBundle),

            // ---- Wave 1: Polar Frozen (7 prefabs) ----
            Entry("envPrfTree_birch_polar_frozen_shapeA_destruct_whole", "ucuPrfTree_birch_polar_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_polar_frozen_shapeA_destruct_whole", "ucuPrfTree_snowPine_polar_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_polar_frozen_shapeB_destruct_whole", "ucuPrfTree_snowPine_polar_frozen_shapeB", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_snowPine_polar_frozen_shapeC_destruct_whole", "ucuPrfTree_snowPine_polar_frozen_shapeC", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_deadWood_polar_frozen_shapeA_destruct_whole", "ucuPrfTree_deadWood_polar_frozen_shapeA", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_deadWood_polar_frozen_shapeB_destruct_whole", "ucuPrfTree_deadWood_polar_frozen_shapeB", "tundra_polar", TundraPolarBundle),
            Entry("envPrfTree_deadWood_polar_frozen_shapeC_destruct_whole", "ucuPrfTree_deadWood_polar_frozen_shapeC", "tundra_polar", TundraPolarBundle),

            // ---- Wave 2: Jungle Tropical (4 prefabs) ----
            Entry("envPrfTree_shortficus_jungle_tropical_shapeA", "ucuPrfTree_shortficus_jungle_tropical_shapeA", "jungle", JungleBundle),
            Entry("envPrfTree_tallficus_jungle_tropical_shapeA", "ucuPrfTree_tallficus_jungle_tropical_shapeA", "jungle", JungleBundle),
            Entry("envPrfTree_shortPalm_jungle_tropical_shapeA", "ucuPrfTree_shortPalm_jungle_tropical_shapeA", "jungle", JungleBundle),
            Entry("envPrfTree_tallPalm_jungle_tropical_shapeB", "ucuPrfTree_tallPalm_jungle_tropical_shapeB", "jungle", JungleBundle),

            // ---- Wave 2: Desert Parched (10 prefabs) ----
            Entry("envPrfTree_bluePaloVerde_desert_parched_shapeA_destruct_whole", "ucuPrfTree_bluePaloVerde_desert_parched_shapeA", "desert", DesertBundle),
            Entry("envPrfTree_bluePaloVerde_desert_parched_shapeB_destruct_whole", "ucuPrfTree_bluePaloVerde_desert_parched_shapeB", "desert", DesertBundle),
            Entry("envPrfTree_bluePaloVerde_desert_parched_shapeC_destruct_whole", "ucuPrfTree_bluePaloVerde_desert_parched_shapeC", "desert", DesertBundle),
            Entry("envPrfTree_ironWood_desert_parched_shapeA_destruct_whole", "ucuPrfTree_ironWood_desert_parched_shapeA", "desert", DesertBundle),
            Entry("envPrfTree_ironWood_desert_parched_shapeB_destruct_whole", "ucuPrfTree_ironWood_desert_parched_shapeB", "desert", DesertBundle),
            Entry("envPrfTree_ironWood_desert_parched_shapeC_destruct_whole", "ucuPrfTree_ironWood_desert_parched_shapeC", "desert", DesertBundle),
            Entry("envPrfTree_utahJuniper_desert_parched_shapeA_destruct_whole", "ucuPrfTree_utahJuniper_desert_parched_shapeA", "desert", DesertBundle),
            Entry("envPrfTree_utahJuniper_desert_parched_shapeB_destruct_whole", "ucuPrfTree_utahJuniper_desert_parched_shapeB", "desert", DesertBundle),
            Entry("envPrfTree_utahJuniper_desert_parched_shapeC_destruct_whole", "ucuPrfTree_utahJuniper_desert_parched_shapeC", "desert", DesertBundle),
            Entry("envPrfTree_utahJuniper_desert_parched_shapeD_destruct_whole", "ucuPrfTree_utahJuniper_desert_parched_shapeD", "desert", DesertBundle),

            // ---- Wave 2: Badlands Parched (6 prefabs) ----
            Entry("envPrfTree_largeDead_badlands_parched_shapeA", "ucuPrfTree_largeDead_badlands_parched_shapeA", "badlands", BadlandsBundle),
            Entry("envPrfTree_largeDead_badlands_parched_shapeB", "ucuPrfTree_largeDead_badlands_parched_shapeB", "badlands", BadlandsBundle),
            Entry("envPrfTree_smallDead_badlands_parched_shapeA", "ucuPrfTree_smallDead_badlands_parched_shapeA", "badlands", BadlandsBundle),
            Entry("envPrfTree_smallDead_badlands_parched_shapeB", "ucuPrfTree_smallDead_badlands_parched_shapeB", "badlands", BadlandsBundle),
            Entry("envPrfTree_smallDead_badlands_parched_shapeC", "ucuPrfTree_smallDead_badlands_parched_shapeC", "badlands", BadlandsBundle),
            Entry("envPrfTree_smallDead_badlands_parched_shapeD", "ucuPrfTree_smallDead_badlands_parched_shapeD", "badlands", BadlandsBundle),
        };

        private static ReplacementEntry Entry(string retail, string replacement, string biome, string bundleFile)
            => new ReplacementEntry(retail, replacement, biome, bundleFile, aiGenerated: false);

        private static string _modDirectory;
        private static ModSettings _settings;
        private static readonly Dictionary<string, AssetBundle> _loadedBundles
            = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _attemptedBundles
            = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ReplacementEntry> _entriesByRetailName
            = new Dictionary<string, ReplacementEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GameObject> _loadedPrefabs
            = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        internal static void Initialize(string modDirectory, ModSettings settings)
        {
            _modDirectory = modDirectory;
            _settings = settings;
            _entriesByRetailName.Clear();
            foreach (ReplacementEntry entry in Manifest)
            {
                _entriesByRetailName[entry.RetailPrefabName] = entry;
            }
        }

        private static bool IsBiomeEnabled(string biome)
        {
            if (_settings == null || !_settings.Enabled)
            {
                return false;
            }
            switch (biome)
            {
                case "highlands": return _settings.ReplaceHighlandsTrees;
                case "lowlands": return _settings.ReplaceLowlandsTrees;
                case "tundra_polar": return _settings.ReplaceTundraPolarTrees;
                case "jungle": return _settings.ReplaceJungleTrees;
                case "desert": return _settings.ReplaceDesertTrees;
                case "badlands": return _settings.ReplaceBadlandsTrees;
                default: return false;
            }
        }

        private static bool EnsureBundleLoaded(string bundleFile)
        {
            if (_loadedBundles.TryGetValue(bundleFile, out AssetBundle existing))
            {
                if (existing != null)
                {
                    return true;
                }
                // Bundle was externally unloaded/destroyed: clear stale prefab refs and allow reload.
                _loadedBundles.Remove(bundleFile);
                _attemptedBundles.Remove(bundleFile);
                foreach (ReplacementEntry entry in Manifest)
                {
                    if (string.Equals(entry.BundleFile, bundleFile, StringComparison.OrdinalIgnoreCase))
                    {
                        _loadedPrefabs.Remove(entry.RetailPrefabName);
                    }
                }
            }
            else if (_attemptedBundles.Contains(bundleFile))
            {
                return false;
            }
            _attemptedBundles.Add(bundleFile);

            if (string.IsNullOrEmpty(_modDirectory))
            {
                return false;
            }

            string bundlePath = Path.Combine(_modDirectory, "bundle", bundleFile);
            if (!File.Exists(bundlePath))
            {
                Debug.LogWarning($"[UCU-Environment] Bundle not found at '{bundlePath}'.");
                return false;
            }

            AssetBundle ab = AssetBundle.LoadFromFile(bundlePath);
            if (ab == null)
            {
                Debug.LogError($"[UCU-Environment] Failed to load AssetBundle '{bundlePath}'.");
                return false;
            }
            _loadedBundles[bundleFile] = ab;

            Shader liveVegShader = Resources.Load<Shader>("hbs-shaders/bt-vegetation") ?? Shader.Find("BT_Vegetation");
            var loadedByReplacementName = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            var missingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int uniqueLoaded = 0;
            int uniqueExpected = 0;

            foreach (ReplacementEntry entry in Manifest)
            {
                if (!string.Equals(entry.BundleFile, bundleFile, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!loadedByReplacementName.TryGetValue(entry.ReplacementPrefabName, out GameObject prefab))
                {
                    if (missingNames.Contains(entry.ReplacementPrefabName))
                    {
                        continue;
                    }
                    uniqueExpected++;
                    prefab = ab.LoadAsset<GameObject>(entry.ReplacementPrefabName);
                    if (prefab == null)
                    {
                        missingNames.Add(entry.ReplacementPrefabName);
                        Debug.LogWarning($"[UCU-Environment] Prefab '{entry.ReplacementPrefabName}' missing from {bundleFile}.");
                        continue;
                    }
                    if (liveVegShader != null)
                    {
                        RebindVegetationShader(prefab, liveVegShader);
                    }
                    loadedByReplacementName[entry.ReplacementPrefabName] = prefab;
                    uniqueLoaded++;
                }
                _loadedPrefabs[entry.RetailPrefabName] = prefab;
            }

            if (_settings != null && _settings.LogVerbose)
            {
                Debug.Log($"[UCU-Environment] Loaded {uniqueLoaded}/{uniqueExpected} HD tree prefabs from {bundleFile}.");
            }
            return uniqueLoaded > 0;
        }

        private static void RebindVegetationShader(GameObject prefab, Shader liveVegShader)
        {
            var seen = new HashSet<Material>();
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                if (mats == null)
                {
                    continue;
                }
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null || !seen.Add(mat))
                    {
                        continue;
                    }
                    if (mat.shader == null
                        || mat.shader.name == "BT_Vegetation"
                        || mat.shader.name == "Hidden/InternalErrorShader")
                    {
                        int origQueue = mat.renderQueue;
                        bool alphaTest = mat.IsKeywordEnabled("_ALPHATEST_ON");
                        mat.shader = liveVegShader;
                        mat.renderQueue = origQueue;
                        if (alphaTest)
                        {
                            mat.EnableKeyword("_ALPHATEST_ON");
                        }
                        else
                        {
                            mat.DisableKeyword("_ALPHATEST_ON");
                        }
                    }
                }
            }
        }

        internal static bool TryGetReplacement(string rawPrefabName, out GameObject replacement)
        {
            replacement = null;
            if (_settings == null || !_settings.Enabled || string.IsNullOrEmpty(rawPrefabName))
            {
                return false;
            }

            string normalized = NormalizePrefabName(rawPrefabName);
            if (!_entriesByRetailName.TryGetValue(normalized, out ReplacementEntry entry))
            {
                return false;
            }
            if (!IsBiomeEnabled(entry.Biome))
            {
                return false;
            }
            if (_settings.ExcludeAiGeneratedAssets && entry.AiGenerated)
            {
                return false;
            }
            if (!EnsureBundleLoaded(entry.BundleFile))
            {
                return false;
            }
            return _loadedPrefabs.TryGetValue(normalized, out replacement) && replacement != null;
        }

        internal static string NormalizePrefabName(string name)
        {
            string s = name.Trim();
            while (s.EndsWith("(Clone)", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - "(Clone)".Length).TrimEnd();
            }
            int parenIdx = s.LastIndexOf(" (", StringComparison.Ordinal);
            if (parenIdx > 0 && s.EndsWith(")", StringComparison.Ordinal))
            {
                string inside = s.Substring(parenIdx + 2, s.Length - parenIdx - 3);
                if (int.TryParse(inside, out _))
                {
                    s = s.Substring(0, parenIdx).TrimEnd();
                }
            }
            return s;
        }

        internal static void ReplacePlacedSceneTrees()
        {
            if (_settings == null || !_settings.Enabled)
            {
                return;
            }

            var roots = new HashSet<GameObject>();
            foreach (string rootName in new[] { "Parent_Placed_Trees", "Parent_Stamp_Trees", "Parent_Terrain_Trees" })
            {
                GameObject found = GameObject.Find(rootName);
                if (found != null && found.activeInHierarchy)
                {
                    roots.Add(found);
                }
            }
            StampParent stampParent = UnityEngine.Object.FindAnyObjectByType<StampParent>();
            if (stampParent != null && stampParent.gameObject.activeInHierarchy)
            {
                roots.Add(stampParent.gameObject);
            }
            GameObject game = GameObject.Find("GAME");
            if (game != null)
            {
                Transform deco = game.transform.Find("Parent_Stamp_Deco");
                if (deco != null && deco.gameObject.activeInHierarchy)
                {
                    roots.Add(deco.gameObject);
                }
            }

            int replaced = 0;
            foreach (GameObject root in roots)
            {
                LODGroup[] groups = root.GetComponentsInChildren<LODGroup>(false);
                for (int i = 0; i < groups.Length; i++)
                {
                    LODGroup lg = groups[i];
                    if (lg == null)
                    {
                        continue;
                    }
                    if (!TryGetReplacement(lg.gameObject.name, out GameObject hdPrefab))
                    {
                        continue;
                    }
                    LODGroup hdLg = hdPrefab.GetComponent<LODGroup>();
                    if (hdLg == null)
                    {
                        continue;
                    }
                    ApplyLodGroupVisuals(lg, hdLg);
                    replaced++;
                }
            }

            if (replaced > 0 && _settings.LogVerbose)
            {
                Debug.Log($"[UCU-Environment] Replaced {replaced} placed/stamp biome tree LODGroups.");
            }
        }

        private static readonly int SizePropId = Shader.PropertyToID("_Size");

        private static void ApplyLodGroupVisuals(LODGroup dst, LODGroup src)
        {
            LOD[] dstLods = dst.GetLODs();
            LOD[] srcLods = src.GetLODs();
            if (dstLods == null || dstLods.Length == 0 || srcLods == null || srcLods.Length == 0)
            {
                return;
            }

            float sizeY = 1f;
            if (srcLods[0].renderers != null && srcLods[0].renderers.Length > 0 && srcLods[0].renderers[0] != null)
            {
                MeshFilter mf0 = srcLods[0].renderers[0].GetComponentInChildren<MeshFilter>();
                if (mf0 != null && mf0.sharedMesh != null && mf0.sharedMesh.bounds.size.y > 0.01f)
                {
                    sizeY = mf0.sharedMesh.bounds.size.y;
                }
            }

            var mpb = new MaterialPropertyBlock();
            for (int l = 0; l < dstLods.Length; l++)
            {
                int srcIdx = Mathf.Min(l, srcLods.Length - 1);
                if (dstLods[l].renderers == null || dstLods[l].renderers.Length == 0
                    || srcLods[srcIdx].renderers == null || srcLods[srcIdx].renderers.Length == 0)
                {
                    continue;
                }
                Renderer sr = srcLods[srcIdx].renderers[0];
                if (sr == null)
                {
                    continue;
                }
                MeshFilter smf = sr.GetComponentInChildren<MeshFilter>();
                for (int ri = 0; ri < dstLods[l].renderers.Length; ri++)
                {
                    Renderer dr = dstLods[l].renderers[ri];
                    if (dr == null)
                    {
                        continue;
                    }
                    if (ri == 0)
                    {
                        MeshFilter dmf = dr.GetComponentInChildren<MeshFilter>();
                        if (dmf != null && smf != null && smf.sharedMesh != null)
                        {
                            dmf.sharedMesh = smf.sharedMesh;
                        }
                        dr.sharedMaterials = sr.sharedMaterials;
                        dr.GetPropertyBlock(mpb);
                        mpb.SetFloat(SizePropId, sizeY);
                        dr.SetPropertyBlock(mpb);
                    }
                    else
                    {
                        dr.enabled = false;
                    }
                }
            }
            dst.RecalculateBounds();
        }
    }

    [HarmonyPatch(typeof(RenderTrees), "InitQuadTree")]
    internal static class RenderTrees_InitQuadTree_Patch
    {
        private static void Prefix()
        {
            TreeReplacer.ReplacePlacedSceneTrees();
        }
    }

    [HarmonyPatch(typeof(QuadTreePrototype), MethodType.Constructor, new[] { typeof(TreePrototype) })]
    internal static class QuadTreePrototype_TreePrototypeCtor_Patch
    {
        private static void Prefix(ref TreePrototype treePrototype)
        {
            if (treePrototype == null || treePrototype.prefab == null)
            {
                return;
            }
            if (TreeReplacer.TryGetReplacement(treePrototype.prefab.name, out GameObject hdPrefab))
            {
                treePrototype = new TreePrototype
                {
                    prefab = hdPrefab,
                    bendFactor = treePrototype.bendFactor
                };
            }
        }
    }

    [HarmonyPatch(typeof(QuadTreePrototype), MethodType.Constructor, new[] { typeof(LODGroup) })]
    internal static class QuadTreePrototype_LodGroupCtor_Patch
    {
        private static void Prefix(ref LODGroup treeLodGroup)
        {
            if (treeLodGroup == null)
            {
                return;
            }
            if (TreeReplacer.TryGetReplacement(treeLodGroup.gameObject.name, out GameObject hdPrefab))
            {
                LODGroup hdLg = hdPrefab.GetComponent<LODGroup>();
                if (hdLg != null)
                {
                    treeLodGroup = hdLg;
                }
            }
        }
    }
}
