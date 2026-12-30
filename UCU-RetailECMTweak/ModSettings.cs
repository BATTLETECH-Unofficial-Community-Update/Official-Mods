using System;
using System.IO;
using Newtonsoft.Json;

namespace UCURetailECMTweak;

/// <summary>settings.json, which Mod Options also writes. A null in the file keeps the default.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed class ModSettings
{
    /// <summary>The AI's weight for the base game: far above every other reason to stand somewhere.</summary>
    public const int BaseGamePull = 100;

    /// <summary>Below this the AI stays outside the field and never fires.</summary>
    public const int LeastPull = 2;

    public int ExtraCharges { get; set; } = 1;

    public int AiPull { get; set; } = 4;

    /// <summary>Reads settings.json. A missing or broken file gives the defaults, and <paramref name="error"/> says why.</summary>
    public static ModSettings Load(string path, out string error)
    {
        error = null;
        try
        {
            return JsonConvert.DeserializeObject<ModSettings>(File.ReadAllText(path)) ?? new ModSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = ex.Message;
            return new ModSettings();
        }
    }
}
