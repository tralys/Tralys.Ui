using System.Runtime.InteropServices;

namespace Tralys.Ui.Testing;

/// <summary>A window for a view nothing shows: it keeps what the view last asked of it, its cursor, clipboard text, text
/// input and system edge-gesture exclusions, for a test to read, and plays no haptic.</summary>
public sealed class TestHost : IViewHost
{
    readonly List<Rect> _exclusions = [];

    /// <summary>The cursor the view last asked for.</summary>
    public Cursor? Cursor { get; private set; }

    /// <summary>The clipboard's text.</summary>
    public string? Clipboard { get; set; }

    /// <summary>The text input the view asked to run, or null while none runs.</summary>
    public TextInputState? TextInput { get; private set; }

    /// <summary>The view-pixel rects the view last asked to keep system edge gestures off.</summary>
    public ReadOnlySpan<Rect> Exclusions => CollectionsMarshal.AsSpan(_exclusions);

    /// <summary>How many times the view has sent <see cref="Exclusions"/>.</summary>
    public int ExclusionsSent { get; private set; }

    public void SetCursor(Cursor? cursor) => Cursor = cursor;

    public string? GetClipboardText() => Clipboard;

    public void SetClipboardText(ReadOnlySpan<char> text) => Clipboard = text.ToString();

    public void StartTextInput(TextInputKind kind, Rect area, bool byContact) =>
        TextInput = new TextInputState(kind, area, byContact, (TextInput?.Starts ?? 0) + 1);

    public void MoveTextInput(Rect area)
    {
        if (TextInput is { } input)
            TextInput = input with { Area = area };
    }

    public void StopTextInput() => TextInput = null;

    public void SetSystemGestureExclusions(ReadOnlySpan<Rect> rects)
    {
        _exclusions.Clear();
        _exclusions.AddRange(rects);
        ExclusionsSent++;
    }
}
