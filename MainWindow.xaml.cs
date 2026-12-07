using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MyLauncher.Services;
using MyLauncher.ViewModels;

namespace MyLauncher;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly TrayService _tray;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _tray = new TrayService(ShowFromTray, () => System.Windows.Application.Current.Shutdown());

        _viewModel.HideRequested += (_, _) => HideToTray();
        _viewModel.GameExited += (_, _) =>
        {
            // Возвращаем окно, если оно было скрыто в трей или свёрнуто.
            if (!IsVisible || WindowState == WindowState.Minimized)
            {
                ShowFromTray();
            }
        };

        Loaded += (_, _) => PlayTab.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TryEnableDarkTitleBar();
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Shutdown();
        _tray.Dispose();
        base.OnClosed(e);
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выберите папку для игры",
            Multiselect = false,
        };

        var current = _viewModel.InstallDirDisplay;
        if (Directory.Exists(current))
        {
            dialog.InitialDirectory = current;
        }

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.RequestInstallDir(dialog.FolderName);
        }
    }

    private void HideToTray()
    {
        _tray.Visible = true;
        ShowInTaskbar = false;
        Hide();
    }

    private void ShowFromTray()
    {
        _tray.Visible = false;
        ShowInTaskbar = true;
        Show();

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
    }

    private void TryEnableDarkTitleBar()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;

            var enabled = 1;
            if (DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
            }

            // Цвет заголовка под фон окна (COLORREF: 0x00BBGGRR).
            var captionColor = 0x000A0E0B;
            DwmSetWindowAttribute(handle, DwmCaptionColor, ref captionColor, sizeof(int));
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmCaptionColor = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
