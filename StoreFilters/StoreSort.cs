using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using BattleTech.UI;

namespace StoreFilters
{
    internal enum SortBy
    {
        Type, // the game's own order
        PriceUp,
        PriceDown,
        TonnageUp,
        TonnageDown,
        Name
    }

    /// <summary>Orders the store list. Items that tie are ordered by name.</summary>
    internal sealed class StoreSort : IComparer<InventoryDataObject_BASE>
    {
        // In the order of SortBy.
        internal static List<string> GetTitles() => new List<string>
        {
            ModStrings.Catalog.Get("sort.type"),
            ModStrings.Catalog.Get("sort.priceAsc"),
            ModStrings.Catalog.Get("sort.priceDesc"),
            ModStrings.Catalog.Get("sort.tonnageAsc"),
            ModStrings.Catalog.Get("sort.tonnageDesc"),
            ModStrings.Catalog.Get("sort.name")
        };

        private static readonly Regex Numbers = new Regex("[0-9]+");

        private readonly SortBy sortBy;
        private readonly bool buying;

        // A sort compares each item many times, and mods hook the price. The list gets a new StoreSort each time the game sorts it, so no price is kept for long.
        private readonly Dictionary<InventoryDataObject_BASE, (float Number, string Name)> keys = new Dictionary<InventoryDataObject_BASE, (float, string)>();

        internal StoreSort(SortBy sortBy, bool buying)
        {
            this.sortBy = sortBy;
            this.buying = buying;
        }

        public int Compare(InventoryDataObject_BASE a, InventoryDataObject_BASE b)
        {
            (float Number, string Name) first = Key(a), second = Key(b);
            int order = first.Number.CompareTo(second.Number);
            if (sortBy == SortBy.PriceDown || sortBy == SortBy.TonnageDown) order = -order;
            if (order == 0) order = string.Compare(first.Name, second.Name, StringComparison.CurrentCultureIgnoreCase);
            return order != 0 ? order : string.CompareOrdinal(a.GetId(), b.GetId());
        }

        private (float Number, string Name) Key(InventoryDataObject_BASE item)
        {
            if (!keys.TryGetValue(item, out (float, string) key))
            {
                // Padded numbers put LRM5 before LRM10.
                string name = Numbers.Replace(item.GetName() ?? "", number => number.Value.PadLeft(8, '0'));
                keys[item] = key = (Number(item), name);
            }
            return key;
        }

        private float Number(InventoryDataObject_BASE item)
        {
            switch (sortBy)
            {
                case SortBy.PriceUp:
                case SortBy.PriceDown:
                    // The price that the row shows.
                    return buying && item is InventoryDataObject_SHOP sold ? sold.GetShop().GetPurchasePrice(item.shopDefItem) : item.GetCBillValue();
                case SortBy.TonnageUp:
                case SortBy.TonnageDown:
                    return item.mechDef?.Chassis?.Tonnage ?? (item.weaponDef ?? item.componentDef)?.Tonnage ?? 0f;
                default:
                    return 0f;
            }
        }
    }
}
