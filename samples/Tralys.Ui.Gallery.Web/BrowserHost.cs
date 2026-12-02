using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Tralys.Ui.Gallery.Web;

[SupportedOSPlatform("browser")]
sealed partial class BrowserHost : IViewHost
{
    string? _clipboard;
    CursorType _cursor;

    [JSImport("setCursor", "main.js")]
    private static partial void SetPageCursor(string cursor);

    [JSImport("writeClipboard", "main.js")]
    private static partial void WriteClipboard(string text);

    [JSImport("startTyping", "main.js")]
    private static partial void StartTyping(
        string type,
        string mode,
        bool spellcheck,
        double x,
        double y,
        double width,
        double height,
        bool byContact
    );

    [JSImport("moveTyping", "main.js")]
    private static partial void MoveTyping(double x, double y, double width, double height);

    [JSImport("stopTyping", "main.js")]
    private static partial void StopTyping();

    [FramePath]
    public void SetCursor(Cursor? cursor)
    {
        var type = cursor is { Type: not CursorType.Custom and var shown }
            ? shown
            : CursorType.Arrow;
        if (type == _cursor)
            return;
        _cursor = type;
        SetPageCursor(CssCursor(type));
    }

    public string? GetClipboardText() => _clipboard;

    public void SetClipboardText(ReadOnlySpan<char> text)
    {
        _clipboard = text.ToString();
        WriteClipboard(_clipboard);
    }

    public void StartTextInput(TextInputKind kind, Rect area, bool byContact)
    {
        if (kind == TextInputKind.None)
        {
            StopTyping();
            return;
        }
        var (type, mode, spellcheck) = kind switch
        {
            TextInputKind.Name => ("text", "text", false),
            TextInputKind.Number => ("text", "decimal", false),
            TextInputKind.SignedNumber => ("text", "text", false),
            TextInputKind.Password => ("password", "text", false),
            _ => ("text", "text", true),
        };
        StartTyping(type, mode, spellcheck, area.X, area.Y, area.Width, area.Height, byContact);
    }

    public void MoveTextInput(Rect area) => MoveTyping(area.X, area.Y, area.Width, area.Height);

    public void StopTextInput() => StopTyping();

    public void Paste(string text) => _clipboard = text;

    [FramePath]
    static string CssCursor(CursorType type) =>
        type switch
        {
            CursorType.IBeam => "text",
            CursorType.Wait => "wait",
            CursorType.Crosshair => "crosshair",
            CursorType.WaitArrow => "progress",
            CursorType.SizeNwSe => "nwse-resize",
            CursorType.SizeNeSw => "nesw-resize",
            CursorType.SizeWe => "ew-resize",
            CursorType.SizeNs => "ns-resize",
            CursorType.SizeAll or CursorType.ScrollAll => "move",
            CursorType.No => "not-allowed",
            CursorType.Hand => "pointer",
            _ => "default",
        };
}
