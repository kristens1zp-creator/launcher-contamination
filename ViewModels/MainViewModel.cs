using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using MyLauncher.Core;
using MyLauncher.Models;
using MyLauncher.Services;

namespace MyLauncher.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private static readonly Regex NicknamePattern = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);

    private readonly Settings _settings;

    private CancellationTokenSource? _prepareCts;
    private Task? _prepareTask;
    private Process? _gameProcess;

    private GamePaths _paths;
    private LaunchPipeline _pipeline;

    private LauncherPage _page = LauncherPage.Play;
    private AfterLaunchAction _afterLaunch;

    private string _nickname;
    private string _nicknameError = string.Empty;
    private double _ramGb;
    private double _progressValue;
    private string _statusText = "Подготовка…";
    private string _errorText = string.Empty;
    private string _warningText = string.Empty;
    private bool _isBusy = true;
    private bool _isReady;

    private string? _pendingInstallDir;
    private string _pendingInstallInfo = string.Empty;
    private string _installDirError = string.Empty;
    private string _installDirWarning = string.Empty;
    private bool _persistResolvedInstallDir;

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        var initialInstallDir = ResolveInitialInstallDir();
        _nickname = _settings.Nickname.Trim();
        _ramGb = _settings.RamGb;
        _afterLaunch = _settings.AfterLaunch;

        _paths = new GamePaths(initialInstallDir);
        _pipeline = new LaunchPipeline(_paths);

        if (_persistResolvedInstallDir)
        {
            SaveSettings();
        }

        PlayCommand = new AsyncRelayCommand(PlayAsync, () => CanPlay);
        RetryCommand = new AsyncRelayCommand(PrepareAsync, () => !IsBusy);
        ConfirmInstallDirCommand = new AsyncRelayCommand(
            ConfirmInstallDirAsync,
            () => HasPendingInstallDir && !IsBusy);
        CancelInstallDirCommand = new AsyncRelayCommand(CancelPendingInstallDirAsync);
        OpenInstallDirCommand = new AsyncRelayCommand(OpenInstallDirAsync);
        ResetInstallDirCommand = new AsyncRelayCommand(
            () =>
            {
                ResetInstallDir();
                return Task.CompletedTask;
            },
            () => CanChangeInstallDir);
        CreateShortcutCommand = new AsyncRelayCommand(CreateShortcutAsync, () => !IsBusy);

        ValidateNickname();
        _prepareTask = PrepareAsync();
    }

    public event EventHandler? HideRequested;

    public event EventHandler? GameExited;

    public AsyncRelayCommand PlayCommand { get; }

    public AsyncRelayCommand RetryCommand { get; }

    public AsyncRelayCommand ConfirmInstallDirCommand { get; }

    public AsyncRelayCommand CancelInstallDirCommand { get; }

    public AsyncRelayCommand OpenInstallDirCommand { get; }

    public AsyncRelayCommand ResetInstallDirCommand { get; }

    public AsyncRelayCommand CreateShortcutCommand { get; }

    public string Nickname
    {
        get => _nickname;
        set
        {
            var next = (value ?? string.Empty).Trim();
            if (next == _nickname)
            {
                return;
            }

            _nickname = next;
            OnPropertyChanged();
            ValidateNickname();
            SaveSettings();
            RefreshState();
        }
    }

    public string NicknameError
    {
        get => _nicknameError;
        private set
        {
            if (SetProperty(ref _nicknameError, value))
            {
                OnPropertyChanged(nameof(HasNicknameError));
            }
        }
    }

    public bool HasNicknameError => NicknameError.Length > 0;

    public double RamGb
    {
        get => _ramGb;
        set
        {
            var next = Math.Clamp(Math.Round(value), AppConfig.MinRamGb, AppConfig.MaxRamGb);
            if (Math.Abs(_ramGb - next) < 0.01)
            {
                return;
            }

            _ramGb = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(RamLabel));
            SaveSettings();
        }
    }

    public string RamLabel => (int)_ramGb + " ГБ";

    public bool IsPlayPage
    {
        get => _page == LauncherPage.Play;
        set
        {
            if (value)
            {
                SetPage(LauncherPage.Play);
            }
        }
    }

    public bool IsSettingsPage
    {
        get => _page == LauncherPage.Settings;
        set
        {
            if (value)
            {
                SetPage(LauncherPage.Settings);
            }
        }
    }

    public bool CloseAfterLaunch
    {
        get => _afterLaunch == AfterLaunchAction.Close;
        set
        {
            if (value)
            {
                SetAfterLaunch(AfterLaunchAction.Close);
            }
        }
    }

    public bool HideAfterLaunch
    {
        get => _afterLaunch == AfterLaunchAction.Tray;
        set
        {
            if (value)
            {
                SetAfterLaunch(AfterLaunchAction.Tray);
            }
        }
    }

    public bool KeepOpenAfterLaunch
    {
        get => _afterLaunch == AfterLaunchAction.None;
        set
        {
            if (value)
            {
                SetAfterLaunch(AfterLaunchAction.None);
            }
        }
    }

    public string InstallDirDisplay => _paths.Root;

    public bool CanChangeInstallDir => !IsBusy;

    public string? PendingInstallDir => _pendingInstallDir;

    public bool HasPendingInstallDir => _pendingInstallDir is not null;

    public string PendingInstallInfo => _pendingInstallInfo;

    public string ConfirmInstallButtonText =>
        _paths.GetInstalledBytes() > 0 ? "ПЕРЕНЕСТИ" : "ПРИМЕНИТЬ";

    public string InstallDirError => _installDirError;

    public bool HasInstallDirError => _installDirError.Length > 0;

    public bool CanCreateShortcut => !IsBusy;

    public double ProgressValue
    {
        get => _progressValue;
        private set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (SetProperty(ref _progressValue, clamped))
            {
                OnPropertyChanged(nameof(ProgressLabel));
            }
        }
    }

    public string ProgressLabel => (int)Math.Round(ProgressValue) + "%";

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(ShowRetry));
                RetryCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasError => ErrorText.Length > 0;

    public bool ShowRetry => HasError && !IsBusy;

    public string WarningText
    {
        get => _warningText;
        private set
        {
            if (SetProperty(ref _warningText, value))
            {
                OnPropertyChanged(nameof(HasWarning));
            }
        }
    }

    public bool HasWarning => WarningText.Length > 0;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanChangeInstallDir));
                OnPropertyChanged(nameof(CanCreateShortcut));
                RefreshState();
            }
        }
    }

    public bool IsReady
    {
        get => _isReady;
        private set
        {
            if (SetProperty(ref _isReady, value))
            {
                RefreshState();
            }
        }
    }

    public bool CanPlay => IsReady && !IsBusy && _gameProcess is null && IsNicknameValid;

    public string PlayButtonText
    {
        get
        {
            if (_gameProcess is not null)
            {
                return "ИГРА ЗАПУЩЕНА";
            }

            return IsBusy && IsReady ? "ЗАПУСК…" : "ЗАПУСТИТЬ";
        }
    }

    public string GameDirectory => _paths.Client;

    private bool IsNicknameValid =>
        _nickname.Length is >= AppConfig.MinNicknameLength and <= AppConfig.MaxNicknameLength &&
        NicknamePattern.IsMatch(_nickname);

    public void Shutdown()
    {
        _prepareCts?.Cancel();
    }

    public void RequestInstallDir(string path)
    {
        if (IsBusy)
        {
            return;
        }

        if (InstallPathService.TryValidate(path, _paths, out var normalized, out var error, out var info))
        {
            if (string.Equals(normalized, _paths.Root, StringComparison.OrdinalIgnoreCase))
            {
                ClearPendingInstallDir();
                StatusText = "Папка игры не изменилась";
                return;
            }

            _pendingInstallDir = normalized;
            _pendingInstallInfo = info;
            _installDirError = string.Empty;
        }
        else
        {
            _pendingInstallDir = null;
            _pendingInstallInfo = string.Empty;
            _installDirError = error;
        }

        NotifyInstallDirState();
    }

    public void ResetInstallDir()
    {
        RequestInstallDir(AppPaths.DefaultInstallRoot);
    }

    private async Task PrepareAsync()
    {
        _prepareCts?.Cancel();
        _prepareCts?.Dispose();

        var cts = new CancellationTokenSource();
        _prepareCts = cts;

        IsBusy = true;
        IsReady = false;
        ErrorText = string.Empty;
        WarningText = string.Empty;
        ProgressValue = 0;
        StatusText = "Проверка обновлений…";

        var progress = new DispatcherProgress(UpdateProgress);

        try
        {
            await _pipeline.PrepareAsync(progress, cts.Token);
            ProgressValue = 100;
            IsReady = true;
            WarningText = CombineWarnings(_installDirWarning, _pipeline.Warning);
            StatusText = string.IsNullOrWhiteSpace(_pipeline.Warning)
                ? "Готово к запуску"
                : "Готово (без проверки обновлений)";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            StatusText = "Отменено";
        }
        catch (Exception ex)
        {
            ErrorText = ex is LauncherException ? ex.Message : "Ошибка: " + ex.Message;
            StatusText = "Не удалось подготовить игру";
            ProgressValue = 0;
        }
        finally
        {
            if (ReferenceEquals(_prepareCts, cts))
            {
                IsBusy = false;
            }
        }
    }

    private async Task ConfirmInstallDirAsync()
    {
        if (_pendingInstallDir is null)
        {
            return;
        }

        var target = _pendingInstallDir;
        var source = _paths;

        IsBusy = true;
        ErrorText = string.Empty;
        WarningText = string.Empty;
        _installDirError = string.Empty;
        UnknownifyPending();

        _prepareCts?.Cancel();
        if (_prepareTask is not null)
        {
            try
            {
                await _prepareTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        StatusText = "Перенос папки игры…";
        ProgressValue = 0;

        try
        {
            var progress = new Progress<double>(fraction =>
            {
                ProgressValue = fraction * 100;
                StatusText = "Перенос файлов — " + (int)(fraction * 100) + "%";
            });

            await InstallPathService.MoveAsync(source, target, progress, CancellationToken.None);

            _settings.InstallDir = target;
            _paths = new GamePaths(target);
            SaveSettings();

            _pipeline = new LaunchPipeline(_paths);
            _pendingInstallDir = null;
            _pendingInstallInfo = string.Empty;
            _installDirWarning = string.Empty;

            OnPropertyChanged(nameof(InstallDirDisplay));
            OnPropertyChanged(nameof(GameDirectory));
            NotifyInstallDirState();

            _prepareTask = PrepareAsync();
            await _prepareTask;
        }
        catch (Exception ex)
        {
            ErrorText = ex is LauncherException ? ex.Message : "Не удалось перенести папку: " + ex.Message;
            StatusText = "Ошибка переноса";
            ProgressValue = 0;
            IsBusy = false;
        }
    }

    private Task CancelPendingInstallDirAsync()
    {
        ClearPendingInstallDir();
        return Task.CompletedTask;
    }

    private async Task OpenInstallDirAsync()
    {
        try
        {
            _paths.EnsureRoot();
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + _paths.Root + "\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ErrorText = "Не удалось открыть папку: " + ex.Message;
        }

        await Task.CompletedTask;
    }

    private async Task CreateShortcutAsync()
    {
        try
        {
            var path = ShortcutService.CreateDesktopShortcut();
            StatusText = "Ярлык создан: " + path;
            WarningText = _installDirWarning;
        }
        catch (Exception ex)
        {
            ErrorText = "Не удалось создать ярлык: " + ex.Message;
        }

        await Task.CompletedTask;
    }

    private async Task PlayAsync()
    {
        if (!CanPlay)
        {
            return;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        WarningText = _installDirWarning;
        ProgressValue = 15;
        StatusText = "Запуск игры…";

        try
        {
            var progress = new DispatcherProgress(stage =>
            {
                ProgressValue = 15 + stage.Fraction * 85;
                if (!string.IsNullOrWhiteSpace(stage.Message))
                {
                    StatusText = stage.Message;
                }
            });

            var process = await _pipeline.LaunchAsync(
                _nickname,
                (int)Math.Round(_ramGb),
                progress,
                CancellationToken.None);

            _gameProcess = process;
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                new Action(() => OnGameExited(process)));

            ProgressValue = 100;
            StatusText = "Игра запущена, проверяем процесс…";

            await Task.Delay(2500);

            if (process.HasExited)
            {
                var exitCode = process.ExitCode;
                _gameProcess = null;
                throw new LauncherException(
                    $"Игра завершилась сразу после запуска (код {exitCode}). " +
                    $"Подробности: {Path.Combine(_paths.Client, "logs", "latest.log")}");
            }

            if (_afterLaunch == AfterLaunchAction.Close)
            {
                StatusText = "Игра запущена, лаунчер закроется автоматически…";
                await Task.Delay(400);
                System.Windows.Application.Current.Shutdown();
                return;
            }

            IsBusy = false;
            StatusText = _afterLaunch == AfterLaunchAction.Tray
                ? "Игра запущена. Лаунчер свёрнут в трей"
                : "Игра запущена";

            if (_afterLaunch == AfterLaunchAction.Tray)
            {
                HideRequested?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            _gameProcess = null;
            ErrorText = ex is LauncherException ? ex.Message : "Ошибка запуска: " + ex.Message;
            StatusText = "Не удалось запустить игру";
            ProgressValue = 0;
            IsBusy = false;
        }
    }

    private void OnGameExited(Process process)
    {
        if (!ReferenceEquals(_gameProcess, process))
        {
            return;
        }

        _gameProcess = null;
        IsBusy = false;
        StatusText = "Игра завершена";
        RefreshState();
        GameExited?.Invoke(this, EventArgs.Empty);
    }

    private void SetPage(LauncherPage page)
    {
        if (_page == page)
        {
            return;
        }

        _page = page;
        OnPropertyChanged(nameof(IsPlayPage));
        OnPropertyChanged(nameof(IsSettingsPage));
    }

    private void SetAfterLaunch(AfterLaunchAction action)
    {
        if (_afterLaunch == action)
        {
            return;
        }

        _afterLaunch = action;
        _settings.AfterLaunch = action;
        SaveSettings();
        OnPropertyChanged(nameof(CloseAfterLaunch));
        OnPropertyChanged(nameof(HideAfterLaunch));
        OnPropertyChanged(nameof(KeepOpenAfterLaunch));
    }

    private void ClearPendingInstallDir()
    {
        _pendingInstallDir = null;
        _pendingInstallInfo = string.Empty;
        _installDirError = string.Empty;
        NotifyInstallDirState();
    }

    private void UnknownifyPending()
    {
        _pendingInstallDir = null;
        _pendingInstallInfo = string.Empty;
        NotifyInstallDirState();
    }

    private void NotifyInstallDirState()
    {
        OnPropertyChanged(nameof(PendingInstallDir));
        OnPropertyChanged(nameof(HasPendingInstallDir));
        OnPropertyChanged(nameof(PendingInstallInfo));
        OnPropertyChanged(nameof(ConfirmInstallButtonText));
        OnPropertyChanged(nameof(InstallDirError));
        OnPropertyChanged(nameof(HasInstallDirError));
        ConfirmInstallDirCommand.RaiseCanExecuteChanged();
    }

    private void UpdateProgress(StageProgress stage)
    {
        ProgressValue = stage.Fraction * 100;
        if (!string.IsNullOrWhiteSpace(stage.Message))
        {
            StatusText = stage.Message;
        }
    }

    private void ValidateNickname()
    {
        if (_nickname.Length == 0)
        {
            NicknameError = string.Empty;
            return;
        }

        NicknameError = _nickname.Length switch
        {
            < AppConfig.MinNicknameLength => "Минимум 3 символа.",
            > AppConfig.MaxNicknameLength => "Максимум 16 символов.",
            _ when !NicknamePattern.IsMatch(_nickname) => "Только латиница A–Z, цифры и _.",
            _ => string.Empty,
        };
    }

    private string ResolveInitialInstallDir()
    {
        var configured = (_settings.InstallDir ?? string.Empty).Trim();
        if (configured.Length > 0)
        {
            return configured;
        }

        var defaultRoot = AppPaths.DefaultInstallRoot;
        if (AppPaths.HasInstallation(defaultRoot))
        {
            return defaultRoot;
        }

        // Старые установки хранили игру в %AppData%\.myserver —
        // не заставляем скачивать клиент и Java заново.
        if (AppPaths.HasInstallation(AppPaths.ConfigRoot))
        {
            _settings.InstallDir = AppPaths.ConfigRoot;
            _persistResolvedInstallDir = true;
            return AppPaths.ConfigRoot;
        }

        if (TryPrepareInstallRoot(defaultRoot, out var error))
        {
            return defaultRoot;
        }

        _settings.InstallDir = AppPaths.ConfigRoot;
        _persistResolvedInstallDir = true;
        _installDirWarning =
            "Нет доступа к папке лаунчера, игра будет храниться в %AppData%\\.myserver. " + error;
        return AppPaths.ConfigRoot;
    }

    private static bool TryPrepareInstallRoot(string path, out string error)
    {
        error = string.Empty;

        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string CombineWarnings(params string?[] warnings) =>
        string.Join(" ", warnings.Where(w => !string.IsNullOrWhiteSpace(w)));

    private void SaveSettings()
    {
        try
        {
            _settings.Nickname = _nickname;
            _settings.RamGb = (int)_ramGb;
            _settings.AfterLaunch = _afterLaunch;
            // Пустой install_dir означает «папка рядом с лаунчером»: так portable
            // остаётся portable после переноса папки.
            _settings.InstallDir = AppPaths.IsDefaultInstallRoot(_paths.Root)
                ? string.Empty
                : _paths.Root;
            SettingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Настройки не критичны для запуска игры.
        }
    }

    private void RefreshState()
    {
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(PlayButtonText));
        OnPropertyChanged(nameof(ShowRetry));
        OnPropertyChanged(nameof(CanChangeInstallDir));
        OnPropertyChanged(nameof(CanCreateShortcut));
        PlayCommand.RaiseCanExecuteChanged();
        RetryCommand.RaiseCanExecuteChanged();
        ResetInstallDirCommand.RaiseCanExecuteChanged();
        CreateShortcutCommand.RaiseCanExecuteChanged();
        ConfirmInstallDirCommand.RaiseCanExecuteChanged();
    }

    private enum LauncherPage
    {
        Play,
        Settings,
    }
}
