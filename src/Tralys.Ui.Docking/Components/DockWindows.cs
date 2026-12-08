using System.Numerics;

namespace Tralys.Ui.Docking;

/// <summary>What a <see cref="Dock"/> asks of the app to tear panels out into windows of their own: where its own
/// window and the pointer are on the desktop, and new windows. Desktop points are in the units the host's windows are
/// placed in.</summary>
[Trusted]
public interface IDockWindowHost
{
    /// <summary>The dock's own window on the desktop.</summary>
    [FramePath]
    Rect MainWindowBounds { get; }

    /// <summary>The dock's view pixels per desktop unit.</summary>
    [FramePath]
    float MainWindowDensity { get; }

    /// <summary>The pointer on the desktop, wherever it is.</summary>
    [FramePath]
    Vector2 CursorPosition { get; }

    /// <summary>Opens a window for <paramref name="window"/> with its top-left at <paramref name="position"/>, and
    /// mounts <paramref name="content"/> in a view of its own there, sharing the dock's thread.</summary>
    IDockWindow Open(FloatingWindow window, Vector2 position, Slot content);
}

/// <summary>A window a panel was torn out into. The host draws the view it mounted the content in, routes the window's
/// input to it and keeps its size in step with the window.</summary>
[Trusted]
public interface IDockWindow
{
    /// <summary>The window's top-left on the desktop.</summary>
    [FramePath]
    Vector2 Position { get; set; }

    /// <summary>The window's size, in its view's units.</summary>
    Vector2 Size { get; }

    /// <summary>The window's view pixels per desktop unit, which differs from
    /// <see cref="IDockWindowHost.MainWindowDensity"/> on a screen of another density; null takes that one.</summary>
    [FramePath]
    float? Density => null;

    void Close();

    /// <summary>Raised when the window closes other than through <see cref="Close"/>, as the user closing it.</summary>
    event Action? Closed;

    /// <summary>Raised after <see cref="Size"/> changes, as the user resizing the window.</summary>
    event Action? Resized
    {
        add { }
        remove { }
    }
}

/// <summary>A floating window torn out of its dock into a window of the host's, whose drags it reports back to the
/// dock in desktop terms.</summary>
[FramePath]
internal sealed class TornOut : IDockDragSink, IDisposable
{
    readonly Held<DockModel> _dock;
    readonly FloatingWindow _window;
    readonly Action _onClosed;
    readonly Action _onResized;
    readonly Slot _content;
    IDockWindow? _host;
    Vector2 _grab;
    bool _disposed;
    internal Host<DockTornOutProps> Host;

    public TornOut(DockModel dock, FloatingWindow window, Vector2 grab)
    {
        _dock = new Held<DockModel>(dock);
        _window = window;
        _grab = grab;
        _content = Slot.Of(this, static (ui, t) => ui.DockTornOut(torn: t));
        _onClosed = DockHandlers.Closing(this);
        _onResized = DockHandlers.Resizing(this);
    }

    internal FloatingWindow Window => _window;

    internal DockModel? Dock => _dock.Item;

    UiView? View => Host.View;

    internal void Open(IDockWindowHost host, Vector2 position)
    {
        var opened = host.Open(_window, position, _content);
        _host = opened;
        TakeSize(opened);
        opened.Closed += _onClosed;
        opened.Resized += _onResized;
    }

    internal void Closed()
    {
        if (!_disposed)
            Dock?.TornOutClosed(_window);
    }

    internal void Resized()
    {
        if (_disposed || _host is not { } host)
            return;
        TakeSize(host);
        Dock?.RaiseResize();
    }

    void TakeSize(IDockWindow host)
    {
        var size = host.Size;
        _window.Width = size.X;
        _window.Height = size.Y;
    }

    public void MoveTo(Vector2 cursor, float density)
    {
        if (_host is not { } host)
            return;
        var toDesktop = (View?.Scale ?? 1f) / (host.Density ?? density);
        host.Position = cursor - _grab * toDesktop;
    }

    void IDockDragSink.DragStarted(bool byTitle, DockElement element, Vector2 point, Vector2 grab)
    {
        if (byTitle)
            _grab = grab;
        Dock?.CrossStarted(this);
    }

    void IDockDragSink.DragMoved(bool byTitle, Vector2 point, bool overStrip, Node? carried) =>
        Dock?.CrossMoved(this, byTitle, overStrip);

    void IDockDragSink.Dropped(bool byTitle, DockElement element, Vector2 point) =>
        Dock?.CrossDropped(this, byTitle, element);

    void IDockDragSink.DragEnded() => Dock?.CrossEnded(this);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_host is { } host)
        {
            host.Closed -= _onClosed;
            host.Resized -= _onResized;
            host.Close();
        }
    }
}

internal readonly record struct DockTornOutProps
{
    public TornOut? Torn { get; init; }
}

/// <summary>The panel of a window torn out of a dock, filling the window.</summary>
internal sealed class DockTornOut : Component<DockTornOutProps>
{
    protected override void Render(Ui ui, in DockTornOutProps p)
    {
        if (p.Torn is not { } torn || torn.Dock is not { } dock)
            return;
        torn.Host = ui.Self(p);
        ui.Provide(Dock.Context, new DockContext(dock, torn, dock.Host.Props.Content));
        ui.DockFloat(window: torn.Window, hostedAlone: true);
    }
}
