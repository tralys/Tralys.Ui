using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

public sealed partial class UiView
{
    ValueList<EditorPayload> _reconciling;
    ValueList<EditorPayload> _leftEditors;
    EditorPayload? _typing;
    TextInputKind _typingKind;
    Rect _typingArea;
    bool _textBlocked;

    /// <summary>Text the host committed, typed or from its IME; it goes where keys go. Empty text, and text following a
    /// key-down a handler prevented, are ignored.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool TextInput(ReadOnlySpan<char> text)
    {
        using var entered = Context.Enter();
        BeforeInput();
        if (text.IsEmpty || _textBlocked)
            return false;
        var target = KeyReceiver();
        return target is { Payload: EditorPayload editor }
            && (target._states & InputStates.Disabled) == 0
            && editor.TypeText(text);
    }

    internal bool CaretBlinks =>
        !_windowInactive
        && Focused is { Payload: EditorPayload { CaretShown: true } } focused
        && Drawn(focused);

    internal void Raise<T>(Callback<T> callback, T value) => Invoke(callback, value);

    internal void Raise(Callback callback) => Invoke(callback);

    internal void Write(ObservableText text, ReadOnlySpan<char> value)
    {
        try
        {
            UserCode.Count();
            text.Set(value);
        }
        catch (Exception fault) when (UserCode.Claim(fault)) { }
    }

    internal string? ClipboardText() => _host.GetClipboardText();

    internal void SetClipboard(ReadOnlySpan<char> text) => _host.SetClipboardText(text);

    internal void MarkCaret(Node node)
    {
        if (node.Payload is not EditorPayload editor)
            return;
        editor.CaretDirty = true;
        QueuePaint(node);
    }

    internal void QueueReconcile(EditorPayload editor)
    {
        if (editor.Reconciling)
            return;
        editor.Reconciling = true;
        _reconciling.Add(editor);
    }

    void ReconcileEditors()
    {
        for (var i = 0; i < _reconciling.Count; i++)
            _reconciling[i].Reconcile();
        _reconciling.Clear();
    }

    internal void QueueLeft(EditorPayload editor)
    {
        if (editor.Leaving)
            return;
        editor.Leaving = true;
        _leftEditors.Add(editor);
    }

    internal void ForgetReconcile(EditorPayload editor)
    {
        Unlist(ref _reconciling, editor);
        editor.Reconciling = false;
    }

    static void Unlist(ref ValueList<EditorPayload> list, EditorPayload editor)
    {
        var index = list.IndexOf(editor);
        if (index >= 0)
            list.RemoveAt(index);
    }

    void DeliverEditorNotices()
    {
        for (var i = 0; i < _leftEditors.Count; i++)
        {
            var editor = _leftEditors[i];
            editor.Leaving = false;
            editor.Commit();
        }
        _leftEditors.Clear();
    }

    void UpdateEditors()
    {
        var focused =
            !_windowInactive && Focused is { Payload: EditorPayload editor } node && Drawn(node)
                ? editor
                : null;
        focused?.Blink(Context.Now);
        if (
            focused is not { Editable: true, Node: not null } typing
            || typing.InputKind == TextInputKind.None
        )
        {
            if (_typing is { } stopped)
                StopTyping(stopped);
            return;
        }

        var area = typing.CaretArea();
        var kind = typing.InputKind;
        if (ReferenceEquals(_typing, typing) && kind == _typingKind)
        {
            if (area == _typingArea)
                return;
            _typingArea = area;
            _host.MoveTextInput(area);
            return;
        }
        _typing = typing;
        _typingKind = kind;
        _typingArea = area;
        _host.StartTextInput(kind, area, typing.ByContact);
    }

    internal void StopTyping(EditorPayload editor)
    {
        if (!ReferenceEquals(_typing, editor))
            return;
        _typing = null;
        _host.StopTextInput();
    }

    internal void TouchedWhileTyping(EditorPayload editor)
    {
        editor.ByContact = true;
        if (ReferenceEquals(_typing, editor))
            _host.StartTextInput(_typingKind, _typingArea, byContact: true);
    }

    internal void ReleaseCapture(Node node, Pointer pointer)
    {
        if (FindState(pointer) is { } state && state.Captor.Is(node))
            SetCaptor(state, null);
    }

    void DrawCaret(EditorPayload editor, DrawList list, Size size) =>
        DrawSpan(list, ref editor.CaretRecorded, RecordCaret(editor, size));

    bool PatchCaret(Node node, EditorPayload editor, DrawList list) =>
        !editor.CaretDirty
        || (
            editor.CaretRecorded.In(list, out var span)
            && PatchSpan(list, span, RecordCaret(editor, FrameSize(node)))
        );

    RenderCommandBuffer RecordCaret(EditorPayload editor, Size size)
    {
        var buffer = editor.CaretRecorded.Buffer();
        var dc = buffer.Open();
        var recorded = false;
        try
        {
            editor.RecordCaret(dc, size);
            recorded = true;
        }
        finally
        {
            if (!recorded)
            {
                buffer.Clear();
                _compositeDirty = true;
            }
        }
        return buffer;
    }
}
