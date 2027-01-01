using System;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HBS.Logging;

namespace UCUSaveManager;

/// <summary>ModTek entry point and settings owner. Mod Options writes the settings while the game runs.</summary>
public static class ModEntry
{
    internal const string ModName = "UCU-SaveManager";

    internal static readonly ILog Log = Logger.GetLogger(ModName, LogLevel.Log);

    public static ModSettings Settings { get; private set; } = new ModSettings();

    public static void Init(string modDirectory, string settingsJson)
    {
        Settings = ModSettings.Load(Path.Combine(modDirectory, "settings.json"), out string error);
        if (error != null) Log.LogWarning("settings.json could not be read, so the defaults are in use: " + error);
        ModStrings.Init(modDirectory);
        ModPack.Find(modDirectory);
        var harmony = new Harmony("btucu.savemanager");
        try
        {
            // Looks up every private part of the game that the mod uses now, so that a game without one is left alone instead of failing in the middle of a save.
            foreach (Type type in typeof(ModEntry).Assembly.GetTypes()) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            harmony.PatchAll(typeof(ModEntry).Assembly);
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Log.LogError("Not installed: the save and load screens aren't the ones this version knows.", e);
        }
    }
}
