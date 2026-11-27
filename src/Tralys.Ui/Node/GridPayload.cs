namespace Tralys.Ui;

[FramePath]
[Compared]
internal partial record struct GridStyle
{
    public GridTracks Columns;
    public GridTracks Rows;
    public Align JustifyItems;
    public int FirstColumn;
}

/// <summary>A grid's tracks and item alignment, kept out of the layout style every node carries.</summary>
[FramePath]
internal sealed class GridPayload : NodePayload
{
    static readonly GridStyle None = default;

    public GridStyle Style;

    public static GridPayload Rent() => Pool<GridPayload>.TryRent() ?? new GridPayload();

    public static ref readonly GridStyle Of(Node grid) =>
        ref grid.Payload is GridPayload payload ? ref payload.Style : ref None;

    public bool Write(UiView view, Node node, in GridStyle style)
    {
        if (WriteNudge.Current is not { } nudge)
            return WriteNow(view, node, style);
        var nudged = style;
        nudge.Nudge(node, ref nudged);
        return WriteNow(view, node, nudged);
    }

    bool WriteNow(UiView view, Node node, in GridStyle style)
    {
        if (Style.Same(style))
            return false;
        Style = style;
        view.InvalidateMeasure(node);
        return true;
    }

    public override void Release(UiView view)
    {
        Style = default;
        Pool<GridPayload>.Return(this);
    }
}
