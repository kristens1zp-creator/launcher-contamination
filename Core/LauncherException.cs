namespace MyLauncher.Core;

/// <summary>Ошибка, которую можно показать пользователю как есть.</summary>
public sealed class LauncherException : Exception
{
    public LauncherException(string message) : base(message)
    {
    }

    public LauncherException(string message, Exception inner) : base(message, inner)
    {
    }
}
