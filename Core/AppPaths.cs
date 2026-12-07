using System;
using System.IO;

namespace MyLauncher.Core;

/// <summary>Настройки и служебные файлы лаунчера. Игровые файлы живут в <see cref="GamePaths"/>.</summary>
public static class AppPaths
{
    public static string ConfigRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".myserver");

    /// <summary>
    /// Папка игры по умолчанию: рядом с лаунчером, в подпапке game.
    /// Для установленной версии это %LocalAppData%\Programs\Contamination\game,
    /// для portable — папка, из которой запущен exe.
    /// </summary>
    public static string DefaultInstallRoot { get; } = Path.Combine(GetLauncherDirectory(), "game");

    public static string SettingsFile => Path.Combine(ConfigRoot, "settings.json");
    public static string ManifestUrlFile => Path.Combine(ConfigRoot, "manifest.url");

    public static void EnsureConfigRoot() => Directory.CreateDirectory(ConfigRoot);

    public static bool IsDefaultInstallRoot(string path)
    {
        try
        {
            return string.Equals(
                TrimSeparators(Path.GetFullPath(path)),
                TrimSeparators(DefaultInstallRoot),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public static bool HasInstallation(string root) =>
        Directory.Exists(Path.Combine(root, "client")) ||
        Directory.Exists(Path.Combine(root, "runtime")) ||
        File.Exists(Path.Combine(root, "version.txt"));

    private static string GetLauncherDirectory()
    {
        var directory = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            directory = Path.GetDirectoryName(Environment.ProcessPath);
        }

        if (string.IsNullOrWhiteSpace(directory))
        {
            directory = Environment.CurrentDirectory;
        }

        return TrimSeparators(Path.GetFullPath(directory));
    }

    private static string TrimSeparators(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
