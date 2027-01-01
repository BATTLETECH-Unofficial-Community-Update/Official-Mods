using System;
using System.Globalization;
using System.Text;

namespace UCUSaveManager;

/// <summary>The rules for a save's name. No game types, so the tests run without the game.</summary>
internal static class SaveNames
{
    /// <summary>The load screen's name column holds this many characters.</summary>
    public const int Longest = 40;

    private const string ArenaPrefix = "ARENA - ";

    /// <summary>"3025-08-14 - Detroit". A skirmish has no date.</summary>
    public static string Default(DateTime? date, string place)
    {
        string name = Clean(place);
        if (date != null) name = date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " - " + name;
        return (name.Length > Longest ? name.Substring(0, Longest) : name).Trim();
    }

    /// <summary>The name the game's database gives a map. Null when it only repeats the map's file name.</summary>
    public static string Map(string friendlyName, string mapId)
    {
        if (string.IsNullOrEmpty(friendlyName) || friendlyName == mapId) return null;
        return friendlyName.StartsWith(ArenaPrefix, StringComparison.Ordinal) ? friendlyName.Substring(ArenaPrefix.Length) : friendlyName;
    }

    public static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Brackets and braces are markup to the game's text labels and its search box.</summary>
    public static bool Allowed(char c) => !char.IsControl(c) && "<>[]{}".IndexOf(c) < 0;

    private static string Clean(string text)
    {
        var clean = new StringBuilder();
        foreach (char c in text ?? "")
            if (Allowed(c)) clean.Append(c);
        return clean.ToString();
    }
}
