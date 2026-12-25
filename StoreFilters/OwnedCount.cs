using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using UnityEngine;

namespace StoreFilters
{
    /// <summary>
    /// How many of the selected weapon or gear are in storage, in a copy of the box that shows how many parts of a 'Mech you have. The game doesn't fill the
    /// panel again after every purchase, so the box counts again when the funds change.
    /// </summary>
    public sealed class OwnedCount : MonoBehaviour
    {
        private const string BoxName = "StoreFilters-owned";
        private const float RightMargin = 16f;

        private LocalizableText number;
        private LocalizableText title;
        private SimGameState sim;
        private MechComponentDef item;
        private int countedAtFunds;

        /// <param name="panel">The part of the panel shown for this kind of item.</param>
        /// <param name="parts">The box with the count of 'Mech parts.</param>
        /// <param name="partsNumber">The number in that box.</param>
        internal static void Show(GameObject panel, GameObject parts, LocalizableText partsNumber, SimGameState sim, MechComponentDef item)
        {
            if (item == null) return;
            Transform box = panel.transform.Find(BoxName);
            OwnedCount count = box != null ? box.GetComponent<OwnedCount>() : Add(panel, parts, partsNumber);
            count.sim = sim;
            count.item = item;
            count.Refresh();
        }

        private static OwnedCount Add(GameObject panel, GameObject parts, LocalizableText partsNumber)
        {
            GameObject box = Instantiate(parts, panel.transform, false);
            box.name = BoxName;
            var rect = (RectTransform)box.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-RightMargin, 0f);
            Transform pattern = panel.transform.Find("deco"); // the dots that fill the empty corner
            if (pattern != null) pattern.gameObject.SetActive(false);

            var count = box.AddComponent<OwnedCount>();
            foreach (LocalizableText text in box.GetComponentsInChildren<LocalizableText>(true))
            {
                if (text.name == partsNumber.name) count.number = text;
                else
                {
                    count.title = text;
                    text.SetText(ModStrings.Catalog.Get("owned.label"));
                }
            }
            box.SetActive(true);
            return count;
        }

        private void Refresh()
        {
            countedAtFunds = sim.Funds;
            if (title != null) title.SetText(ModStrings.Catalog.Get("owned.label"));
            int owned = sim.GetItemCount(item.Description.Id, SimGameState.GetTypeFromComponent(item), SimGameState.ItemCountType.UNDAMAGED_ONLY);
            number.SetText("{0}", owned);
        }

        private void Update()
        {
            if (sim.Funds != countedAtFunds) Refresh();
        }
    }
}
