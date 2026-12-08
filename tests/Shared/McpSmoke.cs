using System.Diagnostics;
using Tralys.Ui.Mcp;

namespace Tralys.Ui;

/// <summary>Starts an MCP server over a view, takes one <c>ui_snapshot</c> through a client, and stops both.</summary>
static class McpSmoke
{
    sealed class Host(UiView view) : IMcpUiHost
    {
        readonly McpView _main = new("main", view, new DirectInput(view));

        public void ListViews(List<McpView> views) => views.Add(_main);
    }

    /// <summary>Whether a <c>ui_snapshot</c> of <paramref name="view"/> lists a node of <paramref name="type"/>.</summary>
    public static bool Lists(UiView view, string type)
    {
        var server = new McpServerHost(new McpHostOptions(0, "Tralys.Ui smoke")).AddUiTools(
            new Host(view)
        );
        try
        {
            var client = UiMcpClient
                .Connect(server.Start().GetAwaiter().GetResult())
                .GetAwaiter()
                .GetResult();
            try
            {
                var call = client.Snapshot();
                var deadline = Stopwatch.StartNew();
                while (!call.IsCompleted)
                {
                    if (deadline.Elapsed > TimeSpan.FromSeconds(30))
                        throw new TimeoutException(
                            "The ui_snapshot did not complete in 30 seconds of drains."
                        );
                    server.Thread.Drain();
                    SpinWait.SpinUntil(() => call.IsCompleted, 1);
                }
                return call.GetAwaiter().GetResult().Find(type) is not null;
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
