using System.IO;
using System.Text.Json;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class ManifestService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly HttpDownloader _downloader;
    private readonly GamePaths _paths;

    public ManifestService(HttpDownloader downloader, GamePaths paths)
    {
        _downloader = downloader;
        _paths = paths;
    }

    public async Task<Manifest> FetchAsync(CancellationToken cancellationToken)
    {
        var url = AppConfig.ResolveManifestUrl();
        string text;

        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                text = await _downloader.GetStringAsync(url, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new LauncherException("Тайм-аут при загрузке manifest.json. Проверьте подключение к интернету.");
            }
        }

        var head = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (head.StartsWith('<'))
        {
            throw new LauncherException(
                $"По адресу {url} находится веб-страница, а не manifest.json. " +
                $"Укажите прямой URL в {AppPaths.ManifestUrlFile} или переменной {AppConfig.ManifestUrlEnvVar}.");
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(text, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new LauncherException($"manifest.json повреждён: {ex.Message}");
        }

        if (manifest is null)
        {
            throw new LauncherException("manifest.json пуст.");
        }

        if (string.IsNullOrWhiteSpace(manifest.ClientVersion))
        {
            throw new LauncherException("В manifest.json отсутствует поле client_version.");
        }

        if (string.IsNullOrWhiteSpace(manifest.ClientUrl))
        {
            throw new LauncherException("В manifest.json отсутствует поле client_url.");
        }

        return manifest;
    }

    public string? ReadLocalVersion()
    {
        try
        {
            if (!File.Exists(_paths.VersionFile))
            {
                return null;
            }

            var version = File.ReadAllText(_paths.VersionFile).Trim();
            return version.Length == 0 ? null : version;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void WriteLocalVersion(string version)
    {
        _paths.EnsureRoot();
        var temp = _paths.VersionFile + ".tmp";
        File.WriteAllText(temp, version.Trim());
        File.Move(temp, _paths.VersionFile, true);
    }
}
