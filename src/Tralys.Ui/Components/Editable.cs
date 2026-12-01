using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct EditableProps
{
    public TextValue Value { get; init; }

    /// <summary>Reports the edit as it commits: on Enter, or as the focus leaves the input, when it changed.</summary>
    public Callback<string> OnValueChange { get; init; }

    public TextValue Placeholder { get; init; }

    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The most UTF-16 units the edit may hold; 0 for no limit.</summary>
    public int MaxLength { get; init; }

    /// <summary>Outlines the input in the danger colour while editing.</summary>
    public bool Invalid { get; init; }

    /// <summary>Whether the input shows; null leaves it to the editable, starting at <see cref="DefaultEditing"/>.</summary>
    public bool? Editing { get; init; }

    public bool DefaultEditing { get; init; }

    public Callback<bool> OnEditingChange { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>Text that turns into an <see cref="Input"/> in its place when clicked, or on Enter or F2 while focused.
/// Typing makes no string: Enter, or the focus leaving the input, reports the edit through
/// <see cref="EditableProps.OnValueChange"/> once, when it changed, and ends editing; Escape drops it, and so does
/// disabling it. An <see cref="EditableProps.Editing"/> held true goes on editing from its value. It shows
/// <see cref="EditableProps.Value"/>, so a source that normalises or refuses an edit shows what it kept.</summary>
public sealed class Editable : Component<EditableProps>
{
    protected override void Render(Ui ui, in EditableProps p)
    {
        var t = ui.Theme;
        var size = p.Size ?? ComponentSize.Md;
        var m = t.Metrics(size);
        var model = ui.Model<EditableModel>();
        model.Bind(ui.Self(p), ui.State(p.DefaultEditing), ui.State(false), ui.Ref(), ui.Ref());
        var disabled = ui.IsDisabled;
        var editing = model.IsEditing && !disabled;
        var open = model.IsOpen;
        if (!open)
            model.Draft.Set(p.Value.Span);
        var within = ui.IsFocused || ui.IsFocusWithin;
        ui.Effect(
            model,
            disabled,
            static (m, disabled, _) =>
            {
                if (disabled)
                    m.Shut();
            }
        );
        ui.Effect(model, editing, static (m, editing, _) => m.Opened(editing));
        ui.Effect(
            model,
            editing && !open,
            static (m, ended, _) =>
            {
                if (ended)
                    m.Resume();
            }
        );
        ui.Effect(model, within, static (m, within, _) => m.FocusWithin(within));

        var hovered = ui.IsHovered && !editing && !disabled;
        var focused = ui.IsFocusVisible && !editing;
        var shown = !p.Value.Span.IsEmpty;
        using (
            ui.Box(
                width: p.Width,
                cursor: disabled ? null : Cursors.IBeam,
                focusable: true,
                onClick: editing ? default : model.Begin,
                onKeyDown: model.Keys,
                nodeRef: model.Root
            )
        )
        {
            using (
                ui.Box(
                    align: Align.Center,
                    grow: 1f,
                    minHeight: m.Height,
                    padding: ButtonParts.Inside(m.FieldPaddingX, 1f),
                    background: hovered ? t.Color(ColorToken.StateHover) : default(Paint),
                    border: new Border(
                        1f,
                        focused ? t.Color(ColorToken.BorderFocus) : default(Paint)
                    ),
                    radius: t.Radius(RadiusToken.Md),
                    hidden: editing
                )
            )
                ui.Text(
                    shown ? p.Value : p.Placeholder,
                    color: t.Color(
                        disabled ? ColorToken.FgDisabled
                        : !shown ? ColorToken.FgPlaceholder
                        : hovered ? ColorToken.FgStrong
                        : ColorToken.FgMuted
                    ),
                    fontSize: m.FontSize,
                    fontWeight: t.Weight(WeightToken.Interface),
                    trimming: TextTrimming.CharacterEllipsis,
                    shrink: 1f
                );
            if (editing)
                ui.Input(
                    text: model.Draft,
                    placeholder: p.Placeholder,
                    maxLength: p.MaxLength,
                    invalid: p.Invalid,
                    size: size,
                    nodeRef: model.Text,
                    position: Position.Absolute,
                    left: 0f,
                    top: 0f,
                    right: 0f,
                    bottom: 0f
                );
        }
    }
}

[FramePath]
internal sealed class EditableModel : UiModel<EditableModel.Values>
{
    internal readonly ObservableText Draft = new(pooled: true);

    internal Callback Begin => Callback.Of(this, static m => m.Start());

    internal Handler<KeyEvent> Keys =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.KeyDown(ref e));

    internal NodeRef Root => Data.Root;

    internal NodeRef Text => Data.Text;

    internal bool IsEditing => Props.Editing ?? Data.Own.Peek;

    internal bool IsOpen => Data.Open.Value;

    ref readonly EditableProps Props => ref Data.Host.Props;

    internal void Bind(
        Host<EditableProps> host,
        State<bool> own,
        State<bool> open,
        NodeRef root,
        NodeRef text
    )
    {
        ref var d = ref Data;
        d.Host = host;
        d.Own = own;
        d.Open = open;
        d.Root = root;
        d.Text = text;
    }

    void Start()
    {
        if (!IsEditing)
            Set(true);
    }

    void KeyDown(ref KeyEvent e)
    {
        if (e.Modifiers != ModifierKeys.None)
            return;
        if (Data.Open.Peek)
        {
            if (e.Key is not (Key.Enter or Key.Escape))
                return;
            End(keep: e.Key == Key.Enter, refocus: true);
            e.StopPropagation();
        }
        else if (e.Key is Key.Enter or Key.F2)
            Start();
        else
            return;
        e.PreventDefault();
    }

    internal void Opened(bool editing)
    {
        Data.Open.Value = editing;
        if (editing)
            Data.Text.Focus();
    }

    internal void Resume()
    {
        ref var d = ref Data;
        if (d.Open.Peek)
            return;
        d.Open.Value = true;
        if (d.Within)
            d.Text.Focus();
    }

    internal void Shut() => End(keep: false, refocus: false);

    internal void FocusWithin(bool within)
    {
        ref var d = ref Data;
        var left = d.Within && !within;
        d.Within = within;
        if (left)
            End(keep: true, refocus: false);
    }

    void End(bool keep, bool refocus)
    {
        ref var d = ref Data;
        if (!d.Open.Peek)
            return;
        d.Open.Value = false;
        Set(false);
        if (keep && !Draft.Span.SequenceEqual(Props.Value.Span))
            Props.OnValueChange.Invoke(Draft.ToString());
        if (refocus)
            d.Root.Focus();
    }

    void Set(bool editing)
    {
        if (Props.Editing is null)
            Data.Own.Value = editing;
        Props.OnEditingChange.Invoke(editing);
    }

    protected override void Reset() => Draft.Release();

    internal struct Values
    {
        public Host<EditableProps> Host;
        public State<bool> Own;
        public State<bool> Open;
        public NodeRef Root;
        public NodeRef Text;
        public bool Within;
    }
}
