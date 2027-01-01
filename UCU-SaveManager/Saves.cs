using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Save.SaveGameStructure;
using HarmonyLib;

namespace UCUSaveManager;

/// <summary>The saves the player made, and the overwriting of them.</summary>
internal static class Saves
{
    // The saves that the one now being written replaces, by file. They are deleted once it is on disk, never before.
    private static List<string> replaced;

    public static bool IsAutosave(SlotModel slot) => slot.SaveReason != SaveReason.MANUAL;

    /// <summary>The player's own saves of this career, or of skirmishes, newest first.</summary>
    public static List<SlotModel> Manual(GameInstance game)
    {
        SaveGameStructure saves = game.SaveManager.GameInstanceSaves;
        List<SlotModel> all = game.Simulation == null ? saves.GetAllSkirmishSlots() : saves.GetInstance(game.Simulation.InstanceGUID)?.GetAllSlots();
        return (all ?? new List<SlotModel>()).Where(slot => !IsAutosave(slot)).OrderByDescending(slot => slot.SaveTime).ToList();
    }

    public static List<SlotModel> Named(GameInstance game, string name) => Manual(game).FindAll(slot => SaveNames.Same(slot.GetDisplayText(), name));

    public static void ReplaceWithNextSave(List<SlotModel> slots) => replaced = slots.ConvertAll(slot => slot.FileID);

    /// <summary>For a save that the game refused to start.</summary>
    public static void Forget() => replaced = null;

    [HarmonyPatch(typeof(SaveGameStructure), "NotifySaved")]
    private static class Saved
    {
        private static void Postfix(SaveGameStructure __instance, bool success, Slot slot)
        {
            List<string> files = replaced;
            replaced = null;
            if (files == null || !success) return;
            foreach (SlotModel old in __instance.GetInstance(slot.InstanceGUID).GetAllSlots().Where(s => files.Contains(s.FileID)))
            {
                try
                {
                    __instance.Delete(old);
                }
                catch (Exception e)
                {
                    // The new save is safe. What's left is a second save with its name.
                    ModEntry.Log.LogError("Couldn't delete the overwritten save " + old.FileID, e);
                }
            }
        }
    }
}
