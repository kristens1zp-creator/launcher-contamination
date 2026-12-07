using System.IO;
using MyLauncher.Core;

namespace MyLauncher.Services;

public static class ShortcutService
{
    public static string CreateDesktopShortcut()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            throw new LauncherException("Не удалось определить путь к лаунчеру.");
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktop))
        {
            throw new LauncherException("Не найдена папка рабочего стола.");
        }

        var shortcutPath = Path.Combine(desktop, "Contamination.lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new LauncherException("Не удалось создать ярлык: WScript.Shell недоступен.");

        dynamic shell = Activator.CreateInstance(shellType)
                        ?? throw new LauncherException("Не удалось создать ярлык.");

        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = exe;
        shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory;
        shortcut.IconLocation = exe + ",0";
        shortcut.Description = "Contamination";
        shortcut.Save();

        return shortcutPath;
    }
}
