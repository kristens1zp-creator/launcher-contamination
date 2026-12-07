using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using MyLauncher.Core;

namespace MyLauncher.Services;

public static class ArchiveService
{
    /// <summary>Расширение архива по URL (query-строка игнорируется).</summary>
    public static string ExtensionFor(string url)
    {
        var path = url;
        var queryIndex = path.IndexOf('?');
        if (queryIndex >= 0)
        {
            path = path[..queryIndex];
        }

        var lower = path.ToLowerInvariant();
        if (lower.EndsWith(".tar.gz", StringComparison.Ordinal))
        {
            return ".tar.gz";
        }

        if (lower.EndsWith(".tgz", StringComparison.Ordinal))
        {
            return ".tgz";
        }

        if (lower.EndsWith(".tar", StringComparison.Ordinal))
        {
            return ".tar";
        }

        return ".zip";
    }

    /// <summary>
    /// Распаковывает zip в targetDir. Если все файлы архива лежат в одной корневой
    /// папке (jdk8u..., client и т.п.), она отбрасывается — содержимое попадает в корень.
    /// skipRelativePath получает путь вида "mods/x.jar" и может пропустить запись.
    /// </summary>
    public static void ExtractZip(
        string archivePath,
        string targetDir,
        IProgress<double>? progress,
        CancellationToken cancellationToken,
        Func<string, bool>? skipRelativePath = null)
    {
        if (!File.Exists(archivePath))
        {
            throw new LauncherException("Архив не найден: " + archivePath);
        }

        var extension = Path.GetExtension(archivePath).ToLowerInvariant();
        if (extension != ".zip")
        {
            throw new LauncherException($"Формат архива \"{extension}\" не поддерживается, нужен .zip.");
        }

        using var archive = ZipFile.OpenRead(archivePath);
        var entries = archive.Entries
            .Where(e => !IsJunkEntry(e.FullName))
            .ToList();

        if (entries.Count == 0)
        {
            throw new LauncherException("Архив пуст.");
        }

        var prefix = DetectSingleRootPrefix(entries.Select(e => e.FullName));

        Directory.CreateDirectory(targetDir);
        var targetRoot = Path.GetFullPath(targetDir);
        var targetPrefix = targetRoot.EndsWith(Path.DirectorySeparatorChar)
            ? targetRoot
            : targetRoot + Path.DirectorySeparatorChar;

        var stopwatch = Stopwatch.StartNew();
        long lastReport = 0;
        var processed = 0;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            processed++;

            var relative = StripPrefix(Normalize(entry.FullName), prefix);
            if (relative.Length == 0)
            {
                continue;
            }

            if (skipRelativePath?.Invoke(relative) == true)
            {
                continue;
            }

            var destination = Path.GetFullPath(
                Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar)));

            if (!destination.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(destination, targetRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new LauncherException("Архив содержит недопустимый путь: " + entry.FullName);
            }

            if (IsDirectoryEntry(entry))
            {
                Directory.CreateDirectory(destination);
            }
            else
            {
                var parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                entry.ExtractToFile(destination, true);
            }

            if (stopwatch.ElapsedMilliseconds - lastReport >= 60 || processed == entries.Count)
            {
                lastReport = stopwatch.ElapsedMilliseconds;
                progress?.Report((double)processed / entries.Count);
            }
        }

        progress?.Report(1);
    }

    /// <summary>
    /// Приводит распакованную Java к виду runtime\bin\javaw.exe. Если javaw.exe
    /// оказался глубже (например jdk8u\jre\bin), содержимое его home поднимается в корень.
    /// </summary>
    public static void NormalizeJavaHome(string root)
    {
        if (File.Exists(Path.Combine(root, "bin", "javaw.exe")))
        {
            return;
        }

        var candidates = Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "javaw.exe", SearchOption.AllDirectories)
                .OrderBy(p => p.Length)
                .ToList()
            : new List<string>();

        if (candidates.Count == 0)
        {
            return;
        }

        var home = Path.GetDirectoryName(Path.GetDirectoryName(candidates[0]));
        if (home is null)
        {
            return;
        }

        if (!string.Equals(
                Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            PromoteInto(home, root);
        }
    }

    /// <summary>Переносит содержимое source в target (с перезаписью файлов) и удаляет source.</summary>
    public static void PromoteInto(string source, string target)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        if (string.Equals(
                Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Directory.CreateDirectory(target);
        MergeInto(source, target);
    }

    private static void MergeInto(string source, string target)
    {
        foreach (var entry in Directory.GetFileSystemEntries(source))
        {
            var destination = Path.Combine(target, Path.GetFileName(entry));

            if (Directory.Exists(entry))
            {
                if (Directory.Exists(destination))
                {
                    MergeInto(entry, destination);
                }
                else
                {
                    Directory.Move(entry, destination);
                }
            }
            else
            {
                File.Move(entry, destination, true);
            }
        }

        Directory.Delete(source, true);
    }

    private static string? DetectSingleRootPrefix(IEnumerable<string> entryNames)
    {
        string? prefix = null;

        foreach (var raw in entryNames)
        {
            var name = Normalize(raw);
            if (name.Length == 0)
            {
                continue;
            }

            if (name.EndsWith('/'))
            {
                var directoryName = name.TrimEnd('/');
                if (directoryName.Length > 0 && !directoryName.Contains('/'))
                {
                    if (prefix is null)
                    {
                        prefix = directoryName;
                        continue;
                    }

                    if (string.Equals(prefix, directoryName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    return null;
                }
            }

            var separatorIndex = name.IndexOf('/');
            if (separatorIndex < 0)
            {
                return null;
            }

            var segment = name[..separatorIndex];
            if (prefix is null)
            {
                prefix = segment;
                continue;
            }

            if (!string.Equals(prefix, segment, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return prefix;
    }

    private static string StripPrefix(string name, string? prefix)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return name;
        }

        if (string.Equals(name, prefix, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var withSlash = prefix + "/";
        return name.StartsWith(withSlash, StringComparison.OrdinalIgnoreCase)
            ? name[withSlash.Length..]
            : name;
    }

    private static string Normalize(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        var normalized = name.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized.TrimStart('/');
    }

    private static bool IsJunkEntry(string name)
    {
        var normalized = Normalize(name);
        if (normalized.Length == 0)
        {
            return true;
        }

        if (normalized.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return normalized.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) ||
               normalized.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDirectoryEntry(ZipArchiveEntry entry) =>
        entry.FullName.EndsWith('/') ||
        entry.FullName.EndsWith('\\') ||
        (entry.Name.Length == 0 && entry.Length == 0);
}
