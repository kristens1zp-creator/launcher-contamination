using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using MyLauncher.Core;

namespace MyLauncher.Services;

/// <summary>HTTP-загрузчик с поддержкой редиректов, прогресса и повторов.</summary>
public sealed class HttpDownloader
{
    private const int MaxAttempts = 3;

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
        };

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(20),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MyLauncher/1.0 (+https://github.com)");
        client.DefaultRequestHeaders.Accept.ParseAdd("*/*");
        return client;
    }

    public async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        EnsureValidUrl(url);

        Exception? lastError = null;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = ex;
                if (attempt == MaxAttempts)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
        }

        throw new LauncherException($"Не удалось получить данные по адресу {url}: {lastError?.Message}");
    }

    public async Task DownloadFileAsync(
        string url,
        string destination,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        EnsureValidUrl(url);

        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Exception? lastError = null;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await DownloadOnceAsync(url, destination, progress, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = ex;
                TryDelete(destination);
                if (attempt == MaxAttempts)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken);
            }
        }

        throw new LauncherException($"Не удалось скачать файл {url}: {lastError?.Message}");
    }

    private static async Task DownloadOnceAsync(
        string url,
        string destination,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength;

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(
            destination,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        var buffer = new byte[81920];
        long received = 0;
        var stopwatch = Stopwatch.StartNew();
        long lastReport = 0;
        int read;

        while ((read = await input.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;

            if (stopwatch.ElapsedMilliseconds - lastReport >= 80)
            {
                lastReport = stopwatch.ElapsedMilliseconds;
                progress?.Report(new DownloadProgress(received, total));
            }
        }

        progress?.Report(new DownloadProgress(received, total ?? received));
    }

    private static void EnsureValidUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new LauncherException($"Некорректный URL: {url}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
