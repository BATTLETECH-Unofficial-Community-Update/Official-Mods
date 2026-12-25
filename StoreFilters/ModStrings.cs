using BattleTech;

namespace StoreFilters
{
    internal static class ModStrings
    {
        public static UcuTextCatalog Catalog { get; private set; }

        public static void Init(string modDirectory)
        {
            Catalog = UcuModStrings.Register("StoreFilters", modDirectory);
        }
    }
}
