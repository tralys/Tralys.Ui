using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

public static class CommandExtensions
{
    /// <summary>A callback that runs <paramref name="command"/> with <paramref name="parameter"/> while it can run
    /// with it: a class, or a value of at most 8 bytes that holds no references, kept inline. A null command makes an
    /// empty callback.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is a wider value, or one holding
    /// references.</exception>
    [FramePath]
    public static Callback With<T>(this Command<T>? command, T parameter) =>
        command is null ? default : command.With(parameter);
}
