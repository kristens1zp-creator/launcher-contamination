using System.IO;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class JavaService
{
    private readonly HttpDownloader _downloader;
    private readonly GamePaths _paths;

    public JavaService(HttpDownloader downloader, GamePaths paths)
    {
        _downloader = downloader;
        _paths = paths;
    }

    public async Task EnsureAsync(Manifest manifest, IProgress<StageProgress> progress, CancellationToken cancellationToken)
    {
        if (File.Exists(_paths.Javaw))
        {
            progress.Report(new StageProgress(1, "Java 8 уже установлена"));
            return;
        }

        if (string.IsNullOrWhiteSpace(manifest.JreUrl))
        {
            throw new LauncherException(
                $"Java 8 не найдена ({_paths.Javaw}), а в manifest.json не указан jre_url.");
        }

        _paths.EnsureRoot();
        Directory.CreateDirectory(_paths.Cache);

        var archivePath = Path.Combine(_paths.Cache, "jre" + ArchiveService.ExtensionFor(manifest.JreUrl));

        try
        {
            progress.Report(new StageProgress(0, "Скачивание Java 8…"));

            var downloadProgress = new Progress<DownloadProgress>(download =>
                progress.Report(new StageProgress(download.Fraction * 0.7,
                    download.ToMessage("Скачивание Java 8"))));

            await _downloader.DownloadFileAsync(manifest.JreUrl, archivePath, downloadProgress, cancellationToken);

            progress.Report(new StageProgress(0.7, "Распаковка Java 8…"));

            var extractProgress = new Progress<double>(fraction =>
                progress.Report(new StageProgress(0.7 + fraction * 0.3,
                    $"Распаковка Java 8 — {(int)(fraction * 100)}%")));

            if (Directory.Exists(_paths.Runtime))
            {
                var runtimePath = _paths.Runtime;
                await Task.Run(() => FileSystemHelper.DeleteDirectory(runtimePath), cancellationToken);
            }

            await Task.Run(
                () => ArchiveService.ExtractZip(archivePath, _paths.Runtime, extractProgress, cancellationToken),
                cancellationToken);

            ArchiveService.NormalizeJavaHome(_paths.Runtime);

            if (!File.Exists(_paths.Javaw))
            {
                throw new LauncherException("В архиве Java не найден bin\\javaw.exe.");
            }
        }
        finally
        {
            FileSystemHelper.TryDelete(archivePath);
        }

        progress.Report(new StageProgress(1, "Java 8 установлена"));
    }
}
