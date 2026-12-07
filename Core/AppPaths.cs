using System.IO;

namespace MyLauncher.Core;

/// <summary>Настройки и служебные файлы лаунчера. Игровые файлы живут в <see cref="GamePaths"/>.</summary>
public static class AppPaths
{
    public static string ConfigRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".myserver");

    public static string DefaultInstallRoot => ConfigRoot;

    public static string SettingsFile => Path.Combine(ConfigRoot, "settings.json");
    public static string ManifestUrlFile => Path.Combine(ConfigRoot, "manifest.url");

    public static void EnsureConfigRoot() => Directory.CreateDirectory(ConfigRoot);
}
