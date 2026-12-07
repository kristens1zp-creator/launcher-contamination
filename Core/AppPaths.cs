using System;
using System.IO;

namespace MyLauncher.Core;

/// <summary>Настройки и служебные файлы лаунчера. Игровые файлы живут в <see cref="GamePaths"/>.</summary>
public static class AppPaths
{
    private const string ConfigFolderName = "config";

    private static readonly Lazy<string> ConfigRootPath = new(ResolveConfigRoot);

    /// <summary>
    /// Папка конфига рядом с лаунчером: %LocalAppData%\Programs\Contamination\config
    /// для установленной версии или config рядом с portable exe.
    /// </summary>
    public static string ConfigRoot => ConfigRootPath.Value;

    /// <summary>Прежнее место настроек и, возможно, старой установки игры.</summary>
    public static string LegacyConfigRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".myserver");

    public static string SettingsFile => Path.Combine(ConfigRoot, "settings.json");
    public static string ManifestUrlFile => Path.Combine(ConfigRoot, "manifest.url");

    public static string LegacySettingsFile => Path.Combine(LegacyConfigRoot, "settings.json");
    public static string LegacyManifestUrlFile => Path.Combine(LegacyConfigRoot, "manifest.url");

    /// <summary>
    /// Папка игры по умолчанию: рядом с лаунчером, в подпапке game.
    /// Для установленной версии это %LocalAppData%\Programs\Contamination\game,
    /// для portable — папка, из которой запущен exe.
    /// </summary>
    public static string DefaultInstallRoot { get; } = Path.Combine(GetLauncherDirectory(), "game");

    /// <summary>Куда складывать игру, если рядом с лаунчером нет прав на запись.</summary>
    public static string FallbackInstallRoot => LegacyConfigRoot;

    public static void EnsureConfigRoot() => Directory.CreateDirectory(ConfigRoot);

    /// <summary>
    /// Переносит настройки из %AppData%\.myserver в папку config рядом с лаунчером.
    /// Старую папку удаляет только если в ней нет установленной игры.
    /// </summary>
    public static void MigrateLegacyConfig()
    {
        try
        {
            if (!File.Exists(LegacySettingsFile) || File.Exists(SettingsFile))
            {
                return;
            }

            Directory.CreateDirectory(ConfigRoot);
            File.Copy(LegacySettingsFile, SettingsFile, false);

            if (File.Exists(LegacyManifestUrlFile) && !File.Exists(ManifestUrlFile))
            {
                File.Copy(LegacyManifestUrlFile, ManifestUrlFile, false);
            }

            if (!HasInstallation(LegacyConfigRoot))
            {
                TryDeleteLegacyConfig();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Миграция не должна мешать запуску: SettingsStore прочитает старый файл.
        }
    }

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

    private static string ResolveConfigRoot()
    {
        var besideLauncher = Path.Combine(GetLauncherDirectory(), ConfigFolderName);
        if (TryPrepareDirectory(besideLauncher))
        {
            return besideLauncher;
        }

        var roaming = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ConfigFolderName);
        TryPrepareDirectory(roaming);
        return roaming;
    }

    private static bool TryPrepareDirectory(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static void TryDeleteLegacyConfig()
    {
        try
        {
            File.Delete(LegacySettingsFile);
            File.Delete(LegacyManifestUrlFile);

            if (Directory.GetFileSystemEntries(LegacyConfigRoot).Length == 0)
            {
                Directory.Delete(LegacyConfigRoot);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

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
