using System.Linq;
using Newtonsoft.Json.Linq;
using UCURetailECMTweak;
using Xunit;

public class Tests
{
    [Theory]
    [InlineData("Gear_Sensor_Prototype_ECM", true)]
    [InlineData("Gear_Sensor_Prototype_EWE", true)]
    [InlineData("UCP_Gear_ECM_Guardian", true)]
    [InlineData("Gear_GuardianECM", true)]
    [InlineData("gear_ecm_suite", true)]
    [InlineData("Gear_EWS_Watchdog", true)]
    [InlineData("Gear_Sensor_Prototype_ActiveProbe", false)]
    [InlineData("Weapon_PPC_PPC_0-STOCK", false)]
    [InlineData("SecmentedArmor", false)]
    [InlineData("Jewels", false)]
    [InlineData(null, false)]
    public void KnowsEcmByName(string name, bool expected) => Assert.Equal(expected, EcmNames.IsEcm(name));

    [Theory]
    [InlineData("100", "100", false)]
    [InlineData("100.0", "100", false)]
    [InlineData("100", "2", true)]
    [InlineData("0.3", "100", true)]
    public void SeesAnotherPull(string walk, string sprint, bool expected) => Assert.Equal(expected, EcmNames.ChangesPull(Ai(walk, sprint)));

    [Fact]
    public void AiFileWithoutThePullChangesNothing() => Assert.False(EcmNames.ChangesPull("{ \"k\" : \"Float_PreferFriendlyECMFields\", \"v\" : { \"floatVal\" : 1 } }"));

    [Fact]
    public void ShippedSettingsAndOptionsAreTheDefaults()
    {
        ModSettings shipped = ModSettings.Load("settings.json", out string error);
        Assert.Null(error);
        var defaults = JObject.FromObject(new ModSettings());
        Assert.Equal(defaults, JObject.FromObject(shipped));
        var options = JObject.Parse(System.IO.File.ReadAllText("modoptions.json"))["options"].ToDictionary(o => (string)o["key"], o => o["default"]);
        Assert.Equal(defaults.Properties().Select(p => p.Name).Order(), options.Keys.Order());
        Assert.All(options, option => Assert.Equal(defaults[option.Key].ToString(), option.Value.ToString()));
    }

    [Fact]
    public void BrokenFileGivesDefaults()
    {
        Assert.Equal(1, ModSettings.Load("missing.json", out string error).ExtraCharges);
        Assert.NotNull(error);
    }

    // As the game's global.json writes them, comments included.
    private static string Ai(string walk, string sprint) =>
        $"{{\n /* walk */\n \"k\" : \"Float_PreferHostileECMFields\",\n \"v\" : \n {{\n \"type\" : \"Float\",\n \"floatVal\" : {walk}\n }}\n}},\n{{\n \"k\" : \"Float_SprintPreferHostileECMFields\",\n \"v\" : {{ \"type\" : \"Float\", \"floatVal\" : {sprint} }}\n}}";
}
