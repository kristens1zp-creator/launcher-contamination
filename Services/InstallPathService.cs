using System.IO;
using MyLauncher.Core;

namespace MyLauncher.Services;

/// <summary>Проверка и перенос папки установки игры.</summary>
public static class InstallPathService
{
    public const long MinFreeBytes = 700L * 1024 * 1024;

    public static bool TryValidate(
        string path,
        GamePaths current,
        out string normalized,
        out string error,
        out string info)
    {
        normalized = string.Empty;
        error = string.Empty;
        info = string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Укажите папку для игры.";
            return false;
        }

        if (!Path.IsPathRooted(path.Trim()))
        {
            error = "Нужен полный путь, например D:\\Games\\Contamination.";
            return false;
        }

        try
        {
            normalized = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "Некорректный путь.";
            return false;
        }

        var pathRoot = Path.GetPathRoot(normalized);
        if (pathRoot is null || string.Equals(
                pathRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            error = "Выберите папку, а не корень диска.";
            return false;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrEmpty(windows) && IsSubPath(normalized, windows))
        {
            error = "Нельзя использовать системную папку Windows.";
            return false;
        }

        if (!string.Equals(normalized, current.Root, StringComparison.OrdinalIgnoreCase) &&
            (IsSubPath(normalized, current.Root) || IsSubPath(current.Root, normalized)))
        {
            error = "Нельзя выбирать папку внутри текущей установки или её родителя.";
            return false;
        }

        try
        {
            Directory.CreateDirectory(normalized);
            var probe = Path.Combine(normalized, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = "Нет доступа для записи в эту папку: " + ex.Message;
            return false;
        }

        if (HasInstallation(normalized) &&
            !string.Equals(normalized, current.Root, StringComparison.OrdinalIgnoreCase))
        {
            error = "В этой папке уже есть установка. Выберите пустую папку.";
            return false;
        }

        long freeBytes;
        try
        {
            freeBytes = new DriveInfo(Path.GetPathRoot(normalized)!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            freeBytes = long.MaxValue;
        }

        if (freeBytes < MinFreeBytes)
        {
            error = $"Недостаточно свободного места: {FormatGb(freeBytes)}. Нужно минимум около 700 МБ.";
            return false;
        }

        var installedBytes = current.GetInstalledBytes();
        info = $"Свободно: {FormatGb(freeBytes)}" +
               (installedBytes > 0 ? $" · будет перенесено: {FormatGb(installedBytes)}" : string.Empty);

        return true;
    }

    public static async Task MoveAsync(
        GamePaths source,
        string targetRoot,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var target = new GamePaths(targetRoot);
        if (string.Equals(source.Root, target.Root, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        target.EnsureRoot();

        var directories = new[] { source.Client, source.Runtime };
        long totalBytes = directories.Sum(GetDirectorySize) +
                          (File.Exists(source.VersionFile) ? new FileInfo(source.VersionFile).Length : 0);
        long movedBytes = 0;

        foreach (var directory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!Directory.Exists(directory))
            {
                continue;
            }

            var targetDirectory = Path.Combine(target.Root, Path.GetFileName(directory));
            if (Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
            {
                throw new LauncherException("В выбранной папке уже есть " + Path.GetFileName(directory) + ".");
            }

            await Task.Run(
                () => MoveDirectory(
                    directory,
                    targetDirectory,
                    bytes =>
                    {
                        movedBytes += bytes;
                        progress.Report(totalBytes == 0 ? 1 : (double)movedBytes / totalBytes);
                    },
                    cancellationToken),
                cancellationToken);
        }

        if (File.Exists(source.VersionFile))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetVersion = target.VersionFile;
            try
            {
                File.Move(source.VersionFile, targetVersion);
            }
            catch (IOException)
            {
                File.Copy(source.VersionFile, targetVersion, true);
                File.Delete(source.VersionFile);
            }

            movedBytes += new FileInfo(targetVersion).Length;
            progress.Report(totalBytes == 0 ? 1 : (double)movedBytes / totalBytes);
        }

        // Кеш — временные архивы, переносить его не нужно.
        FileSystemHelper.TryDeleteDirectory(source.Cache);

        progress.Report(1);
    }

    private static void MoveDirectory(
        string source,
        string target,
        Action<long> onBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            Directory.Move(source, target);
            onBytes(GetDirectorySize(target));
            return;
        }
        catch (IOException)
        {
            // Другой диск — копируем вручную.
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, directory)));
            }

            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(source, file);
                var destination = Path.Combine(target, relative);
                var parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                File.Copy(file, destination, true);
                onBytes(new FileInfo(file).Length);
            }

            Directory.Delete(source, true);
        }
        catch
        {
            FileSystemHelper.TryDeleteDirectory(target);
            throw;
        }
    }

    private static bool HasInstallation(string root) =>
        Directory.Exists(Path.Combine(root, "client")) ||
        Directory.Exists(Path.Combine(root, "runtime")) ||
        File.Exists(Path.Combine(root, "version.txt"));

    private static bool IsSubPath(string path, string parent)
    {
        var normalizedPath = Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedParent = Path.GetFullPath(parent)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return normalizedPath.StartsWith(
            normalizedParent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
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
                .Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static string FormatGb(long bytes) =>
        (bytes / 1024d / 1024d / 1024d).ToString("0.#") + " ГБ";
}
