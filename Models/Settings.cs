using System.Text.Json.Serialization;
using MyLauncher.Core;

namespace MyLauncher.Models;

/// <summary>Содержимое settings.json.</summary>
public sealed class Settings
{
    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = string.Empty;

    [JsonPropertyName("ram_gb")]
    public int RamGb { get; set; } = AppConfig.DefaultRamGb;
}
