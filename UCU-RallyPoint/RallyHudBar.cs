using System;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using BattleTech.UI.Tooltips;
using HBS;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Top-center pre-contact HUD bar. Clones the battle screen's own HBSDOTweenButton so the buttons inherit
    /// HBS typography, framing, and state animations, and caches rendered state so clicks and hover tweens
    /// are never disturbed by per-frame updates.
    /// </summary>
    internal sealed class RallyHudBar
    {
        private const float TopOffset = -68f;
        private const float BarHeight = 46f;
        private const float ButtonGap = 10f;
        private const float SetButtonWidth = 225f;
        private const float AdvanceButtonWidth = 315f;
        private const float ClearButtonWidth = 96f;
        private const float HintBannerWidth = 660f;
        private const float HintBannerHeight = 54f;
        private const float HintBannerGap = 8f;

        private readonly CombatHUD hud;
        private GameObject root;
        private HBSDOTweenButton setButton;
        private LocalizableText setLabel;
        private HBSTooltip setTooltip;

        private HBSDOTweenButton advanceButton;
        private LocalizableText advanceLabel;
        private HBSTooltip advanceTooltip;

        private HBSDOTweenButton clearButton;
        private LocalizableText clearLabel;
        private HBSTooltip clearTooltip;

        private GameObject hintBanner;
        private LocalizableText hintLabel;

        private bool hasState;
        private bool lastBarVisible;
        private bool lastPicking;
        private bool lastHasRallyPoint;
        private bool lastCanAdvance;
        private bool lastPreparing;
        private int lastCultureGeneration = -1;

        internal RallyHudBar(CombatHUD hud, Action onSetClicked, Action onAdvanceClicked, Action onClearClicked)
        {
            this.hud = hud;
            Build(onSetClicked, onAdvanceClicked, onClearClicked);
        }

        private void Build(Action onSetClicked, Action onAdvanceClicked, Action onClearClicked)
        {
            if (hud == null || hud.RetreatEscMenu == null || hud.RetreatEscMenu.RetreatButton == null)
            {
                Main.Log.LogWarning("UCU-RallyPoint: RetreatButton donor was not found on CombatHUD; top bar disabled.");
                return;
            }

            HBSDOTweenButton donor = hud.RetreatEscMenu.RetreatButton;
            Transform parent = hud.transform;

            root = new GameObject("UCU_RallyPoint_HudBar", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            root.transform.SetParent(parent, false);
            root.transform.SetAsLastSibling();

            var rect = (RectTransform)root.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, TopOffset);
            rect.sizeDelta = new Vector2(0f, BarHeight);

            var layout = root.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = ButtonGap;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = root.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            setButton = CloneButton(donor, "UCU_RallySetButton", SetButtonWidth, BarHeight, onSetClicked, out setLabel, out setTooltip);
            advanceButton = CloneButton(donor, "UCU_RallyAdvanceButton", AdvanceButtonWidth, BarHeight, onAdvanceClicked, out advanceLabel, out advanceTooltip);
            clearButton = CloneButton(donor, "UCU_RallyClearButton", ClearButtonWidth, BarHeight, onClearClicked, out clearLabel, out clearTooltip);

            TintPrimaryButton(advanceButton);
            BuildHintBanner();
            root.SetActive(false);
        }

        private void BuildHintBanner()
        {
            if (setLabel == null) return;

            Color gold = LazySingletonBehavior<UIManager>.HasInstance && LazySingletonBehavior<UIManager>.Instance.UIColorRefs != null
                ? LazySingletonBehavior<UIManager>.Instance.UIColorRefs.gold
                : new Color(0.95f, 0.72f, 0.22f, 1f);
            Color textColor = LazySingletonBehavior<UIManager>.HasInstance && LazySingletonBehavior<UIManager>.Instance.UIColorRefs != null
                ? LazySingletonBehavior<UIManager>.Instance.UIColorRefs.white
                : Color.white;

            hintBanner = new GameObject("UCU_RallyHintBanner", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(LayoutElement));
            hintBanner.transform.SetParent(root.transform, false);

            var le = hintBanner.GetComponent<LayoutElement>();
            le.ignoreLayout = true;

            var rect = (RectTransform)hintBanner.transform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -HintBannerGap);
            rect.sizeDelta = new Vector2(HintBannerWidth, HintBannerHeight);

            var bg = hintBanner.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.10f, 0.88f);
            bg.raycastTarget = false;

            var outline = hintBanner.GetComponent<Outline>();
            outline.effectColor = new Color(gold.r, gold.g, gold.b, 0.65f);
            outline.effectDistance = new Vector2(1f, 1f);

            GameObject textGo = UnityEngine.Object.Instantiate(setLabel.gameObject, hintBanner.transform, false);
            textGo.name = "UCU_RallyHintText";
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 6f);
            textRect.offsetMax = new Vector2(-16f, -6f);

            hintLabel = textGo.GetComponent<LocalizableText>();
            if (hintLabel != null)
            {
                hintLabel.raycastTarget = false;
                EnableWordWrapping(hintLabel);
                hintLabel.enableAutoSizing = true;
                hintLabel.fontSizeMin = 11f;
                hintLabel.fontSizeMax = 15f;
                hintLabel.alignment = TextAlignmentOptions.Center;
                hintLabel.color = textColor;
                hintLabel.overflowMode = TextOverflowModes.Ellipsis;
            }

            hintBanner.SetActive(false);
        }

        private static void EnableWordWrapping(TMP_Text text)
        {
            var modeProp = typeof(TMP_Text).GetProperty("textWrappingMode");
            if (modeProp != null && modeProp.PropertyType.IsEnum)
            {
                modeProp.SetValue(text, Enum.ToObject(modeProp.PropertyType, 1)); // TextWrappingModes.Normal
                return;
            }
            var legacyProp = typeof(TMP_Text).GetProperty("enableWordWrapping");
            if (legacyProp != null)
            {
                legacyProp.SetValue(text, true);
            }
        }

        private HBSDOTweenButton CloneButton(
            HBSDOTweenButton donor,
            string objectName,
            float width,
            float height,
            Action onClick,
            out LocalizableText label,
            out HBSTooltip tooltip)
        {
            GameObject copy = UnityEngine.Object.Instantiate(donor.gameObject, root.transform, false);
            copy.name = objectName;
            copy.SetActive(true);

            var copyRect = (RectTransform)copy.transform;
            copyRect.anchorMin = new Vector2(0.5f, 0.5f);
            copyRect.anchorMax = new Vector2(0.5f, 0.5f);
            copyRect.pivot = new Vector2(0.5f, 0.5f);
            copyRect.localScale = Vector3.one;
            copyRect.sizeDelta = new Vector2(width, height);

            var le = copy.GetComponent<LayoutElement>() ?? copy.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            le.preferredHeight = height;
            le.minHeight = height;

            var button = copy.GetComponent<HBSDOTweenButton>();
            // Replace UnityEvent instances so persistent listeners from the RetreatButton prefab are wiped completely.
            button.OnClicked = new UnityEvent();
            button.OnDoubleClicked = new UnityEvent();
            button.OnClicked.AddListener(() => onClick?.Invoke());

            label = copy.GetComponentInChildren<LocalizableText>(true);
            if (label != null)
            {
                label.raycastTarget = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 12f;
                label.fontSizeMax = Mathf.Max(16f, label.fontSize);
                label.overflowMode = TextOverflowModes.Ellipsis;
            }

            foreach (TMP_Text tmp in copy.GetComponentsInChildren<TMP_Text>(true))
            {
                tmp.raycastTarget = false;
            }

            tooltip = copy.GetComponentInChildren<HBSTooltip>(true) ?? copy.AddComponent<HBSTooltip>();
            tooltip.AllowRightClickExpansion = false;
            return button;
        }

        private static void TintPrimaryButton(HBSDOTweenButton button)
        {
            if (button == null) return;
            Color gold = LazySingletonBehavior<UIManager>.HasInstance && LazySingletonBehavior<UIManager>.Instance.UIColorRefs != null
                ? LazySingletonBehavior<UIManager>.Instance.UIColorRefs.gold
                : new Color(0.95f, 0.72f, 0.22f, 1f);

            var frameGo = new GameObject("UCU_RallyPrimaryBorder", typeof(RectTransform), typeof(Image), typeof(Outline));
            frameGo.transform.SetParent(button.transform, false);
            frameGo.transform.SetAsFirstSibling();

            var rect = (RectTransform)frameGo.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var bg = frameGo.GetComponent<Image>();
            bg.color = new Color(gold.r * 0.22f, gold.g * 0.18f, gold.b * 0.08f, 0.55f);
            bg.raycastTarget = false;

            var outline = frameGo.GetComponent<Outline>();
            outline.effectColor = new Color(gold.r, gold.g, gold.b, 0.9f);
            outline.effectDistance = new Vector2(1.5f, 1.5f);
        }

        internal void UpdateState(bool barVisible, bool isPicking, bool hasRallyPoint, bool canAdvance, bool isPreparing, int cultureGeneration)
        {
            if (root == null) return;

            if (hasState
                && lastBarVisible == barVisible
                && lastPicking == isPicking
                && lastHasRallyPoint == hasRallyPoint
                && lastCanAdvance == canAdvance
                && lastPreparing == isPreparing
                && lastCultureGeneration == cultureGeneration)
            {
                return;
            }

            hasState = true;
            lastBarVisible = barVisible;
            lastPicking = isPicking;
            lastHasRallyPoint = hasRallyPoint;
            lastCanAdvance = canAdvance;
            lastPreparing = isPreparing;
            lastCultureGeneration = cultureGeneration;

            if (root.activeSelf != barVisible)
            {
                root.SetActive(barVisible);
            }
            if (!barVisible) return;

            string shortcut = Main.Settings.FormatMoveShortcut();

            if (setLabel != null)
            {
                string text = isPicking
                    ? ModStrings.Get("button.picking", "CLICK MAP (ESC TO CANCEL)")
                    : hasRallyPoint
                        ? ModStrings.Get("button.movePoint", "CHANGE RALLY POINT")
                        : ModStrings.Get("button.set", "SET RALLY POINT");
                setLabel.SetText(text);
            }
            SetTooltip(setTooltip, isPicking
                ? ModStrings.Get("tooltip.picking", "Left-click the battlefield to place the rally point. Right-click or press Escape to cancel.")
                : hasRallyPoint
                    ? ModStrings.Get("tooltip.movePoint", "Click a new location on the battlefield to move the rally point.")
                    : ModStrings.Get("tooltip.set", "Click a location on the battlefield to set a pre-contact rally point for your lance."));
            SetButtonState(setButton, isPreparing ? ButtonState.Disabled : isPicking ? ButtonState.Selected : ButtonState.Enabled);

            bool showAdvance = hasRallyPoint && !isPicking;
            if (advanceButton.gameObject.activeSelf != showAdvance)
            {
                advanceButton.gameObject.SetActive(showAdvance);
            }
            if (showAdvance)
            {
                if (advanceLabel != null)
                {
                    string text;
                    if (isPreparing)
                    {
                        text = ModStrings.Get("button.preparing", "PLANNING ROUTE...");
                    }
                    else if (!string.IsNullOrEmpty(shortcut))
                    {
                        text = ModStrings.Get("button.advance", "MOVE TO RALLY POINT ({key})").Replace("{key}", shortcut);
                    }
                    else
                    {
                        text = ModStrings.Get("button.advanceNoKey", "MOVE TO RALLY POINT");
                    }
                    advanceLabel.SetText(text);
                }

                string tip = canAdvance
                    ? ModStrings.Get("tooltip.advance", "Advance all ready units toward the rally point in formation at the slowest unit's pace ({key}).")
                        .Replace("{key}", string.IsNullOrEmpty(shortcut) ? "click" : shortcut)
                    : ModStrings.Get("tooltip.advanceDisabled", "No ready units available to advance toward the rally point this round.");
                SetTooltip(advanceTooltip, tip);
                SetButtonState(advanceButton, canAdvance && !isPreparing ? ButtonState.Enabled : ButtonState.Disabled);
            }

            bool showClear = hasRallyPoint && !isPicking;
            if (clearButton.gameObject.activeSelf != showClear)
            {
                clearButton.gameObject.SetActive(showClear);
            }
            if (showClear)
            {
                if (clearLabel != null) clearLabel.SetText(ModStrings.Get("button.clear", "CLEAR"));
                SetTooltip(clearTooltip, ModStrings.Get("tooltip.clear", "Remove the current rally point."));
                SetButtonState(clearButton, isPreparing ? ButtonState.Disabled : ButtonState.Enabled);
            }

            if (hintBanner != null)
            {
                if (hintBanner.activeSelf != isPicking)
                {
                    hintBanner.SetActive(isPicking);
                }
                if (isPicking && hintLabel != null)
                {
                    hintLabel.SetText(ModStrings.Get(
                        "hint.picking",
                        "When activated each turn, all of your units will automatically move toward the rally point in roughly the formation they are currently in, at the speed of the slowest unit."));
                }
            }
        }

        private static void SetButtonState(HBSDOTweenButton button, ButtonState desired)
        {
            if (button != null && button.BaseState != desired)
            {
                button.SetState(desired);
            }
        }

        private static void SetTooltip(HBSTooltip tooltip, string text)
        {
            if (tooltip == null) return;
            tooltip.SetDefaultStateData(TooltipUtilities.GetStateDataFromObject(text));
        }

        internal void Destroy()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            hasState = false;
        }
    }
}
