using System.Text.Json.Serialization;

namespace MyLauncher.Models;

/// <summary>Схема manifest.json.</summary>
public sealed class Manifest
{
    [JsonPropertyName("client_version")]
    public string? ClientVersion { get; set; }

    [JsonPropertyName("client_url")]
    public string? ClientUrl { get; set; }

    [JsonPropertyName("jre_url")]
    public string? JreUrl { get; set; }

    [JsonPropertyName("server_ip")]
    public string? ServerIp { get; set; }

    [JsonPropertyName("server_port")]
    public int? ServerPort { get; set; }

    [JsonIgnore]
    public bool HasServer => !string.IsNullOrWhiteSpace(ServerIp);

    [JsonIgnore]
    public int EffectiveServerPort =>
        ServerPort is > 0 and <= 65535 ? ServerPort.Value : Core.AppConfig.DefaultServerPort;
}
