using System.Diagnostics;
using System.IO;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class LaunchPipeline
{
    private const double JavaWeight = 0.35;
    private const double ClientWeight = 0.65;

    private readonly GamePaths _paths;
    private readonly ManifestService _manifests;
    private readonly JavaService _java;
    private readonly ClientService _client;
    private readonly GameLauncher _gameLauncher;

    public LaunchPipeline(GamePaths paths)
    {
        _paths = paths;
        var downloader = new HttpDownloader();
        _manifests = new ManifestService(downloader, paths);
        _java = new JavaService(downloader, paths);
        _client = new ClientService(downloader, _manifests, paths);
        _gameLauncher = new GameLauncher(paths);
    }

    public Manifest? Manifest { get; private set; }

    public bool IsReady { get; private set; }

    /// <summary>Клиент уже есть, но версия устарела или не хватает Java.</summary>
    public bool UpdateAvailable { get; private set; }

    public string? Warning { get; private set; }

    /// <summary>Только проверяет манифест и наличие файлов, ничего не скачивая.</summary>
    public async Task CheckAsync(IProgress<StageProgress> progress, CancellationToken cancellationToken)
    {
        IsReady = false;
        UpdateAvailable = false;
        Warning = null;
        Manifest = null;

        progress.Report(new StageProgress(0.01, "Проверка обновлений…"));

        try
        {
            Manifest = await _manifests.FetchAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && HasLocalInstallation())
        {
            Warning = "Не удалось проверить обновления: " + ex.Message;
            Manifest = new Manifest
            {
                ClientVersion = _manifests.ReadLocalVersion() ?? "local",
            };

            progress.Report(new StageProgress(1, "Готово (без проверки обновлений)"));
            IsReady = true;
            return;
        }

        var javaPresent = File.Exists(_paths.Javaw);
        var clientPresent = Directory.Exists(_paths.Client);
        var versionMatches = string.Equals(
            _manifests.ReadLocalVersion(),
            Manifest.ClientVersion!.Trim(),
            StringComparison.Ordinal);

        if (javaPresent && clientPresent && versionMatches)
        {
            progress.Report(new StageProgress(1, "Готово к запуску"));
            IsReady = true;
            return;
        }

        // Если клиент уже лежит на диске — предлагаем обновление, иначе скачивание.
        UpdateAvailable = clientPresent;
        progress.Report(new StageProgress(
            0,
            UpdateAvailable ? "Доступно обновление" : "Клиент не установлен"));
    }

    /// <summary>Скачивает Java и клиент по уже загруженному манифесту.</summary>
    public async Task DownloadAsync(IProgress<StageProgress> progress, CancellationToken cancellationToken)
    {
        if (Manifest is null)
        {
            throw new LauncherException("Манифест не загружен. Нажмите «Повторить», чтобы проверить обновления.");
        }

        IsReady = false;

        await _java.EnsureAsync(
            Manifest,
            new WeightedProgress(progress, 0, JavaWeight),
            cancellationToken);

        await _client.EnsureAsync(
            Manifest,
            new WeightedProgress(progress, JavaWeight, ClientWeight),
            cancellationToken);

        progress.Report(new StageProgress(1, "Готово к запуску"));
        UpdateAvailable = false;
        IsReady = true;
    }

    public async Task<Process> LaunchAsync(
        string nickname,
        int ramGb,
        IProgress<StageProgress> progress,
        CancellationToken cancellationToken)
    {
        if (!IsReady || Manifest is null)
        {
            throw new LauncherException("Игра ещё не подготовлена. Дождитесь окончания проверки.");
        }

        progress.Report(new StageProgress(0.2, "Запуск игры…"));
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();

        var process = _gameLauncher.Start(nickname, ramGb, Manifest);
        progress.Report(new StageProgress(1, "Игра запущена"));
        return process;
    }

    private bool HasLocalInstallation() =>
        File.Exists(_paths.Javaw) && Directory.Exists(_paths.Client);

    private sealed class WeightedProgress : IProgress<StageProgress>
    {
        private readonly IProgress<StageProgress> _inner;
        private readonly double _offset;
        private readonly double _weight;

        public WeightedProgress(IProgress<StageProgress> inner, double offset, double weight)
        {
            _inner = inner;
            _offset = offset;
            _weight = weight;
        }

        public void Report(StageProgress value)
        {
            var fraction = _offset + _weight * Math.Clamp(value.Fraction, 0, 1);
            _inner.Report(new StageProgress(fraction, value.Message));
        }
    }
}
