namespace Tralys.Ui.Mcp;

/// <summary>One view the UI tools work, under the name a snapshot gives it, and where its input goes.</summary>
public readonly record struct McpView(string Name, UiView View, IMcpInput Input);

/// <summary>What a host shows the UI tools: its views, asked for on the thread they run on at every call, so a view
/// opened or closed since is seen.</summary>
[Trusted]
public interface IMcpUiHost
{
    /// <summary>Adds the views to <paramref name="views"/>, the main one first: key and text input go to it.</summary>
    void ListViews(List<McpView> views);

    /// <summary>A label for <paramref name="node"/> and the nodes inside it where the library has none, such as the name
    /// of what a host's own component shows; null for none.</summary>
    string? Label(Node node) => null;
}
