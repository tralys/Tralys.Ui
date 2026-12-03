namespace Tralys.Ui.Mcp;

/// <summary>The names of the tools a Tralys.Ui.Mcp server registers.</summary>
public static class UiToolNames
{
    /// <summary>The labelled node tree of every view, with the refs the other tools take.</summary>
    public const string Snapshot = "ui_snapshot";

    /// <summary>Each view's layout dump, as JSON.</summary>
    public const string DebugSnapshot = "ui_debug_snapshot";

    public const string Click = "ui_click";

    public const string RightClick = "ui_rclick";

    public const string Hover = "ui_hover";

    public const string MouseDown = "ui_mousedown";

    public const string MouseUp = "ui_mouseup";

    public const string Wheel = "ui_wheel";

    public const string Key = "ui_key";

    public const string Type = "ui_type";

    /// <summary>Waits a number of the host's frames.</summary>
    public const string WaitFrames = "app_wait_frames";
}
