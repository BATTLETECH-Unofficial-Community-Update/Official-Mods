using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using BattleTech.UI.Tooltips;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UCUSaveManager;

/// <summary>
/// The game's own save window, opened with a name already in it and a checkbox that swaps that name for the last save's. A name the player has used before
/// is asked about, and its save replaced, unless the settings allow duplicates.
/// </summary>
internal static class SaveWindow
{
    private const string SettingsPrefab = "uimodules/settingsmenus/uixPrfPanl_STG_gameModule";

    private static readonly AccessTools.FieldRef<GenericPopup, HBS_InputField> InputOf = AccessTools.FieldRefAccess<GenericPopup, HBS_InputField>("_inputField");
    private static readonly AccessTools.FieldRef<GenericPopup, GameObject> InputRowOf = AccessTools.FieldRefAccess<GenericPopup, GameObject>("_contentInputContainer");

    // The name to go back to after CANCEL on the overwrite question.
    private static string typedName;

    private static string DefaultName(GameInstance game)
    {
        SimGameState sim = game.Simulation;
        string place = game.Combat != null ? SaveSummary.MapName(game.Combat) : SaveSummary.ShipName(sim) ?? sim.CurSystem.Name;
        return SaveNames.Default(sim?.CurrentDate, place);
    }

    private static void Build(GameInstance game, GenericPopup popup)
    {
        HBS_InputField input = InputOf(popup);
        // The window is pooled, and other questions use its text field after this one.
        int limit = input.characterLimit;
        input.contentType = HBS_InputField.ContentType.Standard;
        input.characterLimit = SaveNames.Longest;
        input.onValidateInput = (text, index, added) => SaveNames.Allowed(added) ? added : '\0';
        popup.AddOnPooledAction(() =>
        {
            input.onValidateInput = null;
            input.characterLimit = limit;
        });

        string newName = DefaultName(game);
        SlotModel last = Saves.Manual(game).FirstOrDefault();
        bool useLast = last != null && ModEntry.Settings.StartWithLastName;
        if (last != null) AddCheckbox(popup, last.GetDisplayText(), useLast, ticked => input.text = ticked ? last.GetDisplayText() : newName);
        input.text = typedName ?? (useLast ? last.GetDisplayText() : newName);
        input.MoveTextEnd(false);
        popup.ForceRefreshImmediate();
    }

    // A copy of the Color Blind Mode row of the game's settings, as UCU's own checkbox below it is.
    private static void AddCheckbox(GenericPopup popup, string lastName, bool ticked, Action<bool> onChanged)
    {
        Transform source = Resources.Load<GameObject>(SettingsPrefab).GetComponent<GameSettingsModule>().ColorBlindSettingsToggle.transform.parent;
        Transform inputRow = InputRowOf(popup).transform;
        GameObject row = UnityEngine.Object.Instantiate(source.gameObject, inputRow.parent);
        row.name = "useLastNameOption";
        row.transform.SetSiblingIndex(inputRow.GetSiblingIndex() + 1);
        popup.AddOnPooledAction(() => UnityEngine.Object.Destroy(row));

        var toggle = row.GetComponentInChildren<HBSToggle>();
        for (int i = 0; i < toggle.OnClicked.GetPersistentEventCount(); i++) toggle.OnClicked.SetPersistentListenerState(i, UnityEventCallState.Off);
        toggle.OnClicked.AddListener(() => onChanged(toggle.IsToggled()));
        toggle.SetToggled(ticked);

        string label = ModStrings.Get("window.useLast");
        row.GetComponentInChildren<LocalizableText>().SetText(label);
        row.AddComponent<Image>().color = Color.clear; // the tooltip's hit area
        row.AddComponent<HBSTooltip>().SetDefaultStateData(TooltipUtilities.GetStateDataFromObject(
            new BaseDescriptionDef("UCU_SaveManager_UseLast", label, ModStrings.Get("window.useLastTooltip", "name", lastName), null)));
    }

    private static bool IsIronman(GameInstance game) => game.Simulation != null && game.Simulation.IsIronmanCampaign; // one save, which the game itself overwrites

    [HarmonyPatch(typeof(SimGameOptionsMenu), "ManualSave")]
    private static class Open
    {
        internal static bool Opening;
        internal static GenericPopup Popup;

        private static void Prefix() => Opening = true;

        private static void Postfix()
        {
            GameInstance game = UnityGameInstance.BattleTechGame;
            if (Popup == null || IsIronman(game)) return;
            try
            {
                Build(game, Popup);
            }
            catch (Exception e)
            {
                // The player can still type a name and save.
                ModEntry.Log.LogError("The save window stays as the game made it.", e);
            }
        }

        private static void Finalizer()
        {
            Opening = false;
            Popup = null;
            typedName = null;
        }
    }

    [HarmonyPatch(typeof(GenericPopupBuilder), nameof(GenericPopupBuilder.Render))]
    private static class Rendered
    {
        private static void Postfix(GenericPopup __result)
        {
            if (Open.Opening) Open.Popup = __result;
        }
    }

    [HarmonyPatch(typeof(SimGameOptionsMenu), "ManualSavePopup_Confirm")]
    private static class Confirm
    {
        private delegate void SaveAs(SimGameOptionsMenu menu, GameInstance game, string name, Action saveComplete);

        private static readonly SaveAs Save = AccessTools.MethodDelegate<SaveAs>(AccessTools.Method(typeof(SimGameOptionsMenu), "ManualSavePopup_Confirm"));
        private static readonly Action<SimGameOptionsMenu, Action> OpenWindow =
            AccessTools.MethodDelegate<Action<SimGameOptionsMenu, Action>>(AccessTools.Method(typeof(SimGameOptionsMenu), "ManualSave"));

        // The window's RETAIL COMPATIBILITY checkbox, which the game puts back to false as soon as this method returns.
        private static readonly AccessTools.FieldRef<SaveGameStructure, bool> RetailFormat = AccessTools.FieldRefAccess<SaveGameStructure, bool>("UcuRetailFormat");

        private static bool answered;

        private static bool Prefix(SimGameOptionsMenu __instance, GameInstance gameInstance, ref string saveNameOverride, Action saveCompleteAction)
        {
            if (answered || IsIronman(gameInstance)) return true;
            if (string.IsNullOrWhiteSpace(saveNameOverride)) saveNameOverride = DefaultName(gameInstance);
            if (ModEntry.Settings.AllowDuplicateNames) return true;
            List<SlotModel> old = Saves.Named(gameInstance, saveNameOverride);
            if (old.Count == 0) return true;
            Ask(__instance, gameInstance, saveNameOverride, saveCompleteAction, old);
            return false;
        }

        private static void Postfix(GameInstance gameInstance)
        {
            if (!gameInstance.SaveManager.GameInstanceSaves.Saving) Saves.Forget();
        }

        private static void Ask(SimGameOptionsMenu menu, GameInstance game, string name, Action saveComplete, List<SlotModel> old)
        {
            SaveGameStructure saves = game.SaveManager.GameInstanceSaves;
            bool retailFormat = RetailFormat(saves);
            string question = ModStrings.Get(old.Count == 1 ? "overwrite.one" : "overwrite.many", "date", ModStrings.When(old[0].SaveTime))
                .Replace("{count}", old.Count.ToString()).Replace("{name}", name.Trim());
            GenericPopupBuilder.Create(ModStrings.Get("overwrite.title"), question).CancelOnEscape().AddFader(null)
                .AddButton(Localize.Strings.T("CANCEL"), () =>
                {
                    typedName = name;
                    OpenWindow(menu, saveComplete);
                })
                .AddButton(ModStrings.Get("overwrite.confirm"), () =>
                {
                    Saves.ReplaceWithNextSave(old);
                    RetailFormat(saves) = retailFormat;
                    answered = true;
                    try
                    {
                        Save(menu, game, name, saveComplete);
                    }
                    finally
                    {
                        answered = false;
                        RetailFormat(saves) = false;
                    }
                })
                .Render();
        }
    }
}
