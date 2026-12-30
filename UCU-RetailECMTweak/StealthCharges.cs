using System;
using System.Globalization;
using System.Linq;
using BattleTech;
using BattleTech.Network.Server;
using HarmonyLib;

namespace UCURetailECMTweak;

/// <summary>More Stealth Charges from the field of the two prototype ECM parts. The carrier is in its own field, so it gains them too.</summary>
[HarmonyPatch(typeof(UpgradeDef), nameof(UpgradeDef.FromJSON))]
internal static class StealthCharges
{
    private static readonly string[] Parts = { "Gear_Sensor_Prototype_ECM", "Gear_Sensor_Prototype_EWE" };

    // The parts are read once, so a change in Mod Options counts from the next start of the game.
    internal static int Extra;

    private static void Postfix(UpgradeDef __instance)
    {
        if (Extra <= 0 || Array.IndexOf(Parts, __instance.Description?.Id) < 0 || OtherEcm.Found)
        {
            return;
        }

        foreach (EffectData effect in __instance.statusEffects)
        {
            if (effect.effectType == EffectType.StatisticEffect && effect.targetingData.auraEffectType == AuraEffectType.ECM_GHOST)
            {
                int charges = int.Parse(effect.statisticData.modValue, CultureInfo.InvariantCulture) + Extra;
                effect.statisticData.modValue = charges.ToString(CultureInfo.InvariantCulture);
                ModEntry.Log($"{__instance.Description.Id}: {charges} Stealth Charges for each unit in the field.");
            }
        }
    }
}

/// <summary>
/// Both co-op players run every battle themselves, so the charges must be the same. The game compares the two lists of mods when a guest
/// joins and names the entry that differs. The AI settings are not part of it: only the host's AI thinks.
/// </summary>
[HarmonyPatch(typeof(CampaignCompatibility), nameof(CampaignCompatibility.LocalModIds))]
internal static class CoopJoinCheck
{
    private static void Postfix(ref string[] __result) =>
        __result = __result.Where(mod => mod != ModEntry.ModName).Append($"{ModEntry.ModName} (extra charges: {StealthCharges.Extra})").ToArray();
}
