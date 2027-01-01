using System;
using System.Collections.Generic;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UCUSaveManager;

/// <summary>
/// The career and campaign load screens with a narrow list of careers, a wide list of saves, and two tabs over the saves: the player's own and the game's
/// autosaves. The skirmish screen, which has neither careers nor autosaves, is left alone.
/// </summary>
internal sealed class LoadScreen : MonoBehaviour
{
    private const string TabPrefab = "uimodules/global/buttons/uixPrfBttn_BASE_TabMedium";

    // How much narrower the careers get, how far they move out towards the edge of the screen, and how much wider that makes the saves.
    internal const float CareersNarrower = 282f;
    private const float CareersLeft = 60f;
    internal const float SavesWider = CareersNarrower + CareersLeft;

    internal const float NameWidth = 372f;
    internal const float LocationWidth = 250f;
    internal const float NetWorthWidth = 140f;

    private const float TabWidth = 190f;
    private const float TabHeight = 36f;
    private const float TabGap = 6f;

    private static readonly AccessTools.FieldRef<SGLoadSavedGameScreen, SGSaveGameInstancesPanel> CareersOf =
        AccessTools.FieldRefAccess<SGLoadSavedGameScreen, SGSaveGameInstancesPanel>("instancesPanel");
    private static readonly AccessTools.FieldRef<SGLoadSavedGameScreen, SGSaveGameSlotsPanel> SavesOf =
        AccessTools.FieldRefAccess<SGLoadSavedGameScreen, SGSaveGameSlotsPanel>("selectedInstanceSlotsPanel");
    private static readonly AccessTools.FieldRef<SGSaveGameSlotsPanel, SGSaveGameListView> ListOf =
        AccessTools.FieldRefAccess<SGSaveGameSlotsPanel, SGSaveGameListView>("slotsList");
    private static readonly AccessTools.FieldRef<SGSaveGameSlotsPanel, LocalizableText> MessageOf =
        AccessTools.FieldRefAccess<SGSaveGameSlotsPanel, LocalizableText>("slotMsgText");
    private static readonly AccessTools.FieldRef<SGSaveGameSlotsPanel, HBS_InputField> SearchOf =
        AccessTools.FieldRefAccess<SGSaveGameSlotsPanel, HBS_InputField>("searchFilter");
    private static readonly AccessTools.FieldRef<SGSaveGameSlotsPanel, List<SlotModel>> SlotsOf =
        AccessTools.FieldRefAccess<SGSaveGameSlotsPanel, List<SlotModel>>("_slots");

    private static readonly AccessTools.FieldRef<HBSListViewCustom<SGSaveGameCampaignListViewItem, InstanceModel>, SGSaveGameCampaignListViewItem> CareerTemplateOf =
        AccessTools.FieldRefAccess<HBSListViewCustom<SGSaveGameCampaignListViewItem, InstanceModel>, SGSaveGameCampaignListViewItem>("_defaultItem");

    private SGSaveGameSlotsPanel saves;
    private HBSToggle savesTab;
    private HBSToggle autosavesTab;
    private bool autosaves;
    private bool opening;

    private void Build(SGLoadSavedGameScreen screen)
    {
        saves = SavesOf(screen);
        var careerPanel = (RectTransform)CareersOf(screen).transform;
        var savePanel = (RectTransform)saves.transform;

        NarrowCareers(careerPanel);
        WidenSaves(savePanel);

        RectTransform search = SearchOf(saves).GetComponent<RectTransform>();
        float left = search.anchoredPosition.x + search.sizeDelta.x + 20f;
        savesTab = AddTab(search, "saves", left, false);
        autosavesTab = AddTab(search, "autosaves", left + TabWidth + TabGap, true);
    }

    private static void NarrowCareers(RectTransform panel)
    {
        Widen(panel, -CareersNarrower);
        Move(panel, -CareersLeft);

        Transform body = panel.Find("Representation");
        Widen(body, -CareersNarrower);
        Widen(body.Find("backfillNDeco"), -CareersNarrower);

        // These two hang from the middle of the panel by their left edge.
        Transform deco = body.Find("decoElementsBottom");
        Move(deco, CareersNarrower / 2f);
        Transform listing = body.Find("campaignListingPanel");
        Move(listing, CareersNarrower / 2f);

        // The line that runs from under this panel to the saves.
        Move(deco.Find("loadsave_angleLine"), -CareersNarrower);
        Widen(deco.Find("line"), -CareersNarrower);
        Move(deco.Find("line"), -CareersNarrower / 2f);

        Widen(listing, -CareersNarrower);
        Transform header = listing.Find("campaignHeader");
        Widen(header, -CareersNarrower);
        Transform title = header.Find("heading_text");
        Widen(title, -CareersNarrower);
        Move(title, -CareersNarrower / 2f);

        Transform layout = listing.Find("channelList-layout");
        Widen(layout, -CareersNarrower);
        Widen(layout.Find("channelList"), -CareersNarrower);
        Widen(layout.Find("channelList/Viewport/Content"), -CareersNarrower);
        SetHeight(CareerTemplateOf(layout.Find("channelList").GetComponent<SGSaveGameCampaignListView>()).transform, CareerRow.Height);

        // A career's last save and its days are on a line under its name.
        Transform columns = layout.Find("channelList-header");
        Widen(columns, -CareersNarrower);
        columns.Find("lastplayed_text").gameObject.SetActive(false);
        columns.Find("duration_text").gameObject.SetActive(false);
        Widen(columns.Find("channelName_text"), CareerRow.NameWider);
    }

    private static void WidenSaves(RectTransform panel)
    {
        Widen(panel, SavesWider);
        Transform listing = panel.Find("Representation/slotsListingPanel");
        Widen(listing, SavesWider);
        Transform list = listing.Find("lobbyListScroll");
        Widen(list, SavesWider);
        Move(list, SavesWider / 2f);
        Widen(list.Find("Viewport/Content"), SavesWider);

        Transform footer = listing.Find("lobbylStatsPanel");
        Widen(footer.Find("lobbyStats-layout/totalGames_text"), SavesWider);
        Widen(footer.Find("lobbyStatsDeco/lobbyStatsBG/topline"), SavesWider);
        Transform loadButton = panel.Find("Representation/loadGameButtonPanel");
        Move(loadButton.Find("greeblesL"), -SavesWider / 2f);
        Move(loadButton.Find("greeblesR"), SavesWider / 2f);

        Transform columns = listing.Find("lobbylListLabelHeader");
        Transform name = columns.Find("SaveName_text");
        SetWidth(name, NameWidth);
        AddColumn(name, 1, LocationWidth, "column.location");
        AddColumn(name, 2, NetWorthWidth, "column.netWorth");
    }

    private static void AddColumn(Transform source, int after, float width, string textKey)
    {
        Transform column = Instantiate(source, source.parent, false);
        column.name = textKey;
        column.SetSiblingIndex(source.GetSiblingIndex() + after);
        SetWidth(column, width);
        column.GetComponent<LocalizableText>().SetText(ModStrings.Get(textKey));
    }

    private HBSToggle AddTab(RectTransform search, string tabName, float left, bool forAutosaves)
    {
        GameObject tab = Instantiate(Resources.Load<GameObject>(TabPrefab), search.parent, false);
        tab.name = "UCU-SaveManager-" + tabName;
        var rect = (RectTransform)tab.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(TabWidth, TabHeight);
        rect.anchoredPosition = new Vector2(left, search.anchoredPosition.y);
        var toggle = tab.GetComponent<HBSToggle>();
        toggle.OnClicked = new UnityEvent();
        toggle.OnClicked.AddListener(() =>
        {
            autosaves = forAutosaves;
            ShowTab();
        });
        // The prefab shows both of its labels until it has been selected and let go once.
        toggle.SetState(ButtonState.Selected, true);
        toggle.SetState(ButtonState.Enabled, true);
        return toggle;
    }

    private static void Move(Transform part, float right) => ((RectTransform)part).anchoredPosition += new Vector2(right, 0f);

    internal static void Widen(Transform part, float by) => ((RectTransform)part).sizeDelta += new Vector2(by, 0f);

    internal static void SetWidth(Transform part, float width)
    {
        var rect = (RectTransform)part;
        rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
    }

    internal static void SetHeight(Transform part, float height)
    {
        var rect = (RectTransform)part;
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
    }

    /// <summary>A career was picked: an empty search, and the tab that holds its newest save.</summary>
    private void OpenCareer()
    {
        opening = true;
        SearchOf(saves).SetText("");
        opening = false;
        SlotModel newest = null;
        foreach (SlotModel slot in SlotsOf(saves))
            if (newest == null || slot.IsNewerThan(newest)) newest = slot;
        autosaves = newest != null && Saves.IsAutosave(newest);
        ShowTab();
    }

    private void ShowTab()
    {
        List<SlotModel> all = SlotsOf(saves);
        if (opening || all == null) return;
        string search = SearchOf(saves).text;
        ClearHighlight();
        SGSaveGameListView list = ListOf(saves);
        list.Clear();
        list.AddRange(all.FindAll(slot => Saves.IsAutosave(slot) == autosaves && slot.GetDisplayText().IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0));
        saves.UpdateSortFromDropdown();
        saves.SelectMostRecentSlot();
        ShowCounts();
    }

    // The list hides the rows it has no save for, but not the highlight of one that the mouse is on. Called while the row still takes a change of state.
    private void ClearHighlight()
    {
        foreach (SGSaveGameListViewItem row in ListOf(saves).RenderedViews) row.SetState(ButtonState.Enabled, true);
    }

    private void ShowCounts()
    {
        List<SlotModel> all = SlotsOf(saves) ?? new List<SlotModel>();
        int ofTheGame = all.FindAll(Saves.IsAutosave).Count;
        ShowTabState(savesTab, "tab.saves", all.Count - ofTheGame, !autosaves);
        ShowTabState(autosavesTab, "tab.autosaves", ofTheGame, autosaves);
        if (all.Count == 0 || ListOf(saves).Count > 0) return;
        saves.OnSlotSelected(null);
        int onTab = autosaves ? ofTheGame : all.Count - ofTheGame;
        MessageOf(saves).SetText(ModStrings.Get(onTab > 0 ? "list.noMatch" : autosaves ? "list.noAutosaves" : "list.noSaves"));
    }

    private static void ShowTabState(HBSToggle tab, string textKey, int count, bool selected)
    {
        foreach (LocalizableText label in tab.GetComponentsInChildren<LocalizableText>(true)) label.SetText(ModStrings.Get(textKey, "count", count.ToString()));
        tab.SetState(selected ? ButtonState.Selected : ButtonState.Enabled, true);
    }

    private static LoadScreen Of(SGSaveGameSlotsPanel panel) => panel.GetComponentInParent<LoadScreen>();

    // Before the screen fills its lists: they measure themselves and make their rows after this.
    [HarmonyPatch(typeof(SGLoadSavedGameScreen), nameof(SGLoadSavedGameScreen.OnAddedToHierarchy))]
    private static class Shown
    {
        private static void Prefix(SGLoadSavedGameScreen __instance)
        {
            if (__instance.skirmish || __instance.GetComponent<LoadScreen>() != null) return;
            var screen = __instance.gameObject.AddComponent<LoadScreen>();
            try
            {
                screen.Build(__instance);
            }
            catch (Exception e)
            {
                // Another mod's load screen may lack a part that this one moves. Saves must still load.
                ModEntry.Log.LogError("The load screen stays as it was.", e);
                DestroyImmediate(screen);
            }
        }
    }

    [HarmonyPatch(typeof(SGSaveGameSlotsPanel), nameof(SGSaveGameSlotsPanel.LoadSlotsList))]
    private static class CareerPicked
    {
        private static void Postfix(SGSaveGameSlotsPanel __instance)
        {
            LoadScreen screen = Of(__instance);
            if (screen != null) screen.OpenCareer();
        }
    }

    [HarmonyPatch(typeof(SGSaveGameSlotsPanel), "FilterList")]
    private static class Searched
    {
        private static void Postfix(SGSaveGameSlotsPanel __instance)
        {
            LoadScreen screen = Of(__instance);
            if (screen != null) screen.ShowTab();
        }
    }

    [HarmonyPatch(typeof(SGSaveGameSlotsPanel), nameof(SGSaveGameSlotsPanel.RemoveSlot))]
    private static class Deleted
    {
        private static void Prefix(SGSaveGameSlotsPanel __instance)
        {
            LoadScreen screen = Of(__instance);
            if (screen != null) screen.ClearHighlight();
        }

        private static void Postfix(SGSaveGameSlotsPanel __instance)
        {
            LoadScreen screen = Of(__instance);
            if (screen != null) screen.ShowCounts();
        }
    }
}
