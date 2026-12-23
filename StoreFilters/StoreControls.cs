using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using BattleTech.UI.Tooltips;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Category = BattleTech.UI.MechLabInventoryWidget_ListView.InventoryCategoryDisplayed;
using ListWidget = BattleTech.UI.MechLabInventoryWidget_ListView;

namespace StoreFilters
{
    /// <summary>
    /// The controls added to the store's list: weight class and whole/parts buttons in the icon row, which the game leaves empty on the MECHS tab, and a row
    /// above the list with the name search and the sort order. They are copies of the list's own button and dropdown, so they look like the rest of it.
    /// </summary>
    public sealed class StoreControls : MonoBehaviour
    {
        /// <summary>The tab and icon that are picked. Icon is null for none.</summary>
        internal struct Pick
        {
            public Category Tab;
            public IconFilter Icon;
        }

        internal sealed class IconFilter
        {
            public readonly AccessTools.FieldRef<ListWidget, GameObject> Button;
            public readonly AccessTools.FieldRef<ListWidget, bool> Enabled;
            public readonly string Command;

            public IconFilter(string button, string enabled, string command)
            {
                Button = AccessTools.FieldRefAccess<ListWidget, GameObject>(button);
                Enabled = AccessTools.FieldRefAccess<ListWidget, bool>(enabled);
                Command = command;
            }
        }

        private sealed class MechButton
        {
            public HBSToggle Toggle;
            public Func<bool> Picked;
        }

        private const float ListRowHeight = 40f;
        private const float ButtonWidth = 60f;
        private const float ButtonHeight = 36f;
        private const float ButtonGap = 5f;
        private const float GroupGap = 10f;
        private const float RowMargin = 11f;
        private const float FieldHeight = 32f;
        private const float SearchWidth = 205f;
        private const float SortWidth = 268f;
        private const int LongestSearch = 40;
        private const int KeyFrames = 3; // the game acts on a key's release, which it can see a frame or two after Unity does

        private static readonly AccessTools.FieldRef<ListWidget, GameObject> AllButton = AccessTools.FieldRefAccess<ListWidget, GameObject>("filterBtnAll");
        private static readonly AccessTools.FieldRef<ListWidget, HBS_Dropdown> GameDropdown = AccessTools.FieldRefAccess<ListWidget, HBS_Dropdown>("filterDropdown");
        private static readonly AccessTools.FieldRef<ListWidget, Category> CurrentTab = AccessTools.FieldRefAccess<ListWidget, Category>("currentInventoryCategory");
        private static readonly AccessTools.FieldRef<SG_Shop_Screen, bool> IsBuying = AccessTools.FieldRefAccess<SG_Shop_Screen, bool>("isInBuyingState");

        private static readonly IconFilter[] Icons =
        {
            new IconFilter("filterBtnWeaponBallistic", "filterEnabledWeaponBallistic", "Ballistic"),
            new IconFilter("filterBtnWeaponEnergy", "filterEnabledWeaponEnergy", "Energy"),
            new IconFilter("filterBtnWeaponMissile", "filterEnabledWeaponMissile", "Missile"),
            new IconFilter("filterBtnWeaponSmall", "filterEnabledWeaponSmall", "Small"),
            new IconFilter("filterBtnEquipmentJumpjet", "filterEnabledJumpjet", "Jumpjets"),
            new IconFilter("filterBtnEquipmentHeatsink", "filterEnabledHeatsink", "Heatsinks"),
            new IconFilter("filterBtnEquipmentUpgrade", "filterEnabledUpgrade", "Upgrades")
        };

        private readonly StoreFilter filter = new StoreFilter();
        private readonly List<MechButton> mechButtons = new List<MechButton>();
        private SG_Shop_Screen screen;
        private ListWidget widget;
        private HBSInventoryLoopingListView list;
        private GameObject mechRow;
        private GameObject listRow;
        private HBS_InputField search;
        private HBS_Dropdown sort;
        private SortBy sortBy;
        private bool buttonsStale;
        private bool wasTyping;
        private bool wasOpen;
        private int lastKeyFrame = -KeyFrames;

        internal static void AddTo(SG_Shop_Screen screen, ListWidget widget)
        {
            var controls = widget.GetComponent<StoreControls>();
            if (controls == null)
            {
                controls = widget.gameObject.AddComponent<StoreControls>();
                controls.screen = screen;
                controls.widget = widget;
                try
                {
                    controls.Build();
                }
                catch
                {
                    if (controls.mechRow != null) DestroyImmediate(controls.mechRow);
                    if (controls.listRow != null) DestroyImmediate(controls.listRow);
                    DestroyImmediate(controls);
                    throw;
                }
            }
            controls.Clear();
        }

        private void Build()
        {
            list = widget.GetComponentInChildren<HBSInventoryLoopingListView>(true);
            var listRect = (RectTransform)list.transform;
            var frame = (RectTransform)listRect.parent.Find("bg_fill");
            AddMechRow();
            AddListRow(listRect, frame);

            // Last, so that a part that isn't there leaves the list where it was.
            listRect.offsetMax -= new Vector2(0f, ListRowHeight);
            frame.offsetMax -= new Vector2(0f, ListRowHeight);
        }

        private void AddMechRow()
        {
            HBSToggle source = AllButton(widget).GetComponentInChildren<HBSToggle>(true);
            var icons = (RectTransform)source.Parent.transform;
            mechRow = NewRow("StoreFilters-mechs", icons.parent);
            var row = (RectTransform)mechRow.transform;
            row.anchorMin = icons.anchorMin;
            row.anchorMax = icons.anchorMax;
            row.pivot = icons.pivot;
            row.anchoredPosition = icons.anchoredPosition;
            row.sizeDelta = icons.sizeDelta;

            float left = RowMargin;
            AddMechButton(source, ref left, "All", "Show every weight class, whole 'Mechs and parts",
                () => filter.Weight == null && filter.Kind == MechKind.Any,
                () =>
                {
                    filter.Weight = null;
                    filter.Kind = MechKind.Any;
                });
            AddWeightButton(source, ref left, "Light", WeightClass.LIGHT);
            AddWeightButton(source, ref left, "Medium", WeightClass.MEDIUM);
            AddWeightButton(source, ref left, "Heavy", WeightClass.HEAVY);
            AddWeightButton(source, ref left, "Assault", WeightClass.ASSAULT);
            left += GroupGap;
            AddKindButton(source, ref left, "Whole", "Show whole 'Mechs only", MechKind.Whole);
            AddKindButton(source, ref left, "Parts", "Show 'Mech parts only", MechKind.Parts);
        }

        private void AddWeightButton(HBSToggle source, ref float left, string label, WeightClass weight)
        {
            AddMechButton(source, ref left, label, $"Show {label.ToLowerInvariant()} 'Mechs only",
                () => filter.Weight == weight,
                () => filter.Weight = filter.Weight == weight ? (WeightClass?)null : weight);
        }

        private void AddKindButton(HBSToggle source, ref float left, string label, string tooltip, MechKind kind)
        {
            AddMechButton(source, ref left, label, tooltip,
                () => filter.Kind == kind,
                () => filter.Kind = filter.Kind == kind ? MechKind.Any : kind);
        }

        private void AddMechButton(HBSToggle source, ref float left, string label, string tooltip, Func<bool> picked, Action pick)
        {
            HBSToggle toggle = Instantiate(source, mechRow.transform, false);
            toggle.name = label;
            toggle.SetParent(null); // out of the icons' radio set: Refresh marks the picked buttons
            var rect = (RectTransform)toggle.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(ButtonWidth, ButtonHeight);
            rect.anchoredPosition = new Vector2(left, 0f);
            left += ButtonWidth + ButtonGap;

            var text = toggle.transform.Find("bg_fill/bttn_text").GetComponent<LocalizableText>();
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.SetText(label);
            var hint = toggle.GetComponent<HBSTooltip>();
            if (hint != null) hint.SetDefaultStateData(TooltipUtilities.GetStateDataFromObject(tooltip));

            // New events: the copy still has the "All" icon's.
            toggle.OnDoubleClicked = new UnityEvent();
            toggle.OnClicked = new UnityEvent();
            toggle.OnClicked.AddListener(() =>
            {
                pick();
                Refresh();
            });
            toggle.gameObject.SetActive(true); // the icon it was copied from is off on the ALL tab
            mechButtons.Add(new MechButton { Toggle = toggle, Picked = picked });
        }

        private void AddListRow(RectTransform listRect, RectTransform frame)
        {
            listRow = NewRow("StoreFilters-list", listRect.parent);
            listRow.SetActive(false); // until the parts are ready to wake up
            var row = (RectTransform)listRow.transform;
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = Vector2.one;
            row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(0f, ListRowHeight);
            row.anchoredPosition = new Vector2(0f, frame.offsetMax.y + ListRowHeight / 2f - 4f);

            GameObject source = GameDropdown(widget).gameObject;
            sort = NewField(source, "sort", new Vector2(1f, 0.5f), -RowMargin / 2f, SortWidth).GetComponent<HBS_Dropdown>();
            sort.onValueChanged = new HBS_Dropdown.DropdownEvent(); // the copy still has the list's
            Toggle entry = sort.GetComponentInChildren<Toggle>(true);
            entry.graphic = entry.transform.Find("Item Checkmark").GetComponent<Graphic>(); // the game's dropdown ticks every entry
            search = AddSearch(source);
            listRow.SetActive(true);

            sort.ClearOptions();
            sort.AddOptions(StoreSort.Titles);
            sort.value = 0;
            sort.RefreshShownValue();
            sort.onValueChanged.AddListener(OnSortPicked);
        }

        // The dropdown's frame and text, with an input field in place of the dropdown.
        private HBS_InputField AddSearch(GameObject source)
        {
            GameObject box = NewField(source, "search", new Vector2(0f, 0.5f), RowMargin / 2f, SearchWidth);
            DestroyImmediate(box.GetComponent<HBS_Dropdown>());
            DestroyImmediate(box.transform.Find("Template").gameObject);
            DestroyImmediate(box.transform.Find("icon_arrow").gameObject);
            var hint = box.GetComponent<HBSTooltip>();
            if (hint != null) hint.SetDefaultStateData(TooltipUtilities.GetStateDataFromObject("Show only items with these words in their name"));

            var view = new GameObject("view", typeof(RectTransform), typeof(RectMask2D));
            var viewRect = (RectTransform)view.transform;
            viewRect.SetParent(box.transform, false);
            Stretch(viewRect, 8f);
            var text = box.transform.Find("txt_content").GetComponent<LocalizableText>();
            text.transform.SetParent(viewRect, false);
            Stretch((RectTransform)text.transform, 0f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = TextAlignmentOptions.MidlineLeft;

            LocalizableText prompt = Instantiate(text, viewRect, false);
            prompt.name = "prompt";
            var tracker = prompt.GetComponent<UIColorRefTracker>();
            if (tracker != null) DestroyImmediate(tracker);
            Color faint = text.color;
            faint.a *= 0.5f;
            prompt.color = faint;

            var field = box.AddComponent<HBS_InputField>();
            field.transition = Selectable.Transition.None;
            field.textViewport = viewRect;
            field.textComponent = text;
            field.placeholder = prompt;
            field.characterLimit = LongestSearch;
            field.caretWidth = 2;
            field.onValueChanged.AddListener(words =>
            {
                filter.Search(words);
                Refresh();
            });
            prompt.SetText("Search by name");
            return field;
        }

        private GameObject NewField(GameObject source, string fieldName, Vector2 side, float inset, float width)
        {
            GameObject field = Instantiate(source, listRow.transform, false);
            field.name = fieldName;
            field.SetActive(true);
            var rect = (RectTransform)field.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = side;
            rect.sizeDelta = new Vector2(width, FieldHeight);
            rect.anchoredPosition = new Vector2(inset, 0f);
            return field;
        }

        private static GameObject NewRow(string rowName, Transform parent)
        {
            var row = new GameObject(rowName, typeof(RectTransform), typeof(LayoutElement));
            row.GetComponent<LayoutElement>().ignoreLayout = true;
            row.transform.SetParent(parent, false);
            return row;
        }

        private static void Stretch(RectTransform rect, float margin)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(margin, 0f);
            rect.offsetMax = new Vector2(-margin, 0f);
        }

        /// <summary>Back to how the store opens: every item, in the game's order.</summary>
        internal void Clear()
        {
            sortBy = SortBy.Type;
            sort.value = 0;
            search.SetText("");
            filter.Clear();
            widget.SetFiltersAll();
        }

        private void OnSortPicked(int picked)
        {
            if (sortBy == (SortBy)picked) return;
            sortBy = (SortBy)picked;
            Refresh();
        }

        // As the game's own tabs do: sort, filter, then select the first item.
        private void Refresh()
        {
            widget.ApplySorting();
            widget.ApplyFiltering();
            screen.RefreshSelection();
        }

        internal StoreFilter Filter(Category tab)
        {
            filter.OnMechsTab = tab == Category.MECHS;
            mechRow.SetActive(filter.OnMechsTab);
            buttonsStale = true;
            return filter;
        }

        internal void Sort()
        {
            if (sortBy != SortBy.Type) list.ListViewItemSorter = new StoreSort(sortBy, IsBuying(screen));
        }

        /// <summary>The tab and icon picked now. The game picks ALL again when it fills the list for another shop or for selling.</summary>
        internal Pick Picked()
        {
            IconFilter[] enabled = Array.FindAll(Icons, icon => icon.Enabled(widget));
            return new Pick { Tab = CurrentTab(widget), Icon = enabled.Length == 1 ? enabled[0] : null };
        }

        internal void Restore(Pick pick)
        {
            // The highlight clicks the tab, but UIModule drops a second button within a third of a second, and the game has just clicked ALL. So the tab is set too.
            switch (pick.Tab)
            {
                case Category.WEAPONS:
                    widget.ForceWeaponFilterButtonHighlight();
                    screen.FilterSetToWeapons();
                    break;
                case Category.AMMO:
                    widget.ForceAmmoFilterButtonHighlight();
                    screen.FilterSetToAmmo();
                    break;
                case Category.EQUIPMENT:
                    widget.ForceEquipmentFilterButtonHighlight();
                    screen.FilterSetToEquipment();
                    break;
                case Category.MECHS:
                    widget.ForceMechPartFilterButtonHighlight();
                    screen.FilterSetToMechs();
                    break;
            }
            if (pick.Icon == null) return;
            pick.Icon.Button(widget).GetComponentInChildren<HBSToggle>(true).ForceRadioSetSelection();
            widget.OnFilterButtonClicked(pick.Icon.Command);
        }

        private void Update()
        {
            bool typing = search.isFocused, open = sort.DropdownVisible;
            // A field or dropdown that is done with stays selected, and Enter would open it again instead of buying.
            if (wasTyping && !typing) Deselect(search);
            if (!open) Deselect(sort);
            // Only a key that went down in them: on a slow screen a few frames are long enough for the next Enter, and that one buys.
            if ((wasTyping || wasOpen || OwnsKeys) && KeyDown()) lastKeyFrame = Time.frameCount;
            wasTyping = typing;
            wasOpen = open;
        }

        private static void Deselect(Selectable selectable)
        {
            EventSystem events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject == selectable.gameObject) events.SetSelectedGameObject(null);
        }

        private static bool KeyDown()
        {
            return Held(KeyCode.Return) || Held(KeyCode.KeypadEnter) || Held(KeyCode.Escape);
        }

        private static bool Held(KeyCode key)
        {
            return Input.GetKey(key) || Input.GetKeyUp(key);
        }

        /// <summary>
        /// Enter and Escape belong to the search field or the open dropdown. They end there when the key goes down, and the store would buy or close when it
        /// comes up.
        /// </summary>
        internal bool OwnsKeys => search.isFocused || sort.DropdownVisible || Time.frameCount - lastKeyFrame <= KeyFrames;

        internal void CloseDropdown()
        {
            if (sort.DropdownVisible) sort.HideNow();
        }

        // Here and not on the click: a new or hidden button has no states to set yet.
        private void LateUpdate()
        {
            if (!buttonsStale || !mechRow.activeInHierarchy) return;
            buttonsStale = false;
            foreach (MechButton button in mechButtons)
                button.Toggle.SetState(button.Picked() ? ButtonState.Selected : ButtonState.Enabled, forced: true);
        }
    }
}
