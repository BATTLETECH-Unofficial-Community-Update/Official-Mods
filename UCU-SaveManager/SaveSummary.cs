using System;
using BattleTech;
using BattleTech.Data;
using BattleTech.Save;
using BattleTech.Save.SaveGameStructure;
using HarmonyLib;
using Newtonsoft.Json;

namespace UCUSaveManager;

/// <summary>
/// What the load screen shows that the game leaves out of a save's header, the only part of a save it reads for the list. It travels in the header's copy
/// of the commander, after the biography: that copy is made for the header alone, the game reads only the callsign from it, and a career loads its
/// commander from elsewhere in the save. So the save moves between PCs with its summary, and loads without this mod.
/// </summary>
internal sealed class SaveSummary
{
    private const string Marker = "\n[UCU-SaveManager]";

    private static readonly AccessTools.FieldRef<SlotModel, GameInstanceSave> SaveOf = AccessTools.FieldRefAccess<SlotModel, GameInstanceSave>("gameInstanceSave");

    public long NetWorth { get; set; }

    public string Ship { get; set; }

    /// <summary>Null outside a battle.</summary>
    public string Map { get; set; }

    /// <summary>The mod pack the save was made with, "" for none.</summary>
    public string Pack { get; set; }

    /// <summary>Null for a save made without this mod.</summary>
    public static SaveSummary Of(SlotModel slot)
    {
        string details = slot.Commander?.Description?.Details;
        int start = details == null ? -1 : details.LastIndexOf(Marker, StringComparison.Ordinal);
        if (start < 0) return null;
        try
        {
            return JsonConvert.DeserializeObject<SaveSummary>(details.Substring(start + Marker.Length));
        }
        catch (JsonException e)
        {
            ModEntry.Log.LogWarning("The summary in " + slot.FileID + " can't be read: " + e.Message);
            return null;
        }
    }

    /// <summary>The map in a battle, or else the DropShip and the star system. A save made without this mod names its mission instead of the map.</summary>
    public static string Location(SlotModel slot, SaveSummary summary)
    {
        GameInstanceSave save = SaveOf(slot);
        if (slot.HasCombatData) return ModStrings.Get("row.battle", "map", summary?.Map ?? save.BattleName);
        SimGameSave career = save.SimGameSave;
        string ship = summary?.Ship ?? (career.CurDropship == DropshipType.INVALID_UNSET ? null : career.CurDropship.ToString());
        return ship == null ? career.CurrentSystemName : ModStrings.Get("row.ship", "ship", ship).Replace("{system}", career.CurrentSystemName);
    }

    /// <summary>Null while the company has no ship, early in the campaign.</summary>
    public static string ShipName(SimGameState sim) =>
        sim.CurDropship == DropshipType.INVALID_UNSET ? null : sim.CurDropshipDef?.Description?.Name ?? sim.CurDropship.ToString();

    public static string MapName(CombatGameState combat)
    {
        Map_MDD map = MetadataDatabase.Instance.GetMapByPath(combat.ActiveContract.mapPath);
        return SaveNames.Map(map?.FriendlyName, map?.MapID) ?? combat.GetMissionName();
    }

    [HarmonyPatch(typeof(SimGameSave), nameof(SimGameSave.Dehydrate))]
    private static class Write
    {
        private static readonly Action<BaseDescriptionDef, string> SetDetails =
            AccessTools.MethodDelegate<Action<BaseDescriptionDef, string>>(AccessTools.PropertySetter(typeof(BaseDescriptionDef), nameof(BaseDescriptionDef.Details)));

        private static void Prefix(SimGameState ___simGameState, out SimGameState __state) => __state = ___simGameState;

        private static void Postfix(SimGameSave __instance, SimGameState __state)
        {
            try
            {
                CombatGameState combat = UnityGameInstance.BattleTechGame.Combat;
                var summary = new SaveSummary
                {
                    NetWorth = UCUSaveManager.NetWorth.Of(__state),
                    Ship = ShipName(__state),
                    Pack = ModPack.Current,
                    Map = combat == null ? null : MapName(combat)
                };
                BaseDescriptionDef commander = __instance.MetaDataCommander.Description;
                SetDetails(commander, commander.Details + Marker + JsonConvert.SerializeObject(summary));
            }
            catch (Exception e)
            {
                // Whatever another mod left in the company, the player's save must go through.
                ModEntry.Log.LogError("This save gets no summary.", e);
            }
        }
    }
}
