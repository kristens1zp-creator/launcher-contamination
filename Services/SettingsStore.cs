using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Settings Load()
    {
        try
        {
            var path = File.Exists(AppPaths.SettingsFile)
                ? AppPaths.SettingsFile
                : AppPaths.LegacySettingsFile;

            if (!File.Exists(path))
            {
                return new Settings();
            }

            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<Settings>(json, JsonOptions);
            if (settings is null)
            {
                return new Settings();
            }

            settings.Nickname = (settings.Nickname ?? string.Empty).Trim();
            settings.InstallDir = (settings.InstallDir ?? string.Empty).Trim();

            var maxRam = RamPolicy.Max(HardwareInfo.TotalRamGb);
            settings.RamGb = Math.Clamp(settings.RamGb, AppConfig.MinRamGb, maxRam);
            if (settings.RamAuto)
            {
                settings.RamGb = RamPolicy.Recommend(HardwareInfo.TotalRamGb);
            }
            if (!Enum.IsDefined(settings.AfterLaunch))
            {
                settings.AfterLaunch = AfterLaunchAction.Close;
            }

            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    public static void Save(Settings settings)
    {
        AppPaths.EnsureConfigRoot();
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = AppPaths.SettingsFile + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.SettingsFile, true);
    }
}
