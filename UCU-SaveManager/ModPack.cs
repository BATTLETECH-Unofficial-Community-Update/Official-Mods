using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace UCUSaveManager;

/// <summary>Which mod pack this install runs, found the way the UCU launcher finds it.</summary>
internal static class ModPack
{
    /// <summary>The running pack's name, or "" without one.</summary>
    public static string Current { get; private set; } = "";

    public static void Find(string modDirectory) => Current = Name(modDirectory);

    public static string Name(string modDirectory)
    {
        // The launcher puts official mods one folder deeper, in Mods\UCU Official Mods. ModTek is always in Mods itself.
        string modsFolder = Path.GetFullPath(modDirectory);
        while (!Directory.Exists(Path.Combine(modsFolder, "ModTek")))
        {
            modsFolder = Path.GetDirectoryName(modsFolder);
            if (modsFolder == null) return "";
        }
        string install = Path.GetDirectoryName(modsFolder);
        // On a Mac, Mods is inside the app (BattleTech.app/Contents/Resources) and the launcher's record is beside it.
        if (Path.GetFileName(install) == "Resources") install = Path.GetFullPath(Path.Combine(install, "..", "..", ".."));
        // The launcher's record of the pack it linked, and the file by which a pack names itself.
        string source = (string)Read(Path.Combine(install, ".mod-link.json"))?["source"];
        string ownName = source == null ? null : (string)Read(Path.Combine(source, "ucu-pack.json"))?["name"];
        return ownName ?? Known(Directory.GetDirectories(modsFolder).Select(Path.GetFileName)) ?? Path.GetFileName(source?.TrimEnd('\\', '/')) ?? "";
    }

    // The launcher's rules, in its order: BEX:T ships a mod whose name the BTA rule matches.
    private static string Known(IEnumerable<string> mods)
    {
        List<string> names = mods.ToList();
        if (names.Exists(n => n.Equals("HyadesRim", StringComparison.OrdinalIgnoreCase))) return "Hyades Rim";
        if (names.Exists(n => n.StartsWith("BT_Extended", StringComparison.OrdinalIgnoreCase) || n.Contains("BEX"))) return "BEX:T";
        if (names.Exists(n => n.IndexOf("BT Advanced", StringComparison.OrdinalIgnoreCase) >= 0 || n.Contains("BTA"))) return "BTA";
        return null;
    }

    private static JObject Read(string path)
    {
        try
        {
            return File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null; // the pack is then known by its mods, or not at all
        }
    }
}
