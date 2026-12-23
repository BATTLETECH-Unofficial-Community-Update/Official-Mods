using System.Collections.Generic;
using System.Linq;
using System.Text;
using BattleTech;
using BattleTech.UI;

namespace StoreFilters
{
    internal enum MechKind
    {
        Any,
        Whole,
        Parts
    }

    /// <summary>
    /// What the player picked, as a filter of its own beside the game's in the store list. The list shows an item only if every filter keeps it, and
    /// the game replaces only its own when a tab changes.
    /// </summary>
    internal sealed class StoreFilter : IFilter<InventoryDataObject_BASE>
    {
        private readonly Dictionary<string, string> namesById = new Dictionary<string, string>();
        private string[] words = new string[0];

        /// <summary>The MECHS tab is open. The weight class and whole/parts buttons are on that tab only, so they count there only.</summary>
        internal bool OnMechsTab;
        internal WeightClass? Weight;
        internal MechKind Kind;

        internal void Search(string text)
        {
            words = text.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries).Select(Plain).Where(word => word.Length > 0).ToArray();
        }

        internal void Clear()
        {
            Weight = null;
            Kind = MechKind.Any;
            words = new string[0];
            namesById.Clear();
        }

        public IEnumerable<InventoryDataObject_BASE> Execute(IEnumerable<InventoryDataObject_BASE> input)
        {
            return input.Where(Keeps);
        }

        private bool Keeps(InventoryDataObject_BASE item)
        {
            if (OnMechsTab)
            {
                if (Weight != null && item.mechDef?.Chassis?.weightClass != Weight) return false;
                if (Kind != MechKind.Any && (item.GetItemType() == MechLabDraggableItemType.StorePart) != (Kind == MechKind.Parts)) return false;
            }
            if (words.Length == 0) return true;
            string names = Names(item);
            return words.All(names.Contains);
        }

        private string Names(InventoryDataObject_BASE item)
        {
            string id = item.GetId();
            if (!namesById.TryGetValue(id, out string names))
            {
                ChassisDef chassis = item.mechDef?.Chassis;
                names = string.Join("|", new[] { item.GetName(), chassis?.Description.UIName, chassis?.VariantName }
                    .Where(name => !string.IsNullOrEmpty(name))
                    .Select(name => Plain(new Localize.Text(name).ToString())));
                namesById[id] = names;
            }
            return names;
        }

        // Letters and digits only, so that "ac10" finds AC/10 and "lrm 10" finds LRM10.
        private static string Plain(string text)
        {
            var plain = new StringBuilder(text.Length);
            foreach (char c in text)
                if (char.IsLetterOrDigit(c)) plain.Append(char.ToLowerInvariant(c));
            return plain.ToString();
        }
    }
}
