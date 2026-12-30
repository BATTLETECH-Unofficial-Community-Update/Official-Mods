using System.Globalization;
using System.Text.RegularExpressions;

namespace UCURetailECMTweak;

/// <summary>Tells from names and AI data whether another mod deals with ECM.</summary>
public static class EcmNames
{
    private static readonly Regex Name = new(@"ECM(?![a-z])|(?<![A-Za-z])(ecm|Ecm|EWE|EWS)(?![A-Za-z])", RegexOptions.CultureInvariant);

    private static readonly Regex Pull = new(
        "\"Float_(?:Sprint)?PreferHostileECMFields\"[^{}]*\\{[^{}]*\"floatVal\"\\s*:\\s*\"?(-?[0-9.]+)", RegexOptions.CultureInvariant);

    /// <summary>Whether the id of a part or the name of a mod speaks of ECM.</summary>
    public static bool IsEcm(string name) => name != null && Name.IsMatch(name);

    /// <summary>Whether an AI file gives the pull into an enemy ECM field another value than the base game's.</summary>
    public static bool ChangesPull(string aiVariables)
    {
        foreach (Match match in Pull.Matches(aiVariables))
        {
            if (float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) != ModSettings.BaseGamePull)
            {
                return true;
            }
        }

        return false;
    }
}
