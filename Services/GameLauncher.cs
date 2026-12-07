using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class GameLauncher
{
    private readonly GamePaths _paths;

    public GameLauncher(GamePaths paths)
    {
        _paths = paths;
    }

    public Process Start(string nickname, int ramGb, Manifest manifest)
    {
        if (!File.Exists(_paths.Javaw))
        {
            throw new LauncherException("Не найдена Java: " + _paths.Javaw);
        }

        var clientDirectory = _paths.Client;
        if (!Directory.Exists(clientDirectory))
        {
            throw new LauncherException("Не найдена папка клиента: " + clientDirectory);
        }

        var arguments = BuildArguments(nickname, ramGb, manifest, clientDirectory);

        var startInfo = new ProcessStartInfo
        {
            FileName = _paths.Javaw,
            WorkingDirectory = clientDirectory,
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            return Process.Start(startInfo) ??
                   throw new LauncherException("Java не вернула процесс.");
        }
        catch (Exception ex) when (ex is not LauncherException)
        {
            throw new LauncherException("Не удалось запустить Java: " + ex.Message, ex);
        }
    }

    /// <summary>Собирает полный список аргументов Java (JVM + game).</summary>
    public static List<string> BuildArguments(
        string nickname,
        int ramGb,
        Manifest manifest,
        string clientDirectory)
    {
        var classpath = BuildClasspath(clientDirectory);
        var nativesDirectory = Path.Combine(clientDirectory, "natives");

        var arguments = new List<string>
        {
            "-Xmx" + ramGb + "G",
            "-Xms1G",
            "-XX:+UseConcMarkSweepGC",
            "-XX:+CMSIncrementalMode",
            "-XX:-UseAdaptiveSizePolicy",
            "-Djava.library.path=" + nativesDirectory,
            "-Dfml.ignoreInvalidMinecraftCertificates=true",
            "-Dfml.ignorePatchDiscrepancies=true",
            "-cp",
            classpath,
            AppConfig.MainClass,
            "--username", nickname,
            "--version", AppConfig.ForgeVersion,
            "--gameDir", clientDirectory,
            "--assetsDir", Path.Combine(clientDirectory, "assets"),
            "--assetIndex", AppConfig.AssetIndex,
            "--uuid", OfflineUuid.FromName(nickname),
            "--accessToken", "0",
            "--userProperties", "{}",
            "--userType", "legacy",
            "--tweakClass", AppConfig.TweakClass,
        };

        if (manifest.HasServer)
        {
            arguments.Add("--server");
            arguments.Add(manifest.ServerIp!.Trim());
            arguments.Add("--port");
            arguments.Add(manifest.EffectiveServerPort.ToString(CultureInfo.InvariantCulture));
        }

        return arguments;
    }

    /// <summary>Все jar из libraries (рекурсивно) + главный jar из versions, через ';'.</summary>
    public static string BuildClasspath(string clientDirectory)
    {
        var librariesDirectory = Path.Combine(clientDirectory, "libraries");
        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddJar(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            var fullPath = Path.GetFullPath(path);
            if (seen.Add(fullPath))
            {
                ordered.Add(fullPath);
            }
        }

        // Порядок из version json: старые Forge-сборки содержат несколько версий
        // библиотек (например Guava 15 и 17), и первая в classpath должна быть нужная.
        foreach (var relative in ReadLibraryOrderFromVersionJson(clientDirectory))
        {
            AddJar(Path.Combine(librariesDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

        if (Directory.Exists(librariesDirectory))
        {
            foreach (var jar in Directory
                         .EnumerateFiles(librariesDirectory, "*.jar", SearchOption.AllDirectories)
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                AddJar(jar);
            }
        }

        var mainJar = FindMainJar(clientDirectory);
        if (mainJar is null)
        {
            throw new LauncherException(
                "Не найден главный .jar клиента в папке " + Path.Combine(clientDirectory, "versions"));
        }

        AddJar(mainJar);
        return string.Join(';', ordered);
    }

    private static List<string> ReadLibraryOrderFromVersionJson(string clientDirectory)
    {
        var result = new List<string>();
        var versionsDirectory = Path.Combine(clientDirectory, "versions");
        if (!Directory.Exists(versionsDirectory))
        {
            return result;
        }

        var jsonFiles = Directory.EnumerateFiles(versionsDirectory, "*.json", SearchOption.AllDirectories).ToList();
        var versionJson = jsonFiles.FirstOrDefault(path =>
                              string.Equals(Path.GetFileNameWithoutExtension(path), AppConfig.ForgeVersion,
                                  StringComparison.OrdinalIgnoreCase))
                          ?? jsonFiles.OrderByDescending(path => new FileInfo(path).Length).FirstOrDefault();

        if (versionJson is null)
        {
            return result;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(versionJson));
        }
        catch (JsonException)
        {
            return result;
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("libraries", out var libraries) ||
                libraries.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var library in libraries.EnumerateArray())
            {
                if (!library.TryGetProperty("name", out var nameElement))
                {
                    continue;
                }

                var relativePath = MavenCoordinateToPath(nameElement.GetString());
                if (relativePath is not null)
                {
                    result.Add(relativePath);
                }
            }
        }

        return result;
    }

    private static string? MavenCoordinateToPath(string? coordinate)
    {
        if (string.IsNullOrWhiteSpace(coordinate))
        {
            return null;
        }

        var parts = coordinate.Split(':');
        if (parts.Length < 3)
        {
            return null;
        }

        var group = parts[0];
        var artifact = parts[1];
        var version = parts[2];
        var classifier = parts.Length >= 4 && parts[3].Length > 0 ? parts[3] : null;

        var fileName = classifier is null
            ? $"{artifact}-{version}.jar"
            : $"{artifact}-{version}-{classifier}.jar";

        return $"{group.Replace('.', '/')}/{artifact}/{version}/{fileName}";
    }

    private static string? FindMainJar(string clientDirectory)
    {
        var versionsDirectory = Path.Combine(clientDirectory, "versions");
        if (!Directory.Exists(versionsDirectory))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(versionsDirectory, "*.jar", SearchOption.AllDirectories)
            .OrderByDescending(path =>
                string.Equals(Path.GetFileName(path), AppConfig.ForgeVersion + ".jar",
                    StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(path => new FileInfo(path).Length)
            .FirstOrDefault();
    }
}
