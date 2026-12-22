using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace UCUEnvironment
{
    public sealed class ModSettings
    {
        public bool Enabled { get; set; } = true;
        public bool ReplaceHighlandsTrees { get; set; } = true;
        public bool ReplaceLowlandsTrees { get; set; } = true;
        public bool ReplaceTundraPolarTrees { get; set; } = true;
        public bool ReplaceJungleTrees { get; set; } = true;
        public bool ReplaceDesertTrees { get; set; } = true;
        public bool ReplaceBadlandsTrees { get; set; } = true;
        public bool ExcludeAiGeneratedAssets { get; set; } = false;
        public bool LogVerbose { get; set; } = false;

        public static ModSettings Load(string modDirectory, string modJsonSettings)
        {
            var settings = new ModSettings();
            if (!string.IsNullOrWhiteSpace(modJsonSettings))
            {
                try
                {
                    JsonConvert.PopulateObject(modJsonSettings, settings);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UCU-Environment] Failed to parse mod.json Settings: {ex.Message}");
                }
            }

            // Optional user-created override file beside mod.json (settings.json)
            if (!string.IsNullOrEmpty(modDirectory))
            {
                string overridePath = Path.Combine(modDirectory, "settings.json");
                if (File.Exists(overridePath))
                {
                    try
                    {
                        JsonConvert.PopulateObject(File.ReadAllText(overridePath), settings);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[UCU-Environment] Failed to parse settings.json: {ex.Message}");
                    }
                }
            }

            return settings;
        }
    }
}
