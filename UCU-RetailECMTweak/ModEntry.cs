using System.IO;
using System.Reflection;
using HarmonyLib;
using HBS.Logging;

namespace UCURetailECMTweak;

/// <summary>ModTek entry point and settings owner. Mod Options writes the settings while the game runs.</summary>
public static class ModEntry
{
    internal const string ModName = "UCU-RetailECMTweak";
    internal const string HarmonyId = "ucu.retailecmtweak";

    private static readonly ILog Logger = HBS.Logging.Logger.GetLogger(ModName, LogLevel.Log);

    public static ModSettings Settings { get; private set; } = new ModSettings();

    internal static string ModsFolder { get; private set; }

    public static void Init(string modDirectory, string settingsJson)
    {
        ModsFolder = Path.GetDirectoryName(Path.GetFullPath(modDirectory).TrimEnd(Path.DirectorySeparatorChar));
        Settings = ModSettings.Load(Path.Combine(modDirectory, "settings.json"), out string error);
        if (error != null)
        {
            Logger.LogWarning("settings.json could not be read, so the defaults are in use: " + error);
        }

        StealthCharges.Extra = Settings.ExtraCharges;
        new Harmony(HarmonyId).PatchAll(Assembly.GetExecutingAssembly());
    }

    internal static void Log(string message) => Logger.Log(message);
}
