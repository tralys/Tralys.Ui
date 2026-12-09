using System.ComponentModel;
using ModelContextProtocol.Server;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Mcp.Tests;

public sealed class ToolArgumentTests
{
    [McpServerToolType]
    sealed class IdTools
    {
        [McpServerTool(Name = "echo_ids"), Description("Answers with the ids it was given.")]
        public string Echo([Description("Entity ids")] long[] ids) =>
            McpArgs.Json(new Dictionary<string, object?> { ["ids"] = new List<long>(ids) });
    }

    [Test]
    public async Task A_tool_taking_64_bit_ids_starts_and_answers_them_back()
    {
        await using var server = new McpServerHost(
            new McpHostOptions(0, "Tralys.Ui.Mcp.Tests")
        ).AddTools(new IdTools());
        var endpoint = await server.Start();
        await using var client = await UiMcpClient.Connect(endpoint);

        var answer = await client.CallJson(
            "echo_ids",
            new Dictionary<string, object?> { ["ids"] = new long[] { 5_000_000_000, 7 } }
        );

        long[] ids = [.. answer.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64())];
        await Assert.That(ids).IsEquivalentTo([5_000_000_000L, 7L], CollectionOrdering.Matching);
    }
}
