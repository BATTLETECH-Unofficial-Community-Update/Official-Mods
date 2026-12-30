using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.ModSupport;
using HarmonyLib;

namespace UCURetailECMTweak;

/// <summary>
/// Whether another mod deals with ECM. If one does, this mod does nothing at all, so that the other mod's rules stand as its author
/// made them. Asked once, when the game first needs the answer: by then every mod is loaded.
/// </summary>
internal static class OtherEcm
{
    private static readonly string[] PartTypes = { "UpgradeDef", "HeatSinkDef", "WeaponDef", "AbilityDef" };

    private static bool? found;

    public static bool Found
    {
        get
        {
            if (found == null)
            {
                string what = LoadedMod() ?? PartOrAiFile() ?? Patch();
                found = what != null;
                ModEntry.Log(what == null ? "No other mod changes ECM, so this one is on." : $"Another mod changes ECM ({what}), so this one does nothing.");
            }

            return found.Value;
        }
    }

    private static string LoadedMod() =>
        ModLoader.GetCombinedModStatus()
            .Where(mod => mod.Value is { enabled: true } && mod.Key != ModEntry.ModName && EcmNames.IsEcm(mod.Key))
            .Select(mod => "mod " + mod.Key).FirstOrDefault();

    // The game's own parts are in a bundle or its own data folder. A part that a mod replaces or merges into is a file under Mods.
    private static string PartOrAiFile()
    {
        foreach (VersionManifestEntry entry in UnityGameInstance.BattleTechGame.DataManager.ResourceLocator.AllEntries())
        {
            bool part = Array.IndexOf(PartTypes, entry.Type) >= 0 && EcmNames.IsEcm(entry.Id);
            bool ai = entry.Type == "BehaviorVariableScope" && entry.Id == "global";
            if ((part || ai) && entry.IsFileAsset && IsFromMod(entry.FilePath) && (part || EcmNames.ChangesPull(File.ReadAllText(entry.FilePath))))
            {
                return entry.FilePath;
            }
        }

        return null;
    }

    private static bool IsFromMod(string path) =>
        Path.GetFullPath(path).StartsWith(ModEntry.ModsFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static string Patch()
    {
        foreach (MethodBase method in EcmMethods())
        {
            string owner = Harmony.GetPatchInfo(method)?.Owners.FirstOrDefault(id => id != ModEntry.HarmonyId);
            if (owner != null)
            {
                return $"{owner} patches {method.DeclaringType?.Name}.{method.Name}";
            }
        }

        return null;
    }

    private static IEnumerable<MethodBase> EcmMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(AbstractActor), nameof(AbstractActor.IsGhosted));
        yield return AccessTools.PropertyGetter(typeof(AbstractActor), nameof(AbstractActor.StealthPipsTotal));
        yield return AccessTools.PropertyGetter(typeof(AbstractActor), nameof(AbstractActor.StealthPipsCurrent));
        yield return AccessTools.PropertyGetter(typeof(AbstractActor), nameof(AbstractActor.GhostSpottedCount));
        yield return AccessTools.Method(typeof(AbstractActor), nameof(AbstractActor.AddGhostSpotter));
        yield return AccessTools.Method(typeof(AbstractActor), nameof(AbstractActor.RemoveGhostSpotter));
        yield return AccessTools.Method(typeof(PreferHostileECMPositionFactor), nameof(PreferHostileECMPositionFactor.EvaluateInfluenceMapFactorAtPosition));
        yield return AccessTools.Method(typeof(FactorUtil), nameof(FactorUtil.ChangesInECMAuraState));
        yield return AccessTools.Method(typeof(AITeam), "GetUnitThatCanReachECM");
    }
}
