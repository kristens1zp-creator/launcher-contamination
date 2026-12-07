using System.Drawing;
using System.IO;
using WinForms = System.Windows.Forms;

namespace MyLauncher.Services;

public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;

    public TrayService(Action open, Action exit)
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => open());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => exit());

        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "Contamination",
            Icon = LoadIcon(),
            ContextMenuStrip = menu,
            Visible = false,
        };

        _notifyIcon.DoubleClick += (_, _) => open();
    }

    public bool Visible
    {
        get => _notifyIcon.Visible;
        set => _notifyIcon.Visible = value;
    }

    public void ShowBalloon(string title, string text)
    {
        if (_notifyIcon.Visible)
        {
            _notifyIcon.ShowBalloonTip(3000, title, text, WinForms.ToolTipIcon.Info);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }

    private static Icon LoadIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
            {
                return Icon.ExtractAssociatedIcon(exe) ?? SystemIcons.Application;
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
        }

        return SystemIcons.Application;
    }
}
