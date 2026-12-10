using System.ComponentModel;
using System.Numerics;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Tralys.Ui.Mcp;

/// <summary>Every call runs on the app's thread, so the views are only touched there. An input call returns once its
/// input has landed and the view has updated with it, so the next call sees what it did.</summary>
[McpServerToolType]
sealed class UiTools(McpThread thread, IMcpUiHost host)
{
    const string ModifiersHelp =
        "Held modifiers, comma-separated: Shift, Control, Alt. Default none.";

    readonly UiSnapshot _snapshot = new();
    readonly List<McpView> _views = [];
    bool _refsValid;

    [
        McpServerTool(Name = UiToolNames.Snapshot),
        Description(
            "Walks each view's node tree and returns a labelled tree with [ref=id] tags for the library's components, text fields and every node with an id, under a '# view <name>' line per view."
        )
    ]
    public Task<string> Snapshot() =>
        thread.Run(() =>
        {
            var text = _snapshot.Build(Views(), host);
            _refsValid = true;
            return text;
        });

    [
        McpServerTool(Name = UiToolNames.DebugSnapshot),
        Description(
            "Each view's layout as JSON, keyed by view name: every node's path, box, text, whether it is hidden or collapsed, and which parts of the view take the pointer."
        )
    ]
    public Task<string> DebugSnapshot() =>
        thread.Run(() =>
        {
            var json = new StringBuilder("{");
            foreach (var (name, view, _) in Views())
            {
                if (json.Length > 1)
                    json.Append(',');
                json.Append(JsonSerializer.Serialize(name, McpJsonContext.Default.String))
                    .Append(':')
                    .Append(LayoutDump.Of(view).ToJson());
            }
            return json.Append('}').ToString();
        });

    [
        McpServerTool(Name = UiToolNames.Click),
        Description("Left-clicks the node identified by ref. Requires a recent ui_snapshot.")
    ]
    public Task<string> Click(
        [Description("ref=<id> from the last ui_snapshot")] string @ref,
        [Description(ModifiersHelp)] string? modifiers = null
    ) => ClickWith(@ref, MouseButton.Left, modifiers);

    [
        McpServerTool(Name = UiToolNames.RightClick),
        Description("Right-clicks the node identified by ref.")
    ]
    public Task<string> RightClick(
        [Description("ref id")] string @ref,
        [Description(ModifiersHelp)] string? modifiers = null
    ) => ClickWith(@ref, MouseButton.Right, modifiers);

    Task<string> ClickWith(string @ref, MouseButton button, string? modifiers)
    {
        var held = McpArgs.Modifiers(modifiers);
        return Interact(@ref, press: true, new Gesture(button, button, held, null));
    }

    [
        McpServerTool(Name = UiToolNames.Hover),
        Description("Moves the pointer over the node identified by ref.")
    ]
    public Task<string> Hover([Description("ref id")] string @ref) =>
        Interact(@ref, press: false, default);

    [
        McpServerTool(Name = UiToolNames.MouseDown),
        Description("Presses the left button at the node identified by ref, and holds it.")
    ]
    public Task<string> MouseDown([Description("ref id")] string @ref) =>
        Interact(@ref, press: false, new Gesture(MouseButton.Left, null, ModifierKeys.None, null));

    [
        McpServerTool(Name = UiToolNames.MouseUp),
        Description("Releases the left button at the node identified by ref.")
    ]
    public Task<string> MouseUp([Description("ref id")] string @ref) =>
        Interact(@ref, press: false, new Gesture(null, MouseButton.Left, ModifierKeys.None, null));

    [
        McpServerTool(Name = UiToolNames.Wheel),
        Description("Turns the mouse wheel over the node identified by ref.")
    ]
    public Task<string> Wheel(
        [Description("ref id")] string @ref,
        [Description("Notches on X; right is positive.")] float dx = 0,
        [Description("Notches on Y; up is positive.")] float dy = 0
    ) =>
        Interact(
            @ref,
            press: false,
            new Gesture(null, null, ModifierKeys.None, new Vector2(dx, dy))
        );

    [
        McpServerTool(Name = UiToolNames.Key),
        Description(
            "Sends a key event to the main view, which reaches its focus and whatever else the app's input feeds. Mode: 'press' (down+up), 'down', 'up'."
        )
    ]
    public Task<string> Key(
        [Description("Key name. e.g. 'Enter', 'F1'.")] string key,
        [Description("'press' (default), 'down', or 'up'.")] string mode = "press",
        [Description(ModifiersHelp)] string? modifiers = null
    )
    {
        var held = McpArgs.Modifiers(modifiers);
        var parsed = McpArgs.RequireEnum<Key>(key, nameof(key));
        var (down, up) = mode.ToLowerInvariant() switch
        {
            "press" => (true, true),
            "down" => (true, false),
            "up" => (false, true),
            _ => throw new McpException("mode must be one of: press, down, up"),
        };
        return Send(new Typing(parsed, down, up, held, null));
    }

    [
        McpServerTool(Name = UiToolNames.Type),
        Description("Types the given text into the main view's focus.")
    ]
    public Task<string> Type([Description("Text to type")] string text) =>
        Send(new Typing(default, false, false, ModifierKeys.None, text));

    List<McpView> Views()
    {
        _views.Clear();
        host.ListViews(_views);
        return _views.Count > 0
            ? _views
            : throw new McpException(
                "no view yet — wait a few frames (app_wait_frames) after launch, then retry"
            );
    }

    async Task<string> Interact(string @ref, bool press, Gesture gesture)
    {
        var frames = await thread.Run(() =>
        {
            if (!_refsValid)
                throw new McpException("refs stale; call ui_snapshot first");
            var id = @ref.StartsWith("ref=", StringComparison.Ordinal) ? @ref[4..] : @ref;
            if (!_snapshot.TryGet(id, out var handle, out var name))
                throw new McpException($"unknown ref '{id}'");
            if (!handle.TryGet(out var target))
                throw new McpException($"ref '{id}' is gone; call ui_snapshot again");
            var view = Views().Find(v => v.Name == name);
            if (view.View is null)
                throw new McpException($"view '{name}' is gone; call ui_snapshot again");
            if (!view.View.TryAim(target, out var aim))
                throw new McpException(
                    $"ref '{id}' shows nothing to act on; call ui_snapshot again"
                );
            if (press && aim.Covering is { } cover)
                throw new McpException(
                    $"{cover.Id ?? cover.Component?.Name ?? cover.Kind.ToString()} is over it at {aim.ViewPixel.X:0},{aim.ViewPixel.Y:0} — close that first, then take a fresh ui_snapshot"
                );
            gesture.Apply(view.Input, aim.ViewPixel);
            _refsValid = false;
            return view.Input.FramesToLand;
        });
        await thread.WaitFrames(frames);
        return "ok";
    }

    async Task<string> Send(Typing typing)
    {
        var frames = await thread.Run(() =>
        {
            var input = Views()[0].Input;
            typing.Apply(input);
            _refsValid = false;
            return input.FramesToLand;
        });
        await thread.WaitFrames(frames);
        return "ok";
    }

    readonly record struct Gesture(
        MouseButton? Press,
        MouseButton? Release,
        ModifierKeys Held,
        Vector2? Wheel
    )
    {
        public void Apply(IMcpInput input, Vector2 at)
        {
            input.Move(at);
            if (Press is { } down)
                input.Press(down, Held);
            if (Release is { } up)
                input.Release(up, Held);
            if (Wheel is { } notches)
                input.Wheel(notches);
        }
    }

    readonly record struct Typing(Key Key, bool Down, bool Up, ModifierKeys Held, string? Text)
    {
        public void Apply(IMcpInput input)
        {
            if (Text is { } text)
                input.Text(text);
            if (Down)
                input.Key(Key, down: true, Held);
            if (Up)
                input.Key(Key, down: false, Held);
        }
    }
}
