using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using SVGImporter;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RadialWheels
{
    internal enum WheelKind
    {
        Actions,
        Lance
    }

    /// <summary>
    /// The wheel on screen. Its items are copies of the battle screen's own action buttons, and letting go calls the click of the button or portrait
    /// an item stands for, so an order takes the same way as with the mouse, in co-op too.
    /// </summary>
    internal sealed class Wheel
    {
        private sealed class Item
        {
            public int Slot;
            public string Name;
            public Action Click;
            public Action<bool> Paint; // true while pointed at
            public Transform View;
        }

        private const int ActionSlots = 12;
        private const int FewestLanceSlots = 4;
        private const float ItemScale = 1.4f; // of a button in the tray
        private const float Spacing = 1.7f;
        private const float PointedScale = 1.3f;
        private const float DeadZone = 0.4f; // of the radius
        private const float MouseSlack = 12f; // pixels before the mouse counts as moved

        private readonly CombatHUD hud;
        private readonly List<Item> items = new List<Item>();
        private GameObject root;
        private RectTransform center;
        private LocalizableText label;
        private AbstractActor openedFor;
        private WheelKind kind;
        private Vector2 mouseAtOpen;
        private bool mouseMoved;
        private float radius;
        private int slots;
        private Item pointed;

        internal Wheel(CombatHUD hud)
        {
            this.hud = hud;
        }

        internal bool IsOpen => root != null;

        internal string Pointed => pointed?.Name;

        internal void Open(WheelKind wheelKind, Vector2 screenPoint)
        {
            Close();
            kind = wheelKind;
            openedFor = hud.SelectedActor;
            if (kind == WheelKind.Actions && openedFor == null) return;
            mouseAtOpen = screenPoint;
            mouseMoved = false;
            try
            {
                Build();
                if (items.Count == 0)
                {
                    Close();
                    return;
                }
                Place(screenPoint);
                root.SetActive(true);
                Refresh();
            }
            catch
            {
                Close();
                throw;
            }
        }

        internal void Close()
        {
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            root = null;
            pointed = null;
            openedFor = null;
            items.Clear();
        }

        /// <summary>Closes the wheel and clicks what it points at, unless another unit was selected meanwhile.</summary>
        internal void Release()
        {
            Action click = pointed?.Click;
            bool same = kind == WheelKind.Lance || hud.SelectedActor == openedFor;
            Close();
            if (same) click?.Invoke();
        }

        internal void PointAt(Vector2 screenPoint)
        {
            if (!mouseMoved && (screenPoint - mouseAtOpen).magnitude < MouseSlack) return;
            mouseMoved = true;
            Vector2 offset = ToLocal(screenPoint) - (Vector2)center.localPosition;
            if (offset.magnitude < radius * DeadZone) pointed = null;
            else PointTowards(offset);
        }

        internal void PointTowards(Vector2 direction)
        {
            float clockwise = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            int slot = (Mathf.RoundToInt(clockwise / (360f / slots)) + slots) % slots;
            pointed = items.Find(i => i.Slot == slot);
        }

        internal void Refresh()
        {
            foreach (Item item in items)
            {
                item.Paint(item == pointed);
                item.View.localScale = Vector3.one * (item == pointed ? ItemScale * PointedScale : ItemScale);
            }
            label.SetText(pointed?.Name ?? "");
        }

        private void Build()
        {
            CombatHUDMechwarriorTray tray = hud.MechWarriorTray;
            CombatHUDActionButton template = tray.FireButton;
            // Inactive until it is complete, so that no script on a copied button ever starts.
            root = new GameObject("RadialWheels", typeof(RectTransform)) { layer = hud.gameObject.layer };
            root.SetActive(false);
            root.transform.SetParent(hud.transform.parent, false);
            root.transform.SetAsLastSibling();
            AddBackdrop();
            center = (RectTransform)Child("wheel", root.transform).transform;

            if (kind == WheelKind.Actions) AddActions(tray);
            else AddLance(tray, template);

            Vector2 size = ((RectTransform)template.transform).rect.size;
            float side = Mathf.Max(size.x, size.y) * ItemScale;
            radius = Mathf.Max(side * 1.8f, slots * side * Spacing / (2f * Mathf.PI));
            foreach (Item item in items)
            {
                float angle = item.Slot * 2f * Mathf.PI / slots;
                item.View.localPosition = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            }
            AddLabel(template, new Vector2(2f * radius - side * PointedScale, side) / ItemScale);
        }

        // Dims the battle a little, and keeps a click meant for the wheel from reaching the ground behind it.
        private void AddBackdrop()
        {
            var backdrop = Child("backdrop", root.transform).AddComponent<Image>();
            backdrop.color = new Color(0f, 0f, 0f, 0.3f);
            backdrop.rectTransform.sizeDelta = new Vector2(10000f, 10000f);
        }

        // A button keeps its place on the wheel whatever the unit can do, so that the hand learns it: Fire at the top, then the tray's order clockwise.
        private void AddActions(CombatHUDMechwarriorTray tray)
        {
            slots = ActionSlots;
            for (int i = 0; i < tray.ActionButtons.Length && i < ActionSlots - 1; i++) AddAction(tray.ActionButtons[i], i);
            AddAction(tray.RestartButtonHolder.activeInHierarchy ? tray.RestartButton : tray.CommandButton, ActionSlots - 1);
        }

        private void AddAction(CombatHUDActionButton source, int slot)
        {
            if (source == null || !source.IsValidButton || !source.isClickable || source.Icon.vectorGraphics == null) return;
            CombatHUDActionButton copy = CopyOf(source, out SVGImage background, out SVGImage outline, out SVGImage icon);
            items.Add(new Item
            {
                Slot = slot,
                Name = source.Tooltip == null ? "" : source.Tooltip.text,
                Click = source.OnClick,
                View = copy.transform,
                Paint = isPointed =>
                {
                    bool lit = isPointed && source.IsAvailable;
                    ColorOverrides colors = CombatHUDButtonBase.defaultColors;
                    background.color = lit ? colors.bgHighlightedColor : source.Background.color;
                    outline.color = lit ? colors.outlineHighlightedColor : source.Outline.color;
                    icon.color = lit ? colors.iconHighlightedColor : source.Icon.color;
                }
            });
            Strip(copy.gameObject);
        }

        private void AddLance(CombatHUDMechwarriorTray tray, CombatHUDActionButton template)
        {
            var portraits = new List<CombatHUDPortrait>();
            foreach (GameObject holder in tray.PortraitHolders)
            {
                var portrait = holder.GetComponentInChildren<CombatHUDPortrait>(true);
                if (portrait != null && portrait.DisplayedActor != null) portraits.Add(portrait);
            }
            slots = Mathf.Max(FewestLanceSlots, portraits.Count);
            for (int i = 0; i < portraits.Count; i++) AddUnit(portraits[i], template, i);
        }

        private void AddUnit(CombatHUDPortrait source, CombatHUDActionButton template, int slot)
        {
            CombatHUDActionButton copy = CopyOf(template, out SVGImage background, out SVGImage outline, out SVGImage icon);
            icon.gameObject.SetActive(false);
            if (copy.Text != null) copy.Text.gameObject.SetActive(false);
            var face = Child("portrait", copy.transform).AddComponent<Image>();
            face.sprite = source.Portrait.sprite;
            face.preserveAspect = true;
            face.raycastTarget = false;
            face.rectTransform.sizeDelta = ((RectTransform)copy.transform).sizeDelta * 0.9f;
            items.Add(new Item
            {
                Slot = slot,
                Name = source.PilotName.text + "\n" + source.DisplayedActor.DisplayName,
                Click = source.OnClicked,
                View = copy.transform,
                Paint = isPointed =>
                {
                    bool lit = isPointed && !source.DisplayedActor.IsDead;
                    ColorOverrides colors = CombatHUDButtonBase.defaultColors;
                    background.color = lit ? colors.bgHighlightedColor : colors.bgEnabledColor;
                    outline.color = lit ? colors.outlineHighlightedColor : source.IsSelected ? colors.outlineSelectedColor : colors.outlineEnabledColor;
                    face.color = source.Portrait.color;
                }
            });
            Strip(copy.gameObject);
        }

        private void AddLabel(CombatHUDActionButton template, Vector2 size)
        {
            label = UnityEngine.Object.Instantiate(template.Tooltip, center, false);
            Strip(label.gameObject);
            Center((RectTransform)label.transform, size);
            label.transform.localScale = Vector3.one * ItemScale;
            label.SetAutoLocalize(false); // the buttons' names are localized already
            label.alignment = TextAlignmentOptions.Center;
            label.color = CombatHUDButtonBase.defaultColors.toolTipHighlightedColor;
            label.gameObject.SetActive(true);
        }

        private CombatHUDActionButton CopyOf(CombatHUDActionButton source, out SVGImage background, out SVGImage outline, out SVGImage icon)
        {
            CombatHUDActionButton copy = UnityEngine.Object.Instantiate(source, center, false);
            Center((RectTransform)copy.transform, ((RectTransform)source.transform).rect.size);
            background = copy.Background;
            outline = copy.Outline;
            icon = copy.Icon;
            if (copy.Tooltip != null) copy.Tooltip.gameObject.SetActive(false);
            copy.gameObject.SetActive(true);
            return copy;
        }

        // What is left of a copy is its pictures and texts: nothing that listens, animates or takes a click.
        private static void Strip(GameObject copy)
        {
            foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script is Graphic graphic) graphic.raycastTarget = false;
                else if (script != null) UnityEngine.Object.DestroyImmediate(script);
            }
        }

        private GameObject Child(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform)) { layer = root.layer };
            child.transform.SetParent(parent, false);
            return child;
        }

        private static void Center(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        // At the pointer, or as near to it as the whole wheel fits on the screen.
        private void Place(Vector2 screenPoint)
        {
            Vector2 low = ToLocal(Vector2.zero), high = ToLocal(new Vector2(Screen.width, Screen.height)), at = ToLocal(screenPoint);
            float margin = radius * 1.4f;
            center.localPosition = new Vector3(Fit(at.x, low.x, high.x, margin), Fit(at.y, low.y, high.y, margin));
        }

        private static float Fit(float value, float low, float high, float margin) =>
            high - low < 2f * margin ? (low + high) / 2f : Mathf.Clamp(value, low + margin, high - margin);

        private Vector2 ToLocal(Vector2 screenPoint)
        {
            Canvas canvas = root.GetComponentInParent<Canvas>(true).rootCanvas;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, screenPoint, canvas.worldCamera, out Vector2 local);
            return local;
        }
    }
}
