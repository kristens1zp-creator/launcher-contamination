using System.Text.Json.Serialization;
using MyLauncher.Core;

namespace MyLauncher.Models;

/// <summary>Схема settings.json.</summary>
public sealed class Settings
{
    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = string.Empty;

    [JsonPropertyName("ram_gb")]
    public int RamGb { get; set; } = AppConfig.DefaultRamGb;

    [JsonPropertyName("ram_auto")]
    public bool RamAuto { get; set; } = true;

    [JsonPropertyName("install_dir")]
    public string InstallDir { get; set; } = string.Empty;

    [JsonPropertyName("after_launch")]
    public AfterLaunchAction AfterLaunch { get; set; } = AfterLaunchAction.Close;
}
