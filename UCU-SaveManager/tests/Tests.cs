using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UCUSaveManager;
using Xunit;

public class Tests
{
    private static readonly DateTime Day = new DateTime(3025, 8, 14);

    [Theory]
    [InlineData("Detroit", "3025-08-14 - Detroit")]
    [InlineData("Escarpment Valley", "3025-08-14 - Escarpment Valley")]
    [InlineData("<b>Odd</b> {0} [[x]]", "3025-08-14 - bOdd/b 0 x")]
    [InlineData("Story Encounter 7: Gunboat Diplomacy and more", "3025-08-14 - Story Encounter 7: Gunboat")]
    public void DefaultNameIsDateThenPlace(string place, string name) => Assert.Equal(name, SaveNames.Default(Day, place));

    [Fact]
    public void SkirmishNameHasNoDate() => Assert.Equal("Alpine River", SaveNames.Default(null, "Alpine River"));

    [Theory]
    [InlineData("ARENA - Alpine River", "mapArena_AlpineRiver_iGlc", "Alpine River")]
    [InlineData("High Peak", "mapGeneral_highPeak_iGlc", "High Peak")]
    [InlineData("mapStory_StoryEncounter1b_vHigh", "mapStory_StoryEncounter1b_vHigh", null)]
    [InlineData(null, null, null)]
    public void MapName(string friendlyName, string mapId, string name) => Assert.Equal(name, SaveNames.Map(friendlyName, mapId));

    [Fact]
    public void SameNameIgnoresCaseAndOuterSpaces()
    {
        Assert.True(SaveNames.Same(" Before The Drop", "before the drop "));
        Assert.False(SaveNames.Same("Before the drop", "Before the drop 2"));
    }

    [Theory]
    [InlineData(null, null, "", "RandomMod")]
    [InlineData(null, null, "BTA", "BT Advanced Core,RandomMod")]
    [InlineData(null, null, "BEX:T", "BT_Extended_CE,BTAdditionalDificultyOptions")]
    [InlineData("pack", null, "pack", "SomeMod")]
    [InlineData("pack", "{ \"schema\": 1, \"name\": \"My Pack\" }", "My Pack", "BT Advanced Core")]
    [InlineData("pack", "{ broken", "BTA", "BT Advanced Core")]
    public void PackName(string linked, string info, string name, string mods)
    {
        foreach (string modsFolder in new[] { "Mods", "BattleTech.app/Contents/Resources/Mods" })
            foreach (string mod in new[] { "UCU-SaveManager", "UCU Official Mods/UCU-SaveManager" })
                PackNameIn(modsFolder, mod, linked, info, name, mods);
    }

    private static void PackNameIn(string modsFolder, string thisMod, string linked, string info, string name, string mods)
    {
        string root = Directory.CreateTempSubdirectory("ucu-save-manager").FullName;
        try
        {
            foreach (string mod in (mods + ",ModTek," + thisMod).Split(',')) Directory.CreateDirectory(Path.Combine(root, modsFolder, mod));
            if (linked != null)
            {
                string pack = Directory.CreateDirectory(Path.Combine(root, linked)).FullName;
                File.WriteAllText(Path.Combine(root, ".mod-link.json"), new JObject { ["source"] = pack + Path.DirectorySeparatorChar }.ToString());
                if (info != null) File.WriteAllText(Path.Combine(pack, "ucu-pack.json"), info);
            }
            Assert.Equal(name, ModPack.Name(Path.Combine(root, modsFolder, thisMod)));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void BrokenSettingsGiveTheDefaults()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{ \"AllowDuplicateNames\": maybe }");
            ModSettings settings = ModSettings.Load(path, out string error);
            Assert.NotNull(error);
            Assert.False(settings.AllowDuplicateNames);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ModOptionsMatchTheSettings()
    {
        JObject shipped = JObject.Parse(File.ReadAllText("settings.json"));
        JToken[] options = JObject.Parse(File.ReadAllText("modoptions.json"))["options"].ToArray();
        Assert.Equal(shipped.Properties().Select(p => p.Name), options.Select(o => (string)o["key"]));
        foreach (JToken option in options)
        {
            Assert.True(JToken.DeepEquals(shipped[(string)option["key"]], option["default"]));
            Assert.Equal(typeof(bool), typeof(ModSettings).GetProperty((string)option["key"]).PropertyType);
            Assert.Equal("Settings." + option["key"], (string)option["reflectMember"]);
        }
    }
}
