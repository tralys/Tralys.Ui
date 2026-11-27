namespace Tralys.Ui.Docking;

public sealed class ActiveElementChangedEventArgs(DockElement? newElement) : EventArgs
{
    internal static readonly ActiveElementChangedEventArgs None = new(null);

    public DockElement? NewElement { get; } = newElement;
}

public sealed class FloatingWindowEventArgs(FloatingWindow window) : EventArgs
{
    public FloatingWindow Window { get; } = window;
}
