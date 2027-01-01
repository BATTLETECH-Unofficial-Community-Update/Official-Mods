using System;
using BattleTech;
using Localize;

namespace UCUSaveManager;

internal static class ModStrings
{
    private static UcuTextCatalog catalog;

    public static void Init(string modDirectory)
    {
        catalog = UcuModStrings.Register(ModEntry.ModName, modDirectory);
    }

    public static string Get(string key) => catalog.Get(key);

    // Catalog.Format takes tuples, which a net472 build can't pass to the game's net10 Assembly-CSharp (CS1705).
    public static string Get(string key, string token, string value) => Get(key).Replace("{" + token + "}", value);

    /// <summary>A save's real-life date and time, in the order the player's settings give.</summary>
    public static string When(DateTime saveTime) => saveTime.ToLocalTime().ToString(Date.shortPattern + " HH:mm");
}
