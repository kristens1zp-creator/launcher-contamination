using System.IO;

namespace MyLauncher.Core;

/// <summary>Все рабочие пути лаунчера внутри %AppData%\.myserver.</summary>
public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".myserver");

    public static string Runtime => Path.Combine(Root, "runtime");
    public static string Client => Path.Combine(Root, "client");
    public static string Cache => Path.Combine(Root, "cache");
    public static string VersionFile => Path.Combine(Root, "version.txt");
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string ManifestUrlFile => Path.Combine(Root, "manifest.url");

    public static string Javaw => Path.Combine(Runtime, "bin", "javaw.exe");

    public static void EnsureRoot() => Directory.CreateDirectory(Root);
}
