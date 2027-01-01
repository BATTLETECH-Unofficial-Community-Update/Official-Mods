using System.Linq;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HarmonyLib;
using Localize;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UCUSaveManager;

/// <summary>A row of the list of saves, with two more columns: where the save was made and the company's net worth.</summary>
internal sealed class SaveRow : MonoBehaviour
{
    private LocalizableText location;
    private LocalizableText netWorth;

    private void Build()
    {
        Transform name = transform.Find("saveNameBlock");
        Transform source = transform.Find("durationBlock");
        float nameNarrower = ((RectTransform)name).sizeDelta.x - LoadScreen.NameWidth;
        LoadScreen.Widen(transform, LoadScreen.SavesWider);
        LoadScreen.Widen(name, -nameNarrower);
        LoadScreen.Widen(name.Find("saveName_text"), -nameNarrower);
        location = AddColumn(source, name, 1, LoadScreen.LocationWidth);
        netWorth = AddColumn(source, name, 2, LoadScreen.NetWorthWidth);
    }

    private static LocalizableText AddColumn(Transform source, Transform name, int after, float width)
    {
        Transform column = Instantiate(source, source.parent, false);
        column.name = "UCU-SaveManager-column" + after;
        column.SetSiblingIndex(name.GetSiblingIndex() + after);
        LoadScreen.Widen(column, width - ((RectTransform)source).sizeDelta.x);
        var text = column.Find("duration_text").GetComponent<LocalizableText>();
        LoadScreen.SetWidth(text.transform, width - 16f);
        text.SetAutoLocalize(false);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.fontSizeMin = 14f;
        text.fontSizeMax = 18f;
        text.enableAutoSizing = true;
        return text;
    }

    [HarmonyPatch(typeof(SGSaveGameListViewItem), nameof(SGSaveGameListViewItem.SetData))]
    private static class Filled
    {
        private static void Postfix(SGSaveGameListViewItem __instance, SlotModel slot)
        {
            if (__instance.GetComponentInParent<LoadScreen>() == null) return;
            var row = __instance.GetComponent<SaveRow>();
            if (row == null)
            {
                row = __instance.gameObject.AddComponent<SaveRow>();
                row.Build();
            }
            SaveSummary summary = SaveSummary.Of(slot);
            row.location.SetText(SaveSummary.Location(slot, summary));
            row.netWorth.SetText(summary == null ? ModStrings.Get("row.noNetWorth") : "¢" + summary.NetWorth.ToString("n0"));
        }
    }
}

/// <summary>A row of the list of careers: the name, the date of the last save with the days played, and the mod pack.</summary>
internal sealed class CareerRow : MonoBehaviour
{
    private const float DateAndDays = 2f * (98f + 3f); // the two columns this does without, and the gaps between them
    internal const float NameWider = DateAndDays - LoadScreen.CareersNarrower;

    /// <summary>Room for three lines. The list measures its template, so the template has this height before the first row is made.</summary>
    internal const float Height = 62f;

    private LocalizableText pack;

    private static readonly AccessTools.FieldRef<SGSaveGameCampaignListViewItem, LocalizableText> NameOf =
        AccessTools.FieldRefAccess<SGSaveGameCampaignListViewItem, LocalizableText>("companyNameText");
    private static readonly AccessTools.FieldRef<SGSaveGameCampaignListViewItem, LocalizableText> LastPlayedOf =
        AccessTools.FieldRefAccess<SGSaveGameCampaignListViewItem, LocalizableText>("lastPlayedText");

    private void Build(LocalizableText companyName, LocalizableText lastPlayed)
    {
        Transform name = transform.Find("campaignNameBlock");
        transform.Find("lastPlayedNumBlock").gameObject.SetActive(false);
        transform.Find("durationNumBlock").gameObject.SetActive(false);
        LoadScreen.Widen(transform, -LoadScreen.CareersNarrower);
        LoadScreen.Widen(name, NameWider);
        LoadScreen.SetHeight(name, Height);
        LoadScreen.SetHeight(transform.Find("selection/SELECTED-brackets"), Height + 4f);

        float textWidth = ((RectTransform)companyName.transform).sizeDelta.x + NameWider;
        lastPlayed.transform.SetParent(name, false);
        PlaceLine(companyName, textWidth, -1f, 24f, 18f);
        PlaceLine(lastPlayed, textWidth, -24f, 18f, 14f);
        pack = Instantiate(lastPlayed, name, false);
        pack.SetAutoLocalize(false);
        ((RectTransform)pack.transform).anchoredPosition = new Vector2(-4f, -41f);
    }

    /// <summary>The pack of the newest save that names one. Empty for a career without such a save.</summary>
    private static string PackOf(InstanceModel career)
    {
        string name = career.GetAllSlots().OrderByDescending(slot => slot.SaveTime).Select(slot => SaveSummary.Of(slot)?.Pack).FirstOrDefault(p => p != null);
        return name == "" ? ModStrings.Get("row.noPack") : name ?? "";
    }

    private static void PlaceLine(LocalizableText line, float width, float top, float height, float size)
    {
        line.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var rect = (RectTransform)line.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(-4f, top);
        line.textWrappingMode = TextWrappingModes.NoWrap;
        line.overflowMode = TextOverflowModes.Ellipsis;
        line.fontSizeMin = 14f;
        line.fontSizeMax = size;
        line.enableAutoSizing = true;
        line.alignment = TextAlignmentOptions.Left;
    }

    [HarmonyPatch(typeof(SGSaveGameCampaignListViewItem), nameof(SGSaveGameCampaignListViewItem.SetData))]
    private static class Filled
    {
        private static void Postfix(SGSaveGameCampaignListViewItem __instance, InstanceModel saveGameInstance)
        {
            if (saveGameInstance == null || __instance.GetComponentInParent<LoadScreen>() == null) return;
            LocalizableText lastPlayed = LastPlayedOf(__instance);
            var row = __instance.GetComponent<CareerRow>();
            if (row == null)
            {
                row = __instance.gameObject.AddComponent<CareerRow>();
                row.Build(NameOf(__instance), lastPlayed);
            }
            row.pack.SetText(PackOf(saveGameInstance));
            lastPlayed.SetText(ModStrings.Get("row.lastPlayed", "date", saveGameInstance.LastSaveTime.ToLocalTime().ToString(Date.shortPattern))
                .Replace("{days}", saveGameInstance.Duration.ToString()));
        }
    }
}
