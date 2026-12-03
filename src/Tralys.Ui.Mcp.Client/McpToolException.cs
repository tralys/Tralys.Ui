namespace Tralys.Ui.Mcp;

/// <summary>A tool call the server refused, with the reason it gave.</summary>
public sealed class McpToolException(string tool, string message) : Exception($"{tool}: {message}")
{
    /// <summary>The tool that refused.</summary>
    public string Tool { get; } = tool;
}
