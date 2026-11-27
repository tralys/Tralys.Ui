namespace Tralys.Ui;

/// <summary>Where a node sits in its parent. On a component's root node it belongs to the component's caller.</summary>
[FramePath]
[Compared("LaysOutLike", "PaintsLike")]
public readonly partial record struct Placement
{
    [Reads("LaysOutLike")]
    public float Grow { get; init; }

    /// <summary>How much it gives up when its line overflows; null is 1.</summary>
    [Reads("LaysOutLike")]
    public float? Shrink { get; init; }

    [Reads("LaysOutLike")]
    public Length Basis { get; init; }

    [Reads("LaysOutLike")]
    public AlignSelf AlignSelf { get; init; }

    [Reads("LaysOutLike")]
    public AlignSelf JustifySelf { get; init; }

    [Reads("LaysOutLike")]
    public Thickness Margin { get; init; }

    [Reads("LaysOutLike")]
    public Position Position { get; init; }

    [Reads("LaysOutLike")]
    public Length Left { get; init; }

    [Reads("LaysOutLike")]
    public Length Top { get; init; }

    [Reads("LaysOutLike")]
    public Length Right { get; init; }

    [Reads("LaysOutLike")]
    public Length Bottom { get; init; }

    [Reads("PaintsLike")]
    public int ZIndex { get; init; }

    /// <summary>The grid column, from 1; 0 places it automatically.</summary>
    [Reads("LaysOutLike")]
    public int Column { get; init; }

    /// <summary>The grid row, from 1; 0 places it automatically.</summary>
    [Reads("LaysOutLike")]
    public int Row { get; init; }

    /// <summary>How many grid columns it spans; 0 is 1.</summary>
    [Reads("LaysOutLike")]
    public int ColumnSpan { get; init; }

    /// <summary>How many grid rows it spans; 0 is 1.</summary>
    [Reads("LaysOutLike")]
    public int RowSpan { get; init; }

    /// <summary>Keeps its layout space, drawing and hitting nothing.</summary>
    [Reads("PaintsLike")]
    public bool Hidden { get; init; }

    /// <summary>Takes no layout space, and draws and hits nothing.</summary>
    [Reads("LaysOutLike", "PaintsLike")]
    public bool Collapsed { get; init; }

    [Reads]
    public string? Id { get; init; }
}
