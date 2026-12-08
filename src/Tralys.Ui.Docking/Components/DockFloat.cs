using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Docking;

internal readonly record struct DockFloatProps
{
    public FloatingWindow? Window { get; init; }

    /// <summary>Fills a window of its own: its title drags the window, and the window's frame resizes it.</summary>
    public bool HostedAlone { get; init; }
}

/// <summary>A floating window's panel, raised over the dock on a shadow: a title bar, titled after its active tab, that
/// moves it and closes it, over its tab group, kept inside the dock and resized by its left, right and bottom
/// edges.</summary>
internal sealed class DockFloat : Component<DockFloatProps>
{
    protected override void Render(Ui ui, in DockFloatProps p)
    {
        var c = ui.Use(Dock.Context);
        var t = ui.Theme;
        var f = ui.Model<FloatEntry>();
        ref var d = ref f.Data;
        d.Panel = ui.Ref();
        d.Title = ui.Ref();
        d.Host = ui.Self(p);
        d.Sink = c.Sink;
        d.Dock = c.Dock;
        if (p.Window is not { } window)
            return;

        var tabs = window.Tabs;
        var title = window.ActiveTab?.Title ?? "Floating";
        var band = t.Grip(GripToken.Band);
        if (p.HostedAlone)
        {
            using (Panel(ui, f, p.HostedAlone))
            {
                ui.DockFloatTitle(
                    title: title,
                    onClose: f.Close,
                    onDrag: f.Drag,
                    titleRef: d.Title
                );
                ui.DockTabGroup(tabs: tabs, floating: true, grow: 1f);
            }
            return;
        }

        using (
            ui.Floating(
                bounds: new Rect(
                    window.X,
                    window.Y,
                    window.ClampWidth(window.Width),
                    window.ClampHeight(window.Height)
                ),
                onBoundsChange: f.Bounds,
                resizeEdges: ResizeEdges.Left | ResizeEdges.Right | ResizeEdges.Bottom
            )
        )
        using (Panel(ui, f, p.HostedAlone))
        {
            using (ui.FloatingHandle(onDrag: f.Drag))
                ui.DockFloatTitle(title: title, onClose: f.Close, titleRef: d.Title);
            ui.DockTabGroup(
                tabs: tabs,
                floating: true,
                grow: 1f,
                margin: new Thickness(band, 0f, band, band)
            );
        }
    }

    [FramePath]
    static Scope Panel(
        Ui ui,
        FloatEntry f,
        bool alone,
        UiKey key = default,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        return ui.Box(
            direction: Direction.Column,
            grow: alone ? 0f : 1f,
            background: t.Color(ColorToken.BgRaised),
            border: new Border(1f, t.Color(ColorToken.Border)),
            radius: t.Radius(alone ? RadiusToken.Md : RadiusToken.Lg),
            shadow: alone
                ? default
                : new BoxShadow(0f, 2f, 10f, 0f, t.Color(ColorToken.BgShadow).WithOpacity(0.6f)),
            overflow: Overflow.Clip,
            nodeRef: f.Data.Panel,
            key: key,
            file: file,
            line: line
        );
    }
}

internal readonly record struct DockFloatTitleProps
{
    public TextValue Title { get; init; }

    public Callback OnClose { get; init; }

    public Handler<DragEvent> OnDrag { get; init; }

    public NodeRef TitleRef { get; init; }
}

internal sealed class DockFloatTitle : Component<DockFloatTitleProps>
{
    protected override void Render(Ui ui, in DockFloatTitleProps p)
    {
        var t = ui.Theme;
        using (
            ui.Box(
                align: Align.Center,
                height: 28f,
                background: t.Color(ColorToken.BgRaised),
                onDrag: p.OnDrag,
                nodeRef: p.TitleRef
            )
        )
        {
            ui.Text(
                p.Title,
                color: t.Color(ColorToken.FgStrong),
                fontWeight: t.Weight(WeightToken.Interface),
                variant: TextVariant.Caption,
                grow: 1f,
                margin: new Thickness(10f, 0f, 0f, 0f)
            );
            ui.IconButton(
                icon: IconGlyph.Of(IconRole.X),
                size: ComponentSize.Xs,
                scheme: ColorScheme.Secondary,
                variant: ComponentVariant.Ghost,
                onClick: p.OnClose,
                margin: new Thickness(0f, 0f, 4f, 0f)
            );
        }
    }
}

[FramePath]
internal sealed class FloatEntry : UiModel<FloatEntry.Values>
{
    internal Callback<Rect> Bounds =>
        Callback<Rect>.Of(this, static (f, bounds) => f.Moved(bounds));

    internal Handler<DragEvent> Drag =>
        Handler<DragEvent>.Of(this, static (f, ref e) => f.Dragged(ref e));

    internal Callback Close =>
        Callback.Of(this, static f => f.Data.Host.Props.Window?.RequestClose());

    void Moved(Rect bounds)
    {
        if (Data.Host.Props.Window is not { } window)
            return;
        window.X = bounds.X;
        window.Y = bounds.Y;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        Data.Dock?.RaiseResize();
    }

    void Dragged(ref DragEvent e)
    {
        ref var d = ref Data;
        if (d.Host.Props.Window?.ActiveTab is not { } active)
            return;
        var title = d.Title.Node?.ViewBounds ?? default;
        var point = new Vector2(title.X + e.Position.X, title.Y + e.Position.Y);
        switch (e.Phase)
        {
            case DragPhase.Start:
                var panel = d.Panel.Node?.ViewBounds ?? default;
                d.Dragging = true;
                d.Sink?.DragStarted(
                    true,
                    active,
                    point,
                    point - e.Offset - new Vector2(panel.X, panel.Y)
                );
                break;
            case DragPhase.Move when d.Dragging:
                d.Sink?.DragMoved(true, point, false, d.Host.Node);
                break;
            case DragPhase.End when d.Dragging:
                d.Sink?.Dropped(true, active, point);
                EndDrag();
                break;
            case DragPhase.Cancel:
                EndDrag();
                break;
        }
    }

    // A drop can close this window, and nothing reports the drag's end after this.
    protected override void Reset() => EndDrag();

    void EndDrag()
    {
        if (!Data.Dragging)
            return;

        Data.Dragging = false;
        Data.Sink?.DragEnded();
    }

    internal struct Values
    {
        public NodeRef Panel;
        public NodeRef Title;
        public Host<DockFloatProps> Host;
        public IDockDragSink? Sink;
        public DockModel? Dock;
        public bool Dragging;
    }
}
