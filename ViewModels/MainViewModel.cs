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

    private readonly LaunchPipeline _pipeline = new();
    private readonly Settings _settings;

    private CancellationTokenSource? _prepareCts;
    private Process? _gameProcess;

    private string _nickname;
    private string _nicknameError = string.Empty;
    private double _ramGb;
    private double _progressValue;
    private string _statusText = "Подготовка…";
    private string _errorText = string.Empty;
    private string _warningText = string.Empty;
    private bool _isBusy = true;
    private bool _isReady;

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        _nickname = _settings.Nickname.Trim();
        _ramGb = _settings.RamGb;

        PlayCommand = new AsyncRelayCommand(PlayAsync, () => CanPlay);
        RetryCommand = new AsyncRelayCommand(PrepareAsync, () => !IsBusy);

        ValidateNickname();
        _ = PrepareAsync();
    }

    public AsyncRelayCommand PlayCommand { get; }

    public AsyncRelayCommand RetryCommand { get; }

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

    public string PlayButtonText => IsBusy && IsReady ? "ЗАПУСК…" : "ИГРАТЬ";

    public string GameDirectory => AppPaths.Client;

    private bool IsNicknameValid =>
        _nickname.Length is >= AppConfig.MinNicknameLength and <= AppConfig.MaxNicknameLength &&
        NicknamePattern.IsMatch(_nickname);

    public void Shutdown()
    {
        _prepareCts?.Cancel();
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
            WarningText = _pipeline.Warning ?? string.Empty;
            StatusText = HasWarning ? "Готово (без проверки обновлений)" : "Готово к запуску";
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

    private async Task PlayAsync()
    {
        if (!CanPlay)
        {
            return;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        WarningText = string.Empty;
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

            _gameProcess = await _pipeline.LaunchAsync(
                _nickname,
                (int)Math.Round(_ramGb),
                progress,
                CancellationToken.None);

            ProgressValue = 100;
            StatusText = "Игра запущена, лаунчер закроется автоматически…";

            await Task.Delay(2500);

            if (_gameProcess.HasExited)
            {
                var exitCode = _gameProcess.ExitCode;
                _gameProcess = null;
                throw new LauncherException(
                    $"Игра завершилась сразу после запуска (код {exitCode}). " +
                    $"Подробности: {Path.Combine(AppPaths.Client, "logs", "latest.log")}");
            }

            Application.Current.Shutdown();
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

    private void SaveSettings()
    {
        try
        {
            _settings.Nickname = _nickname;
            _settings.RamGb = (int)_ramGb;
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
        PlayCommand.RaiseCanExecuteChanged();
        RetryCommand.RaiseCanExecuteChanged();
    }
}
