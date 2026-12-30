using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace UCURetailECMTweak;

/// <summary>
/// How much the AI wants to be the first inside an enemy ECM field. It is the AI's general value: a unit role, faction or pilot with a
/// value of its own keeps it, as in the base game.
/// </summary>
[HarmonyPatch(typeof(CombatGameState), "_Init")]
internal static class AiPull
{
    private static readonly BehaviorVariableName[] Variables =
        { BehaviorVariableName.Float_PreferHostileECMFields, BehaviorVariableName.Float_SprintPreferHostileECMFields };

    private static void Postfix(GameInstance game)
    {
        if (OtherEcm.Found)
        {
            return;
        }

        float pull = Mathf.Clamp(ModEntry.Settings.AiPull, ModSettings.LeastPull, ModSettings.BaseGamePull);
        foreach (BehaviorVariableName variable in Variables)
        {
            game.BehaviorVariableScopeManager.GetGlobalScope().SetVariable(variable, new BehaviorVariableValue(pull));
        }

        ModEntry.Log($"AI pull into an enemy ECM field: {pull}.");
    }
}
