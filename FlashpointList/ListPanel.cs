using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HBS.Nav;
using SVGImporter;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FlashpointList
{
    /// <summary>
    /// The header beside the starmap's back button, shown while the map marks a flashpoint, and the list it opens. It is a copy of the starmap's
    /// store filter, so it looks like the rest of the screen.
    /// </summary>
    public sealed class ListPanel : MonoBehaviour, IPointerClickHandler, IPointerDownHandler
    {
        private sealed class Row
        {
            public Toggle Toggle;
            public SGDifficultyIndicatorWidget Skulls;
            public LocalizableText Name;
            public LocalizableText Employer;
            public LocalizableText Expires;
            public LocalizableText Travel;
            public Flashpoint Flashpoint;
        }

        private const string Unknown = "???";
        private const string None = "--";
        private const string Searching = "...";

        private const float SkullsWidth = 110f;
        private const float NameWidth = 210f;
        private const float EmployerWidth = 190f;
        private const float DaysWidth = 84f;
        private const float RowWidth = 759f;
        private const float MaxListHeight = 420f;
        private const int MostSkulls = 10; // five skulls, two steps each

        private static readonly Vector2 HeaderPosition = new Vector2(96f, -43f);

        private readonly List<Row> rows = new List<Row>();
        private readonly Queue<Row> searches = new Queue<Row>(); // rows whose travel days are still to come
        private SimGameState sim;
        private Action<Flashpoint> onSelected;
        private LocalizableText headerTitle;
        private LocalizableText difficultyHeader;
        private LocalizableText nameHeader;
        private LocalizableText employerHeader;
        private LocalizableText expiresHeader;
        private LocalizableText travelHeader;
        private LocalizableText caption;
        private Transform arrow;
        private RectTransform list;
        private RectTransform content;
        private GameObject rowTemplate;
        private LocalizableText cellTemplate;
        private SGDifficultyIndicatorWidget skullsTemplate;

        internal static ListPanel Create(SGNavigationStoreDropdown source, SGDifficultyIndicatorWidget skulls, Action<Flashpoint> onSelected)
        {
            GameObject copy = Instantiate(source.gameObject, source.transform.parent.parent, false);
            copy.name = "FlashpointList";
            var panel = copy.AddComponent<ListPanel>();
            panel.onSelected = onSelected;
            panel.skullsTemplate = skulls;
            try
            {
                panel.Build();
            }
            catch
            {
                Destroy(copy);
                throw;
            }
            return panel;
        }

        internal void Init(SimGameState simGame)
        {
            sim = simGame;
            sim.RequestItem("uixSvgIcon_contract_Flashpoint", (SVGAsset icon) =>
            {
                transform.Find("selectedItemImage").GetComponent<SVGImage>().vectorGraphics = icon;
            }, BattleTechResourceType.SVGAsset);
            Collapse();
        }

        private void Build()
        {
            DestroyImmediate(GetComponent<SGNavigationStoreDropdown>());
            DestroyImmediate(transform.Find("uixPrfIcon_BASE_infoIcon-MANAGED").gameObject);

            var header = (RectTransform)transform;
            header.anchorMin = header.anchorMax = new Vector2(0f, 1f);
            header.pivot = new Vector2(0f, 0.5f);
            header.anchoredPosition = HeaderPosition;
            headerTitle = transform.Find("FilterStoreName").GetComponent<LocalizableText>();
            caption = transform.Find("selectedItemLabel").GetComponent<LocalizableText>();
            arrow = transform.Find("Arrow");

            list = (RectTransform)transform.Find("Template");
            list.pivot = new Vector2(0f, 1f);
            list.anchoredPosition = new Vector2(0f, list.anchoredPosition.y);
            list.sizeDelta = new Vector2(RowWidth - header.sizeDelta.x, list.sizeDelta.y);
            content = (RectTransform)list.Find("Viewport/Content");

            var item = (RectTransform)content.Find("Item");
            item.sizeDelta = new Vector2(RowWidth, item.sizeDelta.y);
            Transform entry = item.Find("uixPrfElem_StoreDropdown_Entry");
            cellTemplate = entry.Find("Item Label").GetComponent<LocalizableText>();
            cellTemplate.transform.SetParent(transform, false);
            cellTemplate.gameObject.SetActive(false);
            DestroyImmediate(entry.gameObject);
            rowTemplate = item.gameObject;
            rowTemplate.SetActive(false);

            Transform titles = AddRow("titles");
            var unused = titles.GetComponent<Toggle>();
            unused.SetIsOnWithoutNotify(false);
            unused.interactable = false;
            difficultyHeader = AddCell(titles, SkullsWidth);
            nameHeader = AddCell(titles, NameWidth);
            employerHeader = AddCell(titles, EmployerWidth);
            expiresHeader = AddCell(titles, DaysWidth);
            travelHeader = AddCell(titles, DaysWidth);
            ApplyStaticText();
            UcuModStrings.CultureChanged += OnCultureChanged;
        }

        private void OnDestroy()
        {
            UcuModStrings.CultureChanged -= OnCultureChanged;
        }

        private void OnCultureChanged(Localize.Strings.Culture _)
        {
            ApplyStaticText();
            if (sim != null && sim.Starmap != null) Refresh();
        }

        private void ApplyStaticText()
        {
            headerTitle.SetText(ModStrings.Catalog.Get("header.title"));
            difficultyHeader.SetText(ModStrings.Catalog.Get("column.difficulty"));
            nameHeader.SetText(ModStrings.Catalog.Get("column.flashpoint"));
            employerHeader.SetText(ModStrings.Catalog.Get("column.employer"));
            expiresHeader.SetText(ModStrings.Catalog.Get("column.expires"));
            travelHeader.SetText(ModStrings.Catalog.Get("column.travel"));
        }

        private Transform AddRow(string rowName)
        {
            GameObject row = Instantiate(rowTemplate, content, false);
            row.name = rowName;
            row.SetActive(true);
            return row.transform;
        }

        private LocalizableText AddCell(Transform row, float width)
        {
            LocalizableText cell = Instantiate(cellTemplate, row, false);
            var rect = (RectTransform)cell.transform;
            rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            cell.gameObject.SetActive(true);
            return cell;
        }

        private Row AddFlashpointRow()
        {
            Transform line = AddRow("flashpoint");
            var row = new Row
            {
                Toggle = line.GetComponent<Toggle>(),
                Skulls = Instantiate(skullsTemplate, line, false),
                Name = AddCell(line, NameWidth),
                Employer = AddCell(line, EmployerWidth),
                Expires = AddCell(line, DaysWidth),
                Travel = AddCell(line, DaysWidth)
            };
            row.Toggle.onValueChanged.AddListener(_ =>
            {
                MarkSelected(row.Flashpoint.CurSystem);
                onSelected(row.Flashpoint);
            });
            return row;
        }

        /// <summary>Lists the flashpoints the starmap marks, in the game's order.</summary>
        internal void Refresh()
        {
            List<Flashpoint> flashpoints = sim.AvailableFlashpoints.FindAll(f => f.CurStatus != Flashpoint.Status.WAITING_FOR_DATA);
            gameObject.SetActive(flashpoints.Count > 0);
            // Uses Catalog.Get instead of Catalog.Format so net472 builds avoid CS1705 against net10 Assembly-CSharp's System.Runtime types.
            caption.SetText(ModStrings.Catalog.Get("header.available").Replace("{count}", flashpoints.Count.ToString()));
            while (rows.Count < flashpoints.Count) rows.Add(AddFlashpointRow());
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                row.Flashpoint = i < flashpoints.Count ? flashpoints[i] : null;
                row.Toggle.gameObject.SetActive(row.Flashpoint != null);
                if (row.Flashpoint == null) continue;
                ShowDifficulty(row);
                row.Name.SetText(row.Flashpoint.Def.Description.Name);
                row.Employer.SetText(EmployerName(row.Flashpoint));
                ShowExpiration(row);
            }
            MarkSelected(sim.Starmap.CurSelected?.System);
            if (list.gameObject.activeSelf) Expand();
        }

        internal void Collapse()
        {
            searches.Clear();
            list.gameObject.SetActive(false);
            arrow.localScale = Vector3.one;
        }

        private void Expand()
        {
            list.gameObject.SetActive(true);
            arrow.localScale = new Vector3(1f, -1f, 1f); // points up while a click closes the list
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            list.sizeDelta = new Vector2(list.sizeDelta.x, Mathf.Min(content.rect.height, MaxListHeight));
            ShowTravelDays();
        }

        internal void MarkSelected(StarSystem system)
        {
            foreach (Row row in rows)
                row.Toggle.SetIsOnWithoutNotify(system != null && row.Flashpoint != null && row.Flashpoint.CurSystem.ID == system.ID);
        }

        private static void ShowDifficulty(Row row)
        {
            int difficulty = row.Flashpoint.Def.Difficulty;
            try
            {
                row.Skulls.SetDifficulty(difficulty);
            }
            catch (ArgumentOutOfRangeException)
            {
                // The game's widget has no sixth skull. DropCostsEnhanced replaces it with one that takes any difficulty.
                row.Skulls.SetDifficulty(MostSkulls);
            }
        }

        private string EmployerName(Flashpoint flashpoint)
        {
            FactionValue employer = flashpoint.EmployerValue;
            if (employer.IsInvalidUnset || employer.Equals(FactionEnumeration.GetNoFactionValue())) return Unknown;
            return sim.GetFactionDef(employer.Name)?.Name ?? Unknown;
        }

        // The game's flashpoint popup gives no expiration for the active flashpoint or the Heavy Metal campaign either.
        private void ShowExpiration(Row row)
        {
            if (row.Flashpoint == sim.ActiveFlashpoint) row.Expires.SetText(ModStrings.Catalog.Get("status.active"));
            else if (row.Flashpoint.Def.isHeavyMetalCampaign) row.Expires.SetText(None);
            else row.Expires.SetText(ModStrings.Catalog.Get("value.days").Replace("{days}", row.Flashpoint.GetRemainingTime().ToString()));
        }

        private void ShowTravelDays()
        {
            searches.Clear();
            foreach (Row row in rows)
            {
                if (row.Flashpoint == null) continue;
                StarSystem target = row.Flashpoint.CurSystem;
                if (target.ID == sim.CurSystem.ID)
                {
                    row.Travel.SetText(ModStrings.Catalog.Get("value.days").Replace("{days}", (target.JumpDistance - sim.Starmap.DistanceToJumpship()).ToString())); // what is left of the way in to the planet
                }
                else if (sim.Starmap.CanTravelToNode(target.ID))
                {
                    row.Travel.SetText(Searching);
                    searches.Enqueue(row);
                }
                else row.Travel.SetText(None);
            }
        }

        private void Update()
        {
            if (searches.Count > 0) ShowRoute(searches.Dequeue());
        }

        // One whole search a frame, a few milliseconds even on a map of the Inner Sphere. Starmap.FindRouteTo would spread it over frames, but it gives up
        // after five seconds, which loses long routes at a low frame rate, and it shares its work per frame with the route to a star the player clicks.
        private void ShowRoute(Row row)
        {
            Starmap starmap = sim.Starmap;
            StarSystem target = row.Flashpoint.CurSystem;
            AStar.AStarResult route = null;
            var finder = new AStar.PathFinder();
            finder.InitFindPath(starmap.GetSystemByID(sim.CurSystem.ID), starmap.GetSystemByID(target.ID), 1, Starmap.DISTANCE_SCALER, found => route = found);
            while (!finder.IsDone) finder.Step();
            if (route.status != PathStatus.Complete)
            {
                row.Travel.SetText(None);
                return;
            }
            // Out to the JumpShip, a recharge at every system but the last, and in to the planet: the days the starmap shows for a selected system.
            int days = starmap.DistanceToJumpship() + target.JumpDistance;
            for (int i = 0; i < route.path.Count - 1; i++) days += ((StarSystemNode)route.path[i]).Cost;
            row.Travel.SetText(ModStrings.Catalog.Get("value.days").Replace("{days}", days.ToString()));
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.pointerPressRaycast.gameObject.transform.IsChildOf(list)) return;
            if (list.gameObject.activeSelf) Collapse();
            else Expand();
        }

        // Taken here so that it doesn't reach the starmap screen, which would give the map its input back on release, with the pointer still on the list.
        public void OnPointerDown(PointerEventData eventData)
        {
        }
    }
}
