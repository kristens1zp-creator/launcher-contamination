using System.IO;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class ClientService
{
    private static readonly string[] ReplacedDirectories = { "mods", "config", "libraries" };

    private readonly HttpDownloader _downloader;
    private readonly ManifestService _manifests;
    private readonly GamePaths _paths;

    public ClientService(HttpDownloader downloader, ManifestService manifests, GamePaths paths)
    {
        _downloader = downloader;
        _manifests = manifests;
        _paths = paths;
    }

    public async Task EnsureAsync(Manifest manifest, IProgress<StageProgress> progress, CancellationToken cancellationToken)
    {
        var targetVersion = manifest.ClientVersion!.Trim();
        var installedVersion = _manifests.ReadLocalVersion();
        var needsUpdate = !Directory.Exists(_paths.Client) ||
                          !string.Equals(installedVersion, targetVersion, StringComparison.Ordinal);

        if (!needsUpdate)
        {
            progress.Report(new StageProgress(1, "Клиент актуален"));
            return;
        }

        if (string.IsNullOrWhiteSpace(manifest.ClientUrl))
        {
            throw new LauncherException("В manifest.json отсутствует поле client_url.");
        }

        _paths.EnsureRoot();
        Directory.CreateDirectory(_paths.Cache);

        progress.Report(new StageProgress(0, "Очистка старых файлов…"));
        await Task.Run(() => CleanPreviousInstallation(cancellationToken), cancellationToken);

        var archivePath = Path.Combine(_paths.Cache, "client" + ArchiveService.ExtensionFor(manifest.ClientUrl));

        try
        {
            progress.Report(new StageProgress(0.02, "Скачивание клиента…"));

            var downloadProgress = new Progress<DownloadProgress>(download =>
                progress.Report(new StageProgress(0.02 + download.Fraction * 0.63,
                    download.ToMessage("Скачивание клиента"))));

            await _downloader.DownloadFileAsync(manifest.ClientUrl, archivePath, downloadProgress, cancellationToken);

            progress.Report(new StageProgress(0.65, "Распаковка клиента…"));

            var extractProgress = new Progress<double>(fraction =>
                progress.Report(new StageProgress(0.65 + fraction * 0.35,
                    $"Распаковка клиента — {(int)(fraction * 100)}%")));

            await Task.Run(
                () => ArchiveService.ExtractZip(
                    archivePath, _paths.Client, extractProgress, cancellationToken, KeepLocalFiles),
                cancellationToken);

            NormalizeClientRoot();
            _manifests.WriteLocalVersion(targetVersion);
        }
        finally
        {
            FileSystemHelper.TryDelete(archivePath);
        }

        progress.Report(new StageProgress(1, "Клиент обновлён"));
    }

    /// <summary>options.txt и screenshots/ переживают обновление.</summary>
    private bool KeepLocalFiles(string relativePath)
    {
        var path = relativePath.TrimStart('/');

        if (path.StartsWith("screenshots/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(path, "options.txt", StringComparison.OrdinalIgnoreCase) &&
               File.Exists(Path.Combine(_paths.Client, "options.txt"));
    }

    private void CleanPreviousInstallation(CancellationToken cancellationToken)
    {
        foreach (var name in ReplacedDirectories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileSystemHelper.DeleteDirectory(Path.Combine(_paths.Client, name));
        }
    }

    /// <summary>Страховка на случай архива с лишней корневой папкой.</summary>
    private void NormalizeClientRoot()
    {
        if (!Directory.Exists(_paths.Client) ||
            Directory.Exists(Path.Combine(_paths.Client, "versions")))
        {
            return;
        }

        var directories = Directory.GetDirectories(_paths.Client);
        if (directories.Length != 1)
        {
            return;
        }

        var candidate = directories[0];
        var looksLikeGame = Directory.Exists(Path.Combine(candidate, "versions")) ||
                            Directory.Exists(Path.Combine(candidate, "libraries")) ||
                            Directory.Exists(Path.Combine(candidate, "assets"));

        if (looksLikeGame)
        {
            ArchiveService.PromoteInto(candidate, _paths.Client);
        }
    }
}
