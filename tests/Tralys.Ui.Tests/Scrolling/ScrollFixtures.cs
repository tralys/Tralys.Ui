using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal sealed class ScrollState
{
    public ScrollHandle Handle;
    public ScrollHandle Follower;
    public ScrollHandle Outer;
    public ScrollHandle Inner;
    public NodeRef Target;
    public readonly List<int> Clicks = [];
}

internal static class ScrollScenes
{
    static readonly Size View = new(200, 200);

    public static UiDriver Pane(ScrollState state, bool withButton = false) =>
        UiDriver.Render(
            ui =>
            {
                state.Handle = ui.ScrollHandle();
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: Overflow.ScrollY,
                        scroll: state.Handle,
                        dragToPan: true,
                        height: 100,
                        background: Color.FromRgb(1, 2, 3),
                        id: "pane"
                    )
                )
                {
                    if (withButton)
                        using (
                            ui.Box(
                                height: 40,
                                shrink: 0,
                                onClick: Callback.Of(state.Clicks, static c => c.Add(0)),
                                id: "button"
                            )
                        ) { }
                    using (ui.Box(height: 600, shrink: 0)) { }
                }
            },
            View
        );

    [FramePath]
    public static void ClickRows(
        Ui ui,
        ScrollState state,
        string[] ids,
        PressMode press = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using var fragment = ui.Fragment(file: file, line: line);
        for (var i = 0; i < ids.Length; i++)
        {
            using (
                ui.Box(
                    height: 50,
                    shrink: 0,
                    onClick: Callback.Of(
                        state.Clicks,
                        new Boxed<int>(i),
                        static (c, b) => c.Add(b.Value)
                    ),
                    pressMode: press,
                    id: ids[i],
                    key: i
                )
            ) { }
        }
    }

    public static string[] Ids(string prefix, int count)
    {
        var ids = new string[count];
        for (var i = 0; i < count; i++)
            ids[i] = prefix + i;
        return ids;
    }
}

/// <summary>A 200 × 100 <see cref="ScrollArea"/> over content of a set size, beside a focusable box.</summary>
internal sealed class AreaFixture
{
    public ScrollHandle Handle;
    public float ContentWidth;
    public float ContentHeight = 1000f;
    public float Width = 200f;
    public ScrollbarVisibility Horizontal;
    public ScrollbarVisibility Vertical;
    public bool DragToPan;
    public Thickness Padding;
    public float Edge;
    public Cursor? Cursor;
    public string? Text;
    public bool WithThumb;
    public bool WithMarks;
    public int Clicks;
    public Vector2 Dragged;
    public List<ScrollChange>? Reports;

    public UiDriver Render(Action<UiContext>? context = null) =>
        UiDriver.Render(
            ui =>
            {
                Handle = ui.ScrollHandle();
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    using (ui.Box(width: 40, height: 20, focusable: true, id: "outside")) { }
                    Area(ui);
                }
            },
            new Size(400, 300),
            context: context
        );

    public readonly NodeRef[] Marks = new NodeRef[MarkIds.Length];

    static readonly string[] MarkIds = ["shown", "below", "above", "tall", "far"];
    static readonly float[] MarkTops = [40f, 200f, 100f, 400f, 1000f];
    static readonly float[] MarkHeights = [20f, 40f, 20f, 300f, 40f];

    public NodeRef Mark(string id)
    {
        var mark = Marks[Array.IndexOf(MarkIds, id)];
        if (mark.IsNone)
            throw new InvalidOperationException($"No mark '{id}' rendered; it needs WithMarks.");
        return mark;
    }

    [FramePath]
    void Area(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using var fragment = ui.Fragment(file: file, line: line);
        using (
            ui.ScrollArea(
                scroll: Handle,
                horizontal: Horizontal,
                vertical: Vertical,
                padding: Padding,
                border: new Border(Edge, Color.FromRgb(1, 2, 3)),
                dragToPan: DragToPan,
                onScrollChange: Reports is null
                    ? default
                    : Callback<ScrollChange>.Of(Reports, static (r, change) => r.Add(change)),
                cursor: Cursor,
                width: Width,
                height: 100,
                id: "area"
            )
        )
        using (
            ui.Box(
                direction: Direction.Column,
                align: Align.Start,
                width: ContentWidth > 0f ? ContentWidth : Length.Auto,
                height: ContentHeight > 0f ? ContentHeight : Length.Auto,
                shrink: 0f,
                id: "content"
            )
        )
        {
            if (Text is { } text)
                ui.Text(text, wrap: true);
            using (
                ui.Box(
                    width: 60,
                    height: 30,
                    onClick: Callback.Of(this, static a => a.Clicks++),
                    id: "button"
                )
            ) { }
            if (WithThumb)
                using (
                    ui.Thumb(
                        onDragDelta: Callback<Vector2>.Of(this, static (a, by) => a.Dragged = by),
                        width: 30,
                        height: 30,
                        id: "thumb"
                    )
                ) { }
            if (WithMarks)
                for (var i = 0; i < MarkIds.Length; i++)
                {
                    Marks[i] = ui.Ref(key: i);
                    using (
                        ui.Box(
                            width: 10,
                            height: MarkHeights[i],
                            position: Position.Absolute,
                            top: MarkTops[i],
                            nodeRef: Marks[i],
                            id: MarkIds[i],
                            key: i
                        )
                    ) { }
                }
        }
    }
}

/// <summary>A board area with a header and a footer following its horizontal scroll.</summary>
internal sealed class FollowFixture
{
    public ScrollHandle Lead;
    public ScrollHandle Header;
    public ScrollHandle Footer;

    public UiDriver Render() =>
        UiDriver.Render(
            ui =>
            {
                Lead = ui.ScrollHandle();
                Header = ui.ScrollHandle();
                Footer = ui.ScrollHandle();
                using (ui.Box(direction: Direction.Column, align: Align.Start))
                {
                    using (
                        ui.ScrollArea(
                            scroll: Header,
                            horizontal: ScrollbarVisibility.Hidden,
                            vertical: ScrollbarVisibility.Disabled,
                            followScroll: Lead,
                            width: 200,
                            height: 20
                        )
                    )
                    using (ui.Box(width: 600, height: 20)) { }
                    using (
                        ui.ScrollArea(
                            scroll: Lead,
                            horizontal: ScrollbarVisibility.Hidden,
                            vertical: ScrollbarVisibility.Disabled,
                            dragToPan: true,
                            width: 200,
                            height: 100
                        )
                    )
                    using (ui.Box(width: 700, height: 100, id: "board")) { }
                    using (
                        ui.ScrollArea(
                            scroll: Footer,
                            horizontal: ScrollbarVisibility.Hidden,
                            vertical: ScrollbarVisibility.Disabled,
                            followScroll: Lead,
                            width: 200,
                            height: 20
                        )
                    )
                    using (ui.Box(width: 800, height: 20)) { }
                }
            },
            new Size(400, 300)
        );
}

/// <summary>A <see cref="PanZoom"/> over content of a set size, with optional parts inside it.</summary>
internal sealed class PanFixture
{
    public const int Cells = 40;

    public readonly List<float> Zooms = [];
    public float? Zoom;
    public Vector2? ZoomAbout;
    public float? DefaultZoom;
    public float? MinZoom;
    public float? MaxZoom;
    public Thickness Margin;
    public float Width = 200f;
    public float Height = 150f;
    public float ContentWidth = 600f;
    public float ContentHeight = 400f;
    public bool Outside;
    public bool WithButton;
    public bool WithMarks;
    public bool WithThumb;
    public bool WithDrag;
    public bool WithFar;
    public bool WithGrid;
    public bool WithHandle;
    public Vector2? StartAt;
    public ScrollHandle Handle;
    public bool WithAround;
    public ScrollHandle Around;
    public bool DragToPan;
    public bool WithInner;
    public ScrollHandle Inner;
    public Picked? Picked;
    public int Clicks;
    public Vector2 Dragged;
    public bool Dropped;

    public UiDriver Render() =>
        UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    using (ui.Box(width: 40, height: 20, focusable: true, id: "outside")) { }
                    if (WithAround)
                    {
                        Around = ui.ScrollHandle();
                        using (
                            ui.ScrollArea(
                                scroll: Around,
                                dragToPan: DragToPan,
                                width: 300,
                                height: 200
                            )
                        )
                        using (ui.Box(direction: Direction.Column, height: 1000))
                            View(ui);
                    }
                    else
                        View(ui);
                }
            },
            new Size(600, 500)
        );

    [FramePath]
    void View(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using var fragment = ui.Fragment(file: file, line: line);
        Handle = WithHandle ? ui.ScrollHandle() : default;
        if (!Handle.IsNone && StartAt is { } at)
        {
            Handle.ScrollTo(at.X, at.Y);
            StartAt = null;
        }
        using (
            ui.PanZoom(
                zoom: Zoom,
                zoomAbout: ZoomAbout,
                defaultZoom: DefaultZoom,
                onZoomChange: Callback<float>.Of(Zooms, static (z, zoom) => z.Add(zoom)),
                minZoom: MinZoom,
                maxZoom: MaxZoom,
                boundaryMargin: Margin,
                scroll: Handle,
                width: Width,
                height: Height,
                id: "pz"
            )
        )
        using (
            ui.Box(align: Align.Start, width: ContentWidth, height: ContentHeight, id: "content")
        )
            Parts(ui);
    }

    [FramePath]
    void Parts(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using var fragment = ui.Fragment(file: file, line: line);
        if (WithButton)
            using (
                ui.Box(
                    width: 40,
                    height: 20,
                    position: Position.Absolute,
                    left: 50,
                    top: 50,
                    onClick: Callback.Of(this, static v => v.Clicks++),
                    id: "button"
                )
            ) { }
        if (WithFar)
        {
            using (
                ui.Box(
                    width: 40,
                    height: 20,
                    position: Position.Absolute,
                    left: 180,
                    top: 60,
                    focusable: true,
                    id: "partial"
                )
            ) { }
            using (
                ui.Box(
                    width: 40,
                    height: 20,
                    position: Position.Absolute,
                    left: 500,
                    top: 300,
                    focusable: true,
                    id: "far"
                )
            ) { }
        }
        if (WithMarks)
        {
            using (
                ui.Box(
                    width: 10,
                    height: 10,
                    position: Position.Absolute,
                    left: 125,
                    top: 95,
                    id: "left"
                )
            ) { }
            using (
                ui.Box(
                    width: 10,
                    height: 10,
                    position: Position.Absolute,
                    left: 165,
                    top: 95,
                    id: "right"
                )
            ) { }
        }
        if (WithThumb)
            using (
                ui.Thumb(
                    onDragDelta: Callback<Vector2>.Of(this, static (v, by) => v.Dragged = by),
                    width: 30,
                    height: 30,
                    position: Position.Absolute,
                    left: 10,
                    top: 10,
                    id: "thumb"
                )
            ) { }
        if (WithDrag)
            using (
                ui.Box(
                    width: 30,
                    height: 30,
                    position: Position.Absolute,
                    left: 150,
                    top: 100,
                    background: Color.FromRgb(1, 2, 3),
                    dragData: this,
                    onDragEnd: Callback<DragEffect>.Of(this, static (v, _) => v.Dropped = true),
                    id: "item"
                )
            ) { }
        if (WithInner)
        {
            Inner = ui.ScrollHandle();
            using (
                ui.ScrollArea(
                    scroll: Inner,
                    horizontal: ScrollbarVisibility.Disabled,
                    width: 100,
                    height: 100
                )
            )
            using (ui.Box(height: 500, id: "list")) { }
        }
        if (Picked is { } picked)
            ui.Combobox(
                items: Fruits.Items,
                itemKey: Fruits.ByName,
                itemText: Fruits.Named,
                value: picked.Value,
                onValueChange: picked.OnValueChange,
                onOpenChange: picked.OnOpenChange,
                width: 200
            );
        if (WithGrid)
            for (var i = 0; i < Cells; i++)
                using (ui.Box(width: 20, height: 20, key: i)) { }
    }

    /// <summary>How far the view's left and top edges sit past the zoomed content's.</summary>
    public Vector2 Offset(UiDriver driver)
    {
        var view = driver.Get("pz").ViewBounds;
        var content = driver.Get("content").ViewBounds;
        return new Vector2(view.X - content.X, view.Y - content.Y);
    }

    /// <summary>The zoom it shows: the zoomed content's width over its own.</summary>
    public float Shown(UiDriver driver)
    {
        if (driver.Get("content").Parent?.Parent is not { } zoomed)
            throw new InvalidOperationException("The content sits in no zoomed layer.");
        return zoomed.ViewBounds.Width / ContentWidth;
    }
}

internal static class Bars
{
    public static int Shown(UiDriver driver) =>
        driver.All<Scrollbar>().Count(bar => !UiDriver.RootOf(bar).Placement.Collapsed);

    public static Node Thumb(UiDriver driver, int bar = 0) =>
        UiDriver.RootOf(driver.All<ScrollbarThumb>()[bar]);

    public static Node Arrow(UiDriver driver, bool forward, int bar = 0) =>
        UiDriver.RootOf(driver.All<ScrollbarArrow>()[bar * 2 + (forward ? 1 : 0)]);

    public static Node Track(UiDriver driver, int bar = 0)
    {
        var arrow = driver.All<ScrollbarArrow>()[bar * 2];
        if (arrow.Parent is not { } around)
            throw new InvalidOperationException("The arrow sits in no bar.");
        var next = false;
        foreach (var child in around.Children)
        {
            if (next)
                return child;
            next = child == arrow;
        }
        throw new InvalidOperationException("No track.");
    }

    public static Node TrackOf(Node thumb)
    {
        if (thumb.Parent?.Parent is not { } track)
            throw new InvalidOperationException("The thumb sits in no track.");
        return track;
    }

    public static Node Page(UiDriver driver, bool forward, int bar = 0)
    {
        Node? last = null;
        var index = 0;
        foreach (var child in Track(driver, bar).Children)
        {
            if (index++ == 0 && !forward)
                return child;
            last = child;
        }
        if (last is null)
            throw new InvalidOperationException("The track holds no page.");
        return last;
    }

    /// <summary>How far down its track the thumb sits, as a share of the room it moves in.</summary>
    public static float Share(UiDriver driver, int bar = 0)
    {
        var thumb = Thumb(driver, bar);
        var track = TrackOf(thumb).ViewBounds;
        var room = track.Height - thumb.ViewBounds.Height;
        return room > 0f ? (thumb.ViewBounds.Y - track.Y) / room : 0f;
    }
}
