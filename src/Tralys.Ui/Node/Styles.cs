using System.Numerics;
using Tralys.Ui.Fonts;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui;

[Flags]
internal enum Dirty : ushort
{
    None = 0,
    Measure = 1,
    Layout = 2,
    Paint = 4,
    Composite = 8,
    Children = 16,
    Env = 32,
}

[FramePath]
[Compared]
internal partial record struct LayoutStyle
{
    public Direction Direction;
    public FlexWrap Wrap;
    public Align Align;
    public Justify Justify;
    public AlignContent AlignContent;
    public float RowGap;
    public float ColumnGap;
    public Thickness Padding;
    public Thickness Border;
    public Overflow Overflow;
    public ScrollGutter Gutter;
    public byte QuarterTurns;
    public Length Width;
    public Length Height;
    public Length MinWidth;
    public Length MinHeight;
    public Length MaxWidth;
    public Length MaxHeight;
    public float AspectRatio;
    public Size IntrinsicSize;
}

[FramePath]
[Compared("DrawsLike", "CompositesLike", "CompositesLikeAtAnyOpacity")]
internal partial record struct VisualStyle
{
    [Reads("DrawsLike")]
    public Paint Background;

    [Reads("DrawsLike")]
    public Paint BorderPaint;

    [Reads("DrawsLike", "CompositesLike", "CompositesLikeAtAnyOpacity")]
    public CornerRadius Radius;

    [Reads("DrawsLike")]
    public BoxShadow Shadow;

    [Reads("CompositesLike", "CompositesLikeAtAnyOpacity")]
    public Paint Mask;

    [Reads("CompositesLike")]
    public float? Opacity;

    [Reads("CompositesLike", "CompositesLikeAtAnyOpacity")]
    public Transform Transform;

    [Reads("CompositesLike", "CompositesLikeAtAnyOpacity")]
    public Vector2? TransformOrigin;
}

[FramePath]
[Compared("StylesLike")]
internal partial record struct InheritStyle
{
    [Reads("StylesLike")]
    public Paint Color;

    [Reads("StylesLike")]
    public string? FontFamily;

    [Reads("StylesLike")]
    public float FontSize;

    [Reads("StylesLike")]
    public FontWeight FontWeight;

    [Reads("StylesLike")]
    public FontStyle? FontStyle;

    [Reads("StylesLike")]
    public float LineHeight;

    [Reads("StylesLike")]
    public float? LetterSpacing;

    [Reads("StylesLike")]
    public bool? TabularDigits;

    [Reads("StylesLike")]
    public TextAlign TextAlign;

    [Reads("StylesLike")]
    public TextVariant? TextVariant;

    [Reads("StylesLike")]
    public PointerEvents PointerEvents;

    [Reads]
    public bool Disabled;

    [Reads("StylesLike")]
    public Theme? Theme;

    [Reads("StylesLike")]
    public Density? Density;

    [Reads]
    public InputStates ForceStates;

    [Reads]
    public Type? ForceStatesOn;

    public readonly InputStates ForcedInside =>
        ForceStatesOn is null ? ForceStates : InputStates.None;
}

[FramePath]
[Compared]
internal partial record struct InteractionProps
{
    public Callback OnClick;
    public PressMode PressMode;
    public PressKeys PressKeys;
    public Handler<PointerEvent> OnPreviewPointerDown;
    public Handler<PointerEvent> OnPointerDown;
    public Handler<PointerEvent> OnPointerMove;
    public Handler<PointerEvent> OnPointerUp;
    public Handler<PointerEvent> OnPointerCancel;
    public Callback<bool> OnHoverChange;
    public Handler<WheelEvent> OnWheel;
    public Handler<KeyEvent> OnKeyDown;
    public Handler<KeyEvent> OnKeyUp;
    public Callback<FocusChange> OnFocusChange;
    public bool? Focusable;
    public Cursor? Cursor;
    public bool Modal;
    public bool ContainsLayers;
    public Callback OnDoubleClick;
    public Callback OnLongPress;
    public Handler<PointerEvent> OnContextMenu;
    public Handler<DragEvent> OnDrag;
    public Handler<GamepadEvent> OnGamepad;
    public int TabIndex;
    public bool AutoFocus;
    public Navigation TabNavigation;
    public Navigation ArrowNavigation;
    public UiAction Action;
    public bool ExcludeSystemGestures;
    public object? DragData;
    public DragEffect DragEffects;
    public Slot DragPreview;
    public Callback<DragEffect> OnDragEnd;
    public Handler<DropEvent> OnDragOver;
    public Callback OnDragLeave;
    public Handler<DropEvent> OnDrop;

    public readonly bool IsEmpty =>
        !HandlesPointer
        && OnKeyDown.IsEmpty
        && OnKeyUp.IsEmpty
        && OnFocusChange.IsEmpty
        && Focusable is null
        && Cursor is null
        && !Modal
        && !ContainsLayers
        && PressMode == default
        && PressKeys == default
        && OnGamepad.IsEmpty
        && TabIndex == 0
        && !AutoFocus
        && TabNavigation == default
        && ArrowNavigation == default
        && Action.Name is null
        && !ExcludeSystemGestures
        && DragEffects == default
        && DragPreview.IsEmpty
        && OnDragEnd.IsEmpty
        && OnDragLeave.IsEmpty;

    public readonly bool IsPressable =>
        !OnClick.IsEmpty || !OnDoubleClick.IsEmpty || !OnLongPress.IsEmpty;

    public readonly bool EnterPresses => IsPressable && PressKeys == PressKeys.EnterAndSpace;

    public readonly bool SpacePresses => IsPressable && PressKeys != PressKeys.None;

    public readonly bool HandlesPointer =>
        IsPressable
        || !OnPreviewPointerDown.IsEmpty
        || !OnPointerDown.IsEmpty
        || !OnPointerMove.IsEmpty
        || !OnPointerUp.IsEmpty
        || !OnPointerCancel.IsEmpty
        || !OnHoverChange.IsEmpty
        || !OnWheel.IsEmpty
        || !OnContextMenu.IsEmpty
        || !OnDrag.IsEmpty
        || DragData is not null
        || !OnDragOver.IsEmpty
        || !OnDrop.IsEmpty;

    public readonly bool Draggable => !OnDrag.IsEmpty || DragData is not null;

    public readonly bool IsFocusable => Focusable ?? IsPressable;

    public readonly NodeInputs Inputs =>
        (OnClick.IsEmpty ? 0 : NodeInputs.Click)
        | (OnDoubleClick.IsEmpty ? 0 : NodeInputs.DoubleClick)
        | (OnLongPress.IsEmpty ? 0 : NodeInputs.LongPress)
        | (OnContextMenu.IsEmpty ? 0 : NodeInputs.ContextMenu)
        | (
            OnPreviewPointerDown.IsEmpty
            && OnPointerDown.IsEmpty
            && OnPointerUp.IsEmpty
            && OnPointerCancel.IsEmpty
                ? 0
                : NodeInputs.Pointer
        )
        | (OnPointerMove.IsEmpty ? 0 : NodeInputs.PointerDrag)
        | (OnHoverChange.IsEmpty ? 0 : NodeInputs.Hover)
        | (OnWheel.IsEmpty ? 0 : NodeInputs.Wheel)
        | (OnKeyDown.IsEmpty && OnKeyUp.IsEmpty ? 0 : NodeInputs.Keys)
        | (Draggable ? NodeInputs.DragSource : 0)
        | (OnDrop.IsEmpty && OnDragOver.IsEmpty ? 0 : NodeInputs.DropTarget)
        | (OnGamepad.IsEmpty ? 0 : NodeInputs.Gamepad);
}

[FramePath]
internal record struct ResolvedStyle
{
    public Theme Theme;
    public Density Density;
    public Paint Color;
    public string FontFamily;
    public float FontSize;
    public FontWeight FontWeight;
    public FontStyle FontStyle;
    public float LineHeight;
    public float LetterSpacing;
    public bool TabularDigits;
    public TextAlign TextAlign;
    public PointerEvents PointerEvents;

    public static ResolvedStyle Root(Theme theme, Density density) =>
        Defaults(theme, density, PointerEvents.Auto, TextAlign.Left);

    public static ResolvedStyle Defaults(
        Theme theme,
        Density density,
        PointerEvents pointer,
        TextAlign align
    ) =>
        new()
        {
            Theme = theme,
            Density = density,
            Color = theme.Color(ColorToken.Fg),
            FontFamily = theme.FontFamily(FontToken.Body),
            FontSize = theme.Dimensions(density).FontSize(Theming.TextVariant.Body),
            FontWeight = theme.Weight(WeightToken.Content),
            FontStyle = Fonts.FontStyle.Normal,
            TextAlign = align,
            PointerEvents = pointer,
        };

    public readonly Fonts.TextStyle TextStyle(
        TextServices text,
        Paint fill,
        float strokeWidth = 0f,
        Paint stroke = default
    ) =>
        new(
            text.Resolve(
                FontFamily,
                FontWeight == 0 ? Fonts.FontWeight.Normal : FontWeight,
                FontStyle
            ),
            FontSize > 0f ? FontSize : 14f,
            fill,
            strokeWidth,
            stroke,
            TabularDigits,
            (int)MathF.Round(LetterSpacing * 1000f)
        );

    public readonly ResolvedStyle Under(in InheritStyle own)
    {
        var next = this;
        if (own.Theme is not null || own.Density is not null)
        {
            var theme = own.Theme ?? Theme;
            var density = own.Density ?? Density;
            if (!ReferenceEquals(theme, Theme) || density != Density)
                next = Defaults(theme, density, PointerEvents, TextAlign);
        }

        if (own.Color.Kind != PaintKind.None)
            next.Color = own.Color;
        if (own.FontFamily is not null)
            next.FontFamily = own.FontFamily;
        if (own.TextVariant is { } variant)
            next.FontSize = next.Theme.Dimensions(next.Density).FontSize(variant);
        if (own.FontSize > 0f)
            next.FontSize = own.FontSize;
        if (own.FontWeight != 0)
            next.FontWeight = own.FontWeight;
        if (own.FontStyle is { } style)
            next.FontStyle = style;
        if (own.LineHeight > 0f)
            next.LineHeight = own.LineHeight;
        if (own.LetterSpacing is { } spacing)
            next.LetterSpacing = spacing;
        if (own.TabularDigits is { } tabular)
            next.TabularDigits = tabular;
        if (own.TextAlign != TextAlign.Inherit)
            next.TextAlign = own.TextAlign;
        if (own.PointerEvents != PointerEvents.Inherit)
            next.PointerEvents = own.PointerEvents;
        return next;
    }
}
