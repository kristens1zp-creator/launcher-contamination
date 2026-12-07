using System.IO;

namespace MyLauncher.Core;

/// <summary>Пути установки игры: клиент, Java, версия и временный кеш.</summary>
public sealed class GamePaths
{
    public GamePaths(string? root)
    {
        Root = Normalize(root);
    }

    public string Root { get; }

    public string Client => Path.Combine(Root, "client");
    public string Runtime => Path.Combine(Root, "runtime");
    public string Cache => Path.Combine(Root, "cache");
    public string VersionFile => Path.Combine(Root, "version.txt");
    public string Javaw => Path.Combine(Runtime, "bin", "javaw.exe");

    public void EnsureRoot() => Directory.CreateDirectory(Root);

    public long GetInstalledBytes()
    {
        long total = 0;
        total += GetDirectorySize(Client);
        total += GetDirectorySize(Runtime);
        total += GetFileSize(VersionFile);
        return total;
    }

    public static string Normalize(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return AppPaths.DefaultInstallRoot;
        }

        try
        {
            return Path.GetFullPath(root.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return AppPaths.DefaultInstallRoot;
        }
    }

    private static long GetDirectorySize(string path)
    {
        if (!Directory.Exists(path))
        {
            return 0;
        }

        try
        {
            return Directory
                .EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => GetFileSize(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static long GetFileSize(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
