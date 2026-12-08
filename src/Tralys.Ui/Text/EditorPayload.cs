using System.Numerics;
using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui;

/// <summary>A selection in an editable text: where it started and where the caret is, in UTF-16 units.</summary>
[FramePath]
public readonly record struct TextSelection(int Anchor, int Caret);

[FramePath]
[Compared("LaysOutLike", "DrawsLike")]
internal partial record struct EditorProps
{
    [Reads]
    public Callback OnEdit;

    [Reads]
    public Callback OnCommit;

    [Reads]
    public Callback OnSubmit;

    [Reads]
    public Callback OnEscape;

    [Reads]
    public Callback<TextSelection> OnSelectionChange;

    [Reads("LaysOutLike", "DrawsLike")]
    public TextInputKind Kind;

    [Reads("LaysOutLike", "DrawsLike")]
    public bool Multiline;

    [Reads("LaysOutLike", "DrawsLike")]
    public bool Wrap;

    [Reads("DrawsLike")]
    public bool ReadOnly;

    [Reads("LaysOutLike", "DrawsLike")]
    public bool Masked;

    [Reads]
    public bool KeepSelectionOnFocus;

    [Reads]
    public int MaxLength;

    [Reads]
    public int MaxBytes;

    [Reads]
    public NodeRef Next;

    [Reads("DrawsLike")]
    public Paint SelectionColor;

    [Reads("DrawsLike")]
    public Paint CaretColor;

    [Reads("DrawsLike")]
    public Paint PlaceholderColor;

    public readonly bool Secret => Masked || Kind == TextInputKind.Password;
}

[FramePath]
internal sealed class EditorPayload : NodePayload, IEditCommandTarget
{
    const int Unsynced = -1;
    static readonly long BlinkTicks = TimeSpan.FromMilliseconds(530).Ticks;

    internal readonly TextEditor Editor = new() { AcceptsLineBreaks = false };
    readonly TextBuffer _display;
    readonly TextBuffer _placeholder;
    readonly TextLayout _layout = new();
    readonly TextLayout _measured = new();
    readonly TextLayout _placeholderLayout = new();
    readonly TextLayout _placeholderMeasured = new();

    internal EditorProps Props;
    internal Node? Node;
    internal UiView? View;
    internal RecordedSpan CaretRecorded;
    internal bool CaretDirty;
    internal bool Reconciling;
    internal bool ByContact;

    bool _written;
    bool _rebound;
    ObservableText? _text;
    int _synced = Unsynced;
    bool _commitPending;

    Paint _textFill;
    Paint _placeholderFill;
    Paint _selectionFill;
    Paint _caretFill;
    TextAlign _align;
    float _lineHeight = float.NaN;

    MaskedDisplay _mask = new();
    DragSelection _drag;
    Rect[] _rects = [];
    int _paintedStart = -1;
    int _paintedEnd = -1;

    float _width = float.NaN;
    float _height;
    float _scrollX;
    float _scrollY;
    float _alignX;
    float _placeholderAlignX;
    bool _reveal = true;
    bool _upstream;
    float _column = float.NaN;

    TimeSpan _blinkStart;
    bool _caretOn = true;

    int _shownCaret;
    int _shownAnchor;

    EditorPayload(TextStyle style)
    {
        _display = new TextBuffer(style);
        _placeholder = new TextBuffer(style);
    }

    UiView Live => View ?? throw Unrented();

    Node Owner => Node ?? throw Unrented();

    static InvalidOperationException Unrented() =>
        new("An editable text's payload is used only while its node holds it.");

    internal Handler<PointerEvent> OnPointerDown =>
        Handler<PointerEvent>.Of(
            this,
            static (EditorPayload p, ref PointerEvent e) => p.PointerDown(ref e)
        );

    internal Handler<PointerEvent> OnPointerMove =>
        Handler<PointerEvent>.Of(
            this,
            static (EditorPayload p, ref PointerEvent e) => p.PointerMove(ref e)
        );

    internal Handler<PointerEvent> OnPointerUp =>
        Handler<PointerEvent>.Of(
            this,
            static (EditorPayload p, ref PointerEvent e) => p.PointerUp(ref e)
        );

    internal Handler<PointerEvent> OnPointerCancel =>
        Handler<PointerEvent>.Of(
            this,
            static (EditorPayload p, ref PointerEvent e) => p.PointerCancel(ref e)
        );

    internal Handler<KeyEvent> OnKeyDown =>
        Handler<KeyEvent>.Of(this, static (EditorPayload p, ref KeyEvent e) => p.KeyDown(ref e));

    internal static EditorPayload Of(UiView view, Node node)
    {
        if (node.Payload is EditorPayload held)
            return held;
        var payload = Rent(view, node);
        node.Payload = payload;
        return payload;
    }

    static EditorPayload Rent(UiView view, Node node)
    {
        var payload =
            Pool<EditorPayload>.TryRent()
            ?? new EditorPayload(
                new TextStyle(
                    view.Context.Text.Resolve(null, FontWeight.Normal, FontStyle.Normal),
                    14f,
                    default
                )
            );
        payload.View = view;
        payload.Node = node;
        return payload;
    }

    public override void Release(UiView view)
    {
        Editor.SetMasked(false);
        Editor.Release();
        Editor.MaxLength = 0;
        Editor.MaxBytes = 0;
        Editor.AcceptsLineBreaks = false;
        _display.Release();
        _placeholder.Release();
        _layout.Release();
        _measured.Release();
        _placeholderLayout.Release();
        _placeholderMeasured.Release();
        Props = default;
        Node = null;
        View = null;
        CaretRecorded.Release();
        CaretDirty = false;
        Reconciling = ByContact = false;
        _written = _rebound = false;
        _text = null;
        _synced = Unsynced;
        _commitPending = false;
        _lineHeight = float.NaN;
        _align = default;
        _mask.Release();
        _drag = default;
        SharedArrays<Rect>.Release(ref _rects);
        _paintedStart = _paintedEnd = -1;
        _width = float.NaN;
        _height = 0f;
        _scrollX = _scrollY = _alignX = _placeholderAlignX = 0f;
        _reveal = true;
        _upstream = false;
        _column = float.NaN;
        _caretOn = true;
        _shownCaret = _shownAnchor = 0;
        Pool<EditorPayload>.Return(this);
    }

    internal ReadOnlySpan<char> Text => Editor.Text;

    internal TextSelection Selection => new(Editor.Anchor, Editor.Caret);

    bool Focused => Node is { } node && (node._states & InputStates.Focused) != 0;

    internal bool Editable => !Props.ReadOnly;

    internal bool CaretOn => _caretOn;

    internal bool CaretShown =>
        Focused && !Props.ReadOnly && !Editor.HasSelection && _caretFill.IsVisible;

    bool SelectionShown => Focused && Editor.HasSelection && _selectionFill.IsVisible;

    internal TextInputKind InputKind => Props.Secret ? TextInputKind.Password : Props.Kind;

    bool LinesMove => Props.Multiline || Props.Wrap;

    bool CanCopy => Editor.HasSelection && !Props.Secret;

    bool CanCut => CanCopy && !Props.ReadOnly;

    bool CanUndo => !Props.ReadOnly && Editor.CanUndo;

    bool CanRedo => !Props.ReadOnly && Editor.CanRedo;

    internal bool Write(
        ObservableText text,
        in EditorProps props,
        ReadOnlySpan<char> placeholder
    ) =>
        WriteNudge.TryNudge(Owner, props, out var nudged)
            ? WriteNow(text, nudged, placeholder)
            : WriteNow(text, props, placeholder);

    bool WriteNow(ObservableText text, in EditorProps props, ReadOnlySpan<char> placeholder)
    {
        var view = Live;
        var node = Owner;
        var changed = false;
        if (_commitPending && !ReferenceEquals(text, _text))
        {
            _commitPending = false;
            view.QueueCommit(Props.OnCommit);
        }
        if (!Props.Same(props))
        {
            var old = Props;
            Props = props;
            changed = true;
            Editor.MaxLength = props.MaxLength;
            Editor.MaxBytes = props.MaxBytes;
            Editor.AcceptsLineBreaks = props.Multiline;
            if (props.Secret != old.Secret || !_written)
                Editor.SetMasked(props.Secret);
            if (props.ReadOnly != old.ReadOnly || props.Secret != old.Secret)
                view.EditStateChanged();
            if (!old.LaysOutLike(props))
            {
                _reveal = true;
                view.InvalidateMeasure(node);
            }
            if (!old.DrawsLike(props))
            {
                Recolor(node);
                view.MarkPaint(node);
                view.MarkCaret(node);
            }
        }

        if (!placeholder.SequenceEqual(_placeholder.Text))
        {
            _placeholder.SetText(placeholder);
            view.InvalidateMeasure(node);
            view.MarkPaint(node);
            changed = true;
        }

        var version = text.Version;
        if (!ReferenceEquals(text, _text))
        {
            var rebound = _written;
            _written = true;
            _text = text;
            _synced = version;
            Editor.SetText(text.Span);
            if (rebound)
            {
                _rebound = true;
                TextChanged();
                view.QueueReconcile(this);
            }
            else
            {
                _shownCaret = Editor.Caret;
                _shownAnchor = Editor.Anchor;
            }
            view.InvalidateMeasure(node);
            view.MarkPaint(node);
            return true;
        }
        if (version != _synced)
        {
            view.QueueReconcile(this);
            changed = true;
        }
        return changed;
    }

    internal void Reconcile()
    {
        Reconciling = false;
        if (Node is not { IsMounted: true } || _text is not { } text)
            return;
        if (_rebound)
        {
            _rebound = false;
            if (text.Caret is { } at)
                PlaceCaret(at);
            ReportSelection();
        }
        if (text.Version == _synced)
            return;
        _synced = text.Version;
        var caret = text.Caret;
        if (!Editor.Replace(text.Span))
        {
            if (caret is { } at)
                PlaceCaret(at);
            return;
        }
        TextChanged();
        ReportSelection();
        _commitPending = true;
        Commit();
        if (caret is { } placed)
            PlaceCaret(placed);
    }

    void Edited()
    {
        TextChanged();
        _commitPending = true;
        if (_text is { } text)
        {
            Live.Write(text, Editor.Text);
            Rewritten(text);
        }
        ReportSelection();
        Props.OnEdit.Invoke();
        if (_text is { } edited)
            Rewritten(edited);
    }

    void Rewritten(ObservableText text)
    {
        var version = text.Version;
        if (version == _synced)
            return;
        _synced = version;
        var caret = text.Caret;
        if (Editor.Amend(text.Span))
        {
            TextChanged();
            ReportSelection();
        }
        if (caret is { } at)
            PlaceCaret(at);
    }

    void TextChanged()
    {
        _upstream = false;
        _column = float.NaN;
        var view = Live;
        view.EditStateChanged();
        _reveal = true;
        RestartBlink();
        if (Node is { IsMounted: true } node)
        {
            view.InvalidateMeasure(node);
            view.MarkPaint(node);
            view.MarkCaret(node);
        }
    }

    void Moved(bool keepColumn = false)
    {
        var view = Live;
        view.EditStateChanged();
        if (!keepColumn)
            _column = float.NaN;
        _reveal = true;
        RestartBlink();
        if (Node is { IsMounted: true } node)
        {
            view.MarkCaret(node);
            var selectionStale = SelectionShown
                ? _paintedStart != Editor.SelectionStart || _paintedEnd != Editor.SelectionEnd
                : _paintedStart >= 0;
            if (selectionStale)
                view.MarkPaint(node);
            if (!float.IsNaN(_width) && LaidOut())
                Scroll();
        }
        ReportSelection();
    }

    void ReportSelection()
    {
        if (Editor.Caret == _shownCaret && Editor.Anchor == _shownAnchor)
            return;
        _shownCaret = Editor.Caret;
        _shownAnchor = Editor.Anchor;
        Props.OnSelectionChange.Invoke(new TextSelection(_shownAnchor, _shownCaret));
    }

    internal void Commit()
    {
        if (!_commitPending)
            return;
        _commitPending = false;
        Props.OnCommit.Invoke();
    }

    void RestartBlink()
    {
        var view = Live;
        _blinkStart = view.Context.Now;
        if (_caretOn)
            return;
        _caretOn = true;
        if (Node is { IsMounted: true } node)
            view.MarkCaret(node);
    }

    internal void Blink(TimeSpan now)
    {
        if (!CaretShown || Node is not { } node)
            return;
        var on = ((now - _blinkStart).Ticks / BlinkTicks & 1) == 0;
        if (on == _caretOn)
            return;
        _caretOn = on;
        Live.MarkCaret(node);
    }

    public override void StatesChanged(UiView view, Node node, InputStates changed)
    {
        if ((changed & InputStates.Focused) == 0)
            return;
        view.MarkPaint(node);
        view.MarkCaret(node);
    }

    internal void FocusChanged(FocusChange change)
    {
        if (View is not { } view || Node is null)
            return;
        if (change.Focused)
        {
            if (
                change.Cause != FocusCause.Pointer
                && !Props.KeepSelectionOnFocus
                && !view.FocusReturning
            )
            {
                Editor.SelectAll();
                _upstream = false;
            }
            ByContact = change.Cause == FocusCause.Pointer && _drag.ByContact;
            Moved();
            return;
        }

        EndSelecting();
        view.StopTyping(this);
        Commit();
    }

    public override void Detached(UiView view)
    {
        _drag.Stop();
        view.StopTyping(this);
        if (_commitPending)
        {
            _commitPending = false;
            view.QueueCommit(Props.OnCommit);
        }
        view.ForgetReconcile(this);
    }

    public override void Retired(UiView view)
    {
        Detached(view);
        Editor.Release();
        _written = _rebound = false;
        _text = null;
        _scrollX = _scrollY = 0f;
        _reveal = true;
        _upstream = false;
        _column = float.NaN;
        ByContact = false;
    }

    internal void CaretToEnd() => MoveTo(Editor.Length, extend: false, upstream: false);

    void PlaceCaret(Index at)
    {
        Editor.PlaceCaret(at.GetOffset(Editor.Length));
        _upstream = false;
        Moved();
    }

    internal bool TypeText(ReadOnlySpan<char> text)
    {
        if (Props.ReadOnly)
            return false;
        if (Editor.Type(text))
            Edited();
        return true;
    }

    void KeyDown(ref KeyEvent e)
    {
        if (View is null)
            return;
        if (Handle(e.Key, e.Modifiers))
            e.Take();
        else if (Editable && Types(e.Key, e.Modifiers))
        {
            e.StopPropagation();
            e.Typed = true;
        }
    }

    static bool Types(Key key, ModifierKeys modifiers) =>
        (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) == 0
        && key
            is Key.Space
                or (>= Key.D0 and <= Key.D9)
                or (>= Key.A and <= Key.Z)
                or (>= Key.NumPad0 and <= Key.Divide)
                or (>= Key.OemSemicolon and <= Key.OemQuotes);

    bool Handle(Key key, ModifierKeys modifiers)
    {
        if (key == Key.Escape)
        {
            if (Props.OnEscape.IsEmpty)
                return false;
            Commit();
            Props.OnEscape.Invoke();
            return true;
        }
        if (key == Key.Enter)
            return Enter();
        if ((modifiers & (ModifierKeys.Alt | ModifierKeys.Gui)) != 0)
            return false;

        if (EditCommands.Of(key, modifiers, out var command))
            return Perform(command);
        var control = (modifiers & ModifierKeys.Control) != 0;
        var shift = (modifiers & ModifierKeys.Shift) != 0;
        switch (key)
        {
            case Key.Left or Key.Right:
                Step(key == Key.Right, control, shift);
                return true;
            case Key.Up or Key.Down when LinesMove:
            {
                var index = LineStep(key == Key.Down, out var upstream);
                MoveTo(index, shift, upstream, keepColumn: true);
                return true;
            }
            case Key.Home or Key.End when control:
                MoveTo(key == Key.End ? Editor.Length : 0, shift, upstream: false);
                return true;
            case Key.Home or Key.End:
            {
                var index = LineEdge(key == Key.End, out var upstream);
                MoveTo(index, shift, upstream);
                return true;
            }
            case Key.BackSpace:
                return Erase(forward: false, word: control);
            case Key.Delete when shift && !control:
                return Perform(EditCommand.Cut);
            case Key.Delete:
                return Erase(forward: true, word: control);
            case Key.Insert when control && !shift:
                return Perform(EditCommand.Copy);
            case Key.Insert when shift && !control:
                return Perform(EditCommand.Paste);
            case Key.Z when control && shift:
                return Perform(EditCommand.Redo);
            default:
                return false;
        }
    }

    bool Enter()
    {
        if (Props.ReadOnly)
            return false;
        if (Props.Next.Focus())
            return true;
        Commit();
        if (!Props.OnSubmit.IsEmpty)
        {
            Props.OnSubmit.Invoke();
            return true;
        }
        if (!Props.Multiline)
            return false;
        if (Editor.Insert("\n"))
            Edited();
        return true;
    }

    bool IEditCommandTarget.CanRun(EditCommand command) => CanPerform(command);

    void IEditCommandTarget.Run(UiView view, EditCommand command) => Perform(command);

    internal bool CanPerform(EditCommand command) =>
        command switch
        {
            EditCommand.Cut => CanCut,
            EditCommand.Copy => CanCopy,
            EditCommand.Paste or EditCommand.Delete => !Props.ReadOnly,
            EditCommand.Undo => CanUndo,
            EditCommand.Redo => CanRedo,
            EditCommand.SelectAll => true,
            _ => false,
        };

    internal bool Perform(EditCommand command)
    {
        if (!CanPerform(command))
            return false;
        switch (command)
        {
            case EditCommand.Copy:
                Live.SetClipboard(Editor.SelectedText);
                break;
            case EditCommand.Cut:
                Live.SetClipboard(Editor.SelectedText);
                if (Editor.Backspace())
                    Edited();
                break;
            case EditCommand.Paste:
                if (Live.ClipboardText() is { Length: > 0 } pasted && Editor.Insert(pasted))
                    Edited();
                break;
            case EditCommand.Delete:
                return Erase(forward: true, word: false);
            case EditCommand.Undo:
                if (Editor.Undo())
                    Edited();
                break;
            case EditCommand.Redo:
                if (Editor.Redo())
                    Edited();
                break;
            case EditCommand.SelectAll:
                Editor.SelectAll();
                _upstream = false;
                Moved();
                break;
        }
        return true;
    }

    bool Erase(bool forward, bool word)
    {
        if (Props.ReadOnly)
            return false;
        if (forward ? Editor.Delete(word) : Editor.Backspace(word))
            Edited();
        return true;
    }

    void Step(bool forward, bool word, bool extend)
    {
        var caret = Editor.Caret;
        int index;
        if (!extend && !word && Editor.HasSelection)
            index = forward ? Editor.SelectionEnd : Editor.SelectionStart;
        else if (word)
            index = forward ? Editor.NextWord(caret) : Editor.PreviousWord(caret);
        else
            index = forward ? Editor.NextCluster(caret) : Editor.PreviousCluster(caret);
        MoveTo(index, extend, upstream: false);
    }

    void MoveTo(int index, bool extend, bool upstream, bool keepColumn = false)
    {
        Editor.MoveCaret(index, extend);
        _upstream = upstream;
        Moved(keepColumn);
    }

    void PointerDown(ref PointerEvent e)
    {
        if (View is not { } view)
            return;
        var touch = e.Pointer.Kind != PointerKind.Mouse;
        if (!touch && e.Button != MouseButton.Left)
            return;
        if (touch)
            view.TouchedWhileTyping(this);
        var extend = _drag.Press(e.ClickCount, touch, (e.Modifiers & ModifierKeys.Shift) != 0);
        DragTo(e.Position, extend);
        _drag.Follow(e.Pointer);
        e.Capture();
        Moved();
        e.StopPropagation();
    }

    void PointerMove(ref PointerEvent e)
    {
        if (!_drag.Follows(e.Pointer) || View is null)
            return;
        if ((e.Buttons & MouseButtons.Left) == 0)
        {
            _drag.Stop();
            e.ReleaseCapture();
            return;
        }
        DragTo(e.Position, extend: true);
        Moved();
        e.StopPropagation();
    }

    void PointerUp(ref PointerEvent e)
    {
        if (!_drag.Follows(e.Pointer))
            return;
        if (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            return;
        _drag.Stop();
        e.ReleaseCapture();
        e.StopPropagation();
    }

    void PointerCancel(ref PointerEvent e)
    {
        if (_drag.Follows(e.Pointer))
            _drag.Stop();
    }

    void EndSelecting()
    {
        if (!_drag.Active)
            return;
        _drag.Stop();
        if (Node is { } node)
            Live.ReleaseCapture(node, _drag.Pointer);
    }

    void DragTo(Vector2 point, bool extend)
    {
        switch (_drag.Unit)
        {
            case DragUnit.All:
                Editor.SelectAll();
                _upstream = false;
                break;
            case DragUnit.Word:
            {
                var (start, end) = Editor.WordAt(ClusterAt(point));
                var (anchor, caret) = _drag.Words(start, end, extend);
                Editor.Select(anchor, caret);
                _upstream = false;
                break;
            }
            default:
            {
                var index = HitTest(point, out var upstream);
                Editor.MoveCaret(index, extend);
                _upstream = upstream;
                break;
            }
        }
    }

    Vector2 Origin => new(_alignX - _scrollX, -_scrollY);

    int HitTest(Vector2 point, out bool upstream)
    {
        upstream = false;
        if (!LaidOut())
            return 0;
        return _mask.FromDisplay(_layout.HitTest(point - Origin, out upstream));
    }

    // A letter's right half belongs to that letter's word, though the caret lands after it.
    int ClusterAt(Vector2 point)
    {
        if (!LaidOut())
            return 0;
        var local = point - Origin;
        var display = _layout.HitTest(local, out var upstream);
        var index = _mask.FromDisplay(display);
        var line = _layout.GetLineAt(display, upstream);
        return
            display > _layout.Lines[line].Start
            && local.X < _layout.GetCaretRect(display, upstream).X
            ? Editor.PreviousCluster(index)
            : index;
    }

    int LineEdge(bool end, out bool upstream)
    {
        upstream = false;
        if (!LaidOut())
            return end ? Editor.Length : 0;
        var lines = _layout.Lines;
        var line = _layout.GetLineAt(_mask.ToDisplay(Editor.Caret), _upstream);
        if (!end)
            return _mask.FromDisplay(lines[line].Start);
        var edge = _layout.GetLineEnd(line);
        upstream = line < lines.Length - 1 && edge == lines[line + 1].Start;
        return _mask.FromDisplay(edge);
    }

    int LineStep(bool down, out bool upstream)
    {
        upstream = false;
        if (!LaidOut())
            return down ? Editor.Length : 0;
        var display = _mask.ToDisplay(Editor.Caret);
        var line = _layout.GetLineAt(display, _upstream);
        if (float.IsNaN(_column))
            _column = _layout.GetCaretRect(display, _upstream).X;
        var target = line + (down ? 1 : -1);
        var lines = _layout.Lines;
        if (target < 0)
            return 0;
        if (target >= lines.Length)
            return Editor.Length;
        ref readonly var to = ref lines[target];
        return _mask.FromDisplay(
            _layout.HitTest(new Vector2(_column, to.Top + to.Height * 0.5f), out upstream)
        );
    }

    public override void Restyle(UiView view, Node node)
    {
        ref readonly var env = ref node.Env;
        var style = env.TextStyle(view.Context.Text, env.Color);
        var lineHeight = env.LineHeight > 0f ? env.LineHeight : float.NaN;
        var current = _display.Style;
        var lays =
            current.LaysOutLike(style) && _lineHeight.Equals(lineHeight) && _align == env.TextAlign;
        if (lays && current.PaintsLike(style) && !Recolors(env.Theme, env.Color))
            return;
        _textFill = env.Color;
        _lineHeight = lineHeight;
        _align = env.TextAlign;
        _display.Style = style;
        Recolor(node);
        if (!lays)
        {
            _reveal = true;
            view.InvalidateMeasure(node);
        }
        view.MarkPaint(node);
        view.MarkCaret(node);
    }

    bool Recolors(Theme? theme, Paint text) =>
        theme is not null
        && (
            SelectionFill(theme) != _selectionFill
            || PlaceholderFill(theme) != _placeholderFill
            || CaretFill(text) != _caretFill
        );

    Paint CaretFill(Paint text) =>
        Props.CaretColor.Kind != PaintKind.None ? Props.CaretColor : text;

    Paint SelectionFill(Theme theme) =>
        Props.SelectionColor.Kind != PaintKind.None
            ? Props.SelectionColor
            : theme.Color(ColorToken.BgTextSelection);

    Paint PlaceholderFill(Theme theme) =>
        Props.PlaceholderColor.Kind != PaintKind.None
            ? Props.PlaceholderColor
            : theme.Color(ColorToken.FgPlaceholder);

    void Recolor(Node node)
    {
        var theme = node.Env.Theme;
        if (theme is null)
            return;
        _selectionFill = SelectionFill(theme);
        _caretFill = CaretFill(_textFill);
        _placeholderFill = PlaceholderFill(theme);
        var style = _display.Style;
        _placeholder.Style = new TextStyle(
            style.Font,
            style.Size,
            _placeholderFill,
            0f,
            default,
            style.TabularDigits,
            style.CharacterSpacing
        );
    }

    void Prepare() => _mask.Show(Editor, _display, Props.Masked);

    void Lay(TextLayout layout, TextBuffer buffer, float maxWidth, float scale)
    {
        layout.Scale = scale;
        layout.Wrapping = Props.Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        layout.LineHeight = _lineHeight;
        layout.MaxWidth = Props.Wrap ? MathF.Max(0f, maxWidth) : float.PositiveInfinity;
        layout.Update(buffer);
    }

    // An edit since the last layout still has to be laid out before a caret or a hit is placed in it.
    bool LaidOut()
    {
        if (float.IsNaN(_width))
            return false;
        Prepare();
        var scale = Live.Scale;
        Lay(_layout, _display, _width - CaretWidth(scale), scale);
        return true;
    }

    static float CaretWidth(float scale) => MathF.Max(1f, MathF.Round(scale)) / scale;

    internal Size Measure(Avail width)
    {
        var scale = Live.Scale;
        Prepare();
        var caret = CaretWidth(scale);
        var room = width.IsBounded ? width.Value - caret : float.PositiveInfinity;
        Lay(_measured, _display, room, scale);
        Lay(_placeholderMeasured, _placeholder, room, scale);
        var text = _measured.Size;
        var placeholder = _placeholder.Text.IsEmpty ? default : _placeholderMeasured.Size;
        var height = MathF.Max(text.Height, placeholder.Height);
        var wants = UiView.CeilToPixel(MathF.Max(text.Width, placeholder.Width) + caret, scale);
        var w = width.Kind switch
        {
            AvailKind.Exact => width.Value,
            AvailKind.AtMost => MathF.Min(wants, width.Value),
            AvailKind.MinContent => caret,
            _ => wants,
        };
        return new Size(w, height);
    }

    internal float Baseline(float width)
    {
        var scale = Live.Scale;
        Prepare();
        Lay(_measured, _display, width - CaretWidth(scale), scale);
        var lines = _measured.Lines;
        return lines.Length > 0 ? lines[0].Baseline : _measured.Size.Height;
    }

    internal void Arrange(Size size)
    {
        if (size.Width != _width || size.Height != _height)
            _reveal = true;
        _width = size.Width;
        _height = size.Height;
        LaidOut();
        var scale = Live.Scale;
        Lay(_placeholderLayout, _placeholder, _width - CaretWidth(scale), scale);
        Scroll();
    }

    void Scroll()
    {
        var caret = CaretWidth(Live.Scale);
        var size = _layout.Size;
        var wraps = Props.Wrap;
        var alignX = Aligned(size.Width, caret, wraps);
        var scrollX = _scrollX;
        var scrollY = _scrollY;
        var at = _layout.GetCaretRect(_mask.ToDisplay(Editor.Caret), _upstream);
        var left = alignX + at.X;
        if (_reveal)
        {
            _reveal = false;
            if (left < scrollX)
                scrollX = left;
            else if (left + caret > scrollX + _width)
                scrollX = left + caret - _width;
            if (at.Y < scrollY)
                scrollY = at.Y;
            else if (at.Bottom > scrollY + _height)
                scrollY = at.Bottom - _height;
        }

        // A line's width leaves out its trailing spaces, which the caret can sit past.
        var widest = MathF.Max(alignX + size.Width, left);
        scrollX = wraps ? 0f : Math.Clamp(scrollX, 0f, MathF.Max(0f, widest + caret - _width));
        scrollY = Math.Clamp(scrollY, 0f, MathF.Max(0f, size.Height - _height));
        _placeholderAlignX = Aligned(_placeholderLayout.Size.Width, caret, wraps);
        if (scrollX == _scrollX && scrollY == _scrollY && alignX == _alignX)
            return;
        _scrollX = scrollX;
        _scrollY = scrollY;
        _alignX = alignX;
        var view = Live;
        var node = Owner;
        view.MarkPaint(node);
        view.MarkCaret(node);
    }

    float Aligned(float textWidth, float caret, bool wraps)
    {
        var room = _width - caret - textWidth;
        return wraps || room <= 0f ? 0f
            : _align == TextAlign.Center ? room * 0.5f
            : _align == TextAlign.Right ? room
            : 0f;
    }

    internal void Record(DrawingContext dc, Size size)
    {
        _paintedStart = _paintedEnd = -1;
        if (!LaidOut())
            return;
        dc.PushClip(new Rect(size));
        var origin = Origin;
        if (SelectionShown)
        {
            var start = Editor.SelectionStart;
            var end = Editor.SelectionEnd;
            SharedArrays<Rect>.Reserve(ref _rects, _layout.Lines.Length);
            var count = _layout.GetSelectionRects(
                _mask.ToDisplay(start),
                _mask.ToDisplay(end),
                _rects
            );
            for (var i = 0; i < count; i++)
            {
                var rect = _rects[i];
                dc.DrawRectangle(
                    _selectionFill,
                    new Rect(origin.X + rect.X, origin.Y + rect.Y, rect.Width, rect.Height)
                );
            }
            _paintedStart = start;
            _paintedEnd = end;
        }
        var atlas = Live.Context.Text.Atlas;
        if (Editor.Length > 0)
            _layout.Draw(dc, atlas, origin);
        else if (!_placeholder.Text.IsEmpty)
            _placeholderLayout.Draw(dc, atlas, new Vector2(_placeholderAlignX, 0f));
        dc.Pop();
    }

    internal void RecordCaret(DrawingContext dc, Size size)
    {
        CaretDirty = false;
        if (!CaretShown || !LaidOut())
            return;
        var rect = CaretRect(Live.Scale);
        dc.PushClip(new Rect(size));
        if (_caretOn)
            dc.DrawRectangle(_caretFill, rect);
        else
            dc.HoldRectangle(rect);
        dc.Pop();
    }

    Rect CaretRect(float scale)
    {
        var at = _layout.GetCaretRect(_mask.ToDisplay(Editor.Caret), _upstream);
        var origin = Origin;
        var x = MathF.Round((origin.X + at.X) * scale) / scale;
        return new Rect(x, origin.Y + at.Y, CaretWidth(scale), at.Height);
    }

    internal Rect CaretArea()
    {
        var scale = Live.Scale;
        var local = LaidOut() ? CaretRect(scale) : new Rect(0f, 0f, CaretWidth(scale), _height);
        var area = local.TransformedBy(Owner.SnappedToView);
        return new Rect(area.X * scale, area.Y * scale, area.Width * scale, area.Height * scale);
    }
}
