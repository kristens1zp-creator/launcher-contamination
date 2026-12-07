using System.Windows;

namespace MyLauncher.Core;

/// <summary>IProgress, который гарантированно выполняет обработчик в UI-потоке.</summary>
public sealed class DispatcherProgress : IProgress<StageProgress>
{
    private readonly Action<StageProgress> _handler;

    public DispatcherProgress(Action<StageProgress> handler)
    {
        _handler = handler;
    }

    public void Report(StageProgress value)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            _handler(value);
            return;
        }

        dispatcher.BeginInvoke(new Action(() => _handler(value)));
    }
}
