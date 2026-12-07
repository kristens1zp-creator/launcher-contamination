using System.IO;

namespace MyLauncher.Core;

public static class AppConfig
{
    /// <summary>Полный URL манифеста по умолчанию.</summary>
    public const string ManifestUrl =
    "https://github.com/kristens1zp-creator/launcher-contamination/releases/latest/download/manifest.json";

    /// <summary>Переменная окружения, переопределяющая URL манифеста.</summary>
    public const string ManifestUrlEnvVar = "MYLAUNCHER_MANIFEST_URL";

    public const string ForgeVersion = "1.7.10-Forge";
    public const string AssetIndex = "1.7.10";
    public const string MainClass = "net.minecraft.launchwrapper.Launch";
    public const string TweakClass = "cpw.mods.fml.common.launcher.FMLTweaker";

    public const int DefaultServerPort = 25565;
    public const int DefaultRamGb = 3;
    public const int MinRamGb = 1;
    public const int MaxRamGb = 16;
    public const int MinNicknameLength = 3;
    public const int MaxNicknameLength = 16;

    /// <summary>URL манифеста: env-переменная → файл %AppData%\.myserver\manifest.url → константа.</summary>
    public static string ResolveManifestUrl()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(ManifestUrlEnvVar);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment.Trim();
        }

        try
        {
            if (File.Exists(AppPaths.ManifestUrlFile))
            {
                var line = File.ReadLines(AppPaths.ManifestUrlFile)
                    .Select(l => l.Trim())
                    .FirstOrDefault(l => l.Length > 0);

                if (!string.IsNullOrWhiteSpace(line))
                {
                    return line;
                }
            }
        }
        catch (IOException)
        {
            // Некорректный файл не должен мешать запуску — используем константу.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return ManifestUrl;
    }
}
