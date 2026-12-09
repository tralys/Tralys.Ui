using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Tralys.Ui.Mcp;

/// <summary>A connection to a Tralys.Ui.Mcp server, calling its tools by name and its UI tools through typed
/// methods.</summary>
public sealed class UiMcpClient : IAsyncDisposable
{
    readonly McpClient _client;
    readonly HttpClientTransport _transport;

    UiMcpClient(McpClient client, HttpClientTransport transport) =>
        (_client, _transport) = (client, transport);

    /// <summary>Connects to the server at <paramref name="endpoint"/>, such as the address its host's start
    /// returned.</summary>
    public static async Task<UiMcpClient> Connect(
        Uri endpoint,
        CancellationToken cancellation = default
    )
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = endpoint,
                TransportMode = HttpTransportMode.StreamableHttp,
            }
        );
        try
        {
            return new UiMcpClient(
                await McpClient.CreateAsync(transport, cancellationToken: cancellation),
                transport
            );
        }
        catch
        {
            await transport.DisposeAsync();
            throw;
        }
    }

    /// <summary>Calls <paramref name="tool"/> and returns the text it answered with.</summary>
    /// <exception cref="McpToolException">The tool refused the call.</exception>
    public async Task<string> Call(
        string tool,
        IReadOnlyDictionary<string, object?>? arguments = null,
        CancellationToken cancellation = default
    )
    {
        CallToolResult result;
        try
        {
            result = await _client.CallToolAsync(tool, arguments, cancellationToken: cancellation);
        }
        catch (McpException e)
        {
            throw new McpToolException(tool, e.Message);
        }
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        return result.IsError == true ? throw new McpToolException(tool, text) : text;
    }

    /// <summary>Calls <paramref name="tool"/> and parses the JSON it answered with.</summary>
    /// <exception cref="McpToolException">The tool refused the call.</exception>
    public async Task<JsonElement> CallJson(
        string tool,
        IReadOnlyDictionary<string, object?>? arguments = null,
        CancellationToken cancellation = default
    )
    {
        using var document = JsonDocument.Parse(await Call(tool, arguments, cancellation));
        return document.RootElement.Clone();
    }

    /// <summary>The views' labelled trees, whose refs the input tools take until the next input.</summary>
    public async Task<UiSnapshotTree> Snapshot(CancellationToken cancellation = default) =>
        UiSnapshotTree.Parse(await Call(UiToolNames.Snapshot, cancellation: cancellation));

    /// <summary>Clicks the node a snapshot listed as <paramref name="ref"/>, holding
    /// <paramref name="modifiers"/>, such as "Shift,Control".</summary>
    public Task Click(
        string @ref,
        string? modifiers = null,
        CancellationToken cancellation = default
    ) =>
        Call(
            UiToolNames.Click,
            new Dictionary<string, object?> { ["ref"] = @ref, ["modifiers"] = modifiers },
            cancellation
        );

    /// <summary>Types <paramref name="text"/> into what has focus.</summary>
    public Task Type(string text, CancellationToken cancellation = default) =>
        Call(UiToolNames.Type, new Dictionary<string, object?> { ["text"] = text }, cancellation);

    /// <summary>Sends <paramref name="key"/>: "press" for down and up, "down" or "up".</summary>
    public Task Key(
        string key,
        string mode = "press",
        string? modifiers = null,
        CancellationToken cancellation = default
    ) =>
        Call(
            UiToolNames.Key,
            new Dictionary<string, object?>
            {
                ["key"] = key,
                ["mode"] = mode,
                ["modifiers"] = modifiers,
            },
            cancellation
        );

    /// <summary>Waits <paramref name="frames"/> of the host's frames.</summary>
    public Task WaitFrames(int frames, CancellationToken cancellation = default) =>
        Call(
            UiToolNames.WaitFrames,
            new Dictionary<string, object?> { ["frames"] = frames },
            cancellation
        );

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _client.DisposeAsync();
        }
        finally
        {
            await _transport.DisposeAsync();
        }
    }
}
