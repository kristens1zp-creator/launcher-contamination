using System.Diagnostics;
using System.Globalization;
using System.IO;
using MyLauncher.Core;
using MyLauncher.Models;

namespace MyLauncher.Services;

public sealed class GameLauncher
{
    public Process Start(string nickname, int ramGb, Manifest manifest)
    {
        if (!File.Exists(AppPaths.Javaw))
        {
            throw new LauncherException("Не найдена Java: " + AppPaths.Javaw);
        }

        var clientDirectory = AppPaths.Client;
        if (!Directory.Exists(clientDirectory))
        {
            throw new LauncherException("Не найдена папка клиента: " + clientDirectory);
        }

        var arguments = BuildArguments(nickname, ramGb, manifest, clientDirectory);

        var startInfo = new ProcessStartInfo
        {
            FileName = AppPaths.Javaw,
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
        var jars = new List<string>();

        var librariesDirectory = Path.Combine(clientDirectory, "libraries");
        if (Directory.Exists(librariesDirectory))
        {
            jars.AddRange(Directory
                .EnumerateFiles(librariesDirectory, "*.jar", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
        }

        var mainJar = FindMainJar(clientDirectory);
        if (mainJar is null)
        {
            throw new LauncherException(
                "Не найден главный .jar клиента в папке " + Path.Combine(clientDirectory, "versions"));
        }

        jars.Add(mainJar);
        return string.Join(';', jars);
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
