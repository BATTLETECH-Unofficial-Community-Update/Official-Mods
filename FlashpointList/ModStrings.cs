using BattleTech;

namespace FlashpointList
{
    internal static class ModStrings
    {
        public static UcuTextCatalog Catalog { get; private set; }

        public static void Init(string modDirectory)
        {
            Catalog = UcuModStrings.Register("FlashpointList", modDirectory);
        }
    }
}
