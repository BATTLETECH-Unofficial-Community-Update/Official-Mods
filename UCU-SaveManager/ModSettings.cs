using System;
using System.IO;
using Newtonsoft.Json;

namespace UCUSaveManager;

/// <summary>settings.json, which Mod Options also writes.</summary>
public sealed class ModSettings
{
    public bool StartWithLastName { get; set; }

    public bool AllowDuplicateNames { get; set; }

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
