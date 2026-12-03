using System.Diagnostics;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Mcp.Tests;

/// <summary>A server over driver-mounted views and a client calling it from the pool, while the test's thread runs the
/// frames: it drains the server's thread and steps every view until a call completes.</summary>
sealed class Rig : IDisposable, IMcpUiHost
{
    readonly (string Name, UiDriver Driver)[] _views;
    readonly McpView[] _listed;

    public Rig(params (string Name, UiDriver Driver)[] views)
    {
        _views = views;
        _listed =
        [
            .. views.Select(static v => new McpView(
                v.Name,
                v.Driver.View,
                new DirectInput(v.Driver.View)
            )),
        ];
        Server = new McpServerHost(new McpHostOptions(0, "Tralys.Ui.Mcp.Tests")).AddUiTools(this);
        var endpoint = Server.Start().GetAwaiter().GetResult();
        Client = UiMcpClient.Connect(endpoint).GetAwaiter().GetResult();
    }

    public McpServerHost Server { get; }

    public UiMcpClient Client { get; }

    public int Drains { get; private set; }

    public void ListViews(List<McpView> views) => views.AddRange(_listed);

    public string? Label(Node node) => node.Id == "host-labelled" ? "From the host" : null;

    public T Run<T>(Func<UiMcpClient, Task<T>> call)
    {
        var task = call(Client);
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (deadline.Elapsed > TimeSpan.FromSeconds(30))
                throw new TimeoutException("The call did not complete in 30 seconds of frames.");
            Server.Thread.Drain();
            Drains++;
            foreach (var (_, driver) in _views)
                driver.Frame();
            SpinWait.SpinUntil(() => task.IsCompleted, 1);
        }
        return task.GetAwaiter().GetResult();
    }

    public void Run(Func<UiMcpClient, Task> call) =>
        Run(async client =>
        {
            await call(client);
            return true;
        });

    public UiSnapshotTree Snapshot() => Run(static c => c.Snapshot());

    public string Ref(string type, string? label = null) =>
        (
            Snapshot().Find(type, label)
            ?? throw new InvalidOperationException($"No {type} \"{label}\" listed.")
        ).Ref;

    public void Dispose()
    {
        Client.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Server.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
