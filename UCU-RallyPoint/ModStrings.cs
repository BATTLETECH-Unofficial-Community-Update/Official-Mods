using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Uses UCU's UcuModStrings catalog when available and falls back to reading localization/en-US.json directly
    /// on retail 1.9.1.
    /// </summary>
    internal static class ModStrings
    {
        private static Func<string, string> ucuCatalogGet;
        private static Dictionary<string, string> fallbackStrings = new Dictionary<string, string>(StringComparer.Ordinal);
        private static Delegate cultureChangedDelegate;

        public static event Action CultureChanged;

        public static void Init(string modDirectory)
        {
            LoadFallbackJson(modDirectory);
            TryBindUcuModStrings(modDirectory);
        }

        public static string Get(string key, string fallback)
        {
            if (ucuCatalogGet != null)
            {
                string value = ucuCatalogGet(key);
                if (!string.IsNullOrEmpty(value) && value != key)
                {
                    return value;
                }
            }

            if (fallbackStrings != null && fallbackStrings.TryGetValue(key, out string local) && !string.IsNullOrEmpty(local))
            {
                return local;
            }
            return fallback;
        }

        private static void LoadFallbackJson(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return;
            string path = Path.Combine(modDirectory, "localization", "en-US.json");
            if (!File.Exists(path)) return;
            try
            {
                string json = File.ReadAllText(path);
                fallbackStrings = JsonConvert.DeserializeObject<Dictionary<string, string>>(json)
                    ?? new Dictionary<string, string>(StringComparer.Ordinal);
            }
            catch (IOException e)
            {
                Main.Log.LogWarning("Could not read fallback localization file: " + path, e);
            }
            catch (UnauthorizedAccessException e)
            {
                Main.Log.LogWarning("Could not read fallback localization file: " + path, e);
            }
            catch (JsonException e)
            {
                Main.Log.LogWarning("Could not parse fallback localization file: " + path, e);
            }
        }

        private static void TryBindUcuModStrings(string modDirectory)
        {
            Type modStringsType = AccessTools.TypeByName("BattleTech.UcuModStrings");
            if (modStringsType == null) return;

            MethodInfo registerMethod = AccessTools.Method(
                modStringsType,
                "Register",
                new[] { typeof(string), typeof(string), typeof(string) });
            if (registerMethod == null) return;

            try
            {
                object catalog = registerMethod.Invoke(null, new object[] { "UCU-RallyPoint", modDirectory, "localization" });
                if (catalog != null)
                {
                    MethodInfo getMethod = AccessTools.Method(catalog.GetType(), "Get", new[] { typeof(string) });
                    if (getMethod != null)
                    {
                        ucuCatalogGet = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), catalog, getMethod);
                    }
                }

                EventInfo evt = modStringsType.GetEvent("CultureChanged", BindingFlags.Public | BindingFlags.Static);
                if (evt != null && cultureChangedDelegate == null)
                {
                    MethodInfo handler = typeof(ModStrings).GetMethod(nameof(OnUcuCultureChanged), BindingFlags.NonPublic | BindingFlags.Static);
                    ParameterInfo[] evtParams = evt.EventHandlerType.GetMethod("Invoke")?.GetParameters();
                    if (handler != null && evtParams != null && evtParams.Length == 1)
                    {
                        MethodInfo closed = handler.MakeGenericMethod(evtParams[0].ParameterType);
                        cultureChangedDelegate = Delegate.CreateDelegate(evt.EventHandlerType, closed);
                        evt.AddEventHandler(null, cultureChangedDelegate);
                    }
                }
            }
            catch (TargetInvocationException e)
            {
                Main.Log.LogWarning("UcuModStrings.Register failed; using built-in en-US.json.", e);
                ucuCatalogGet = null;
            }
            catch (ArgumentException e)
            {
                Main.Log.LogWarning("Could not bind UcuModStrings delegate; using built-in en-US.json.", e);
                ucuCatalogGet = null;
            }
        }

        private static void OnUcuCultureChanged<T>(T _)
        {
            CultureChanged?.Invoke();
        }
    }
}
