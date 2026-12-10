using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;

namespace Tralys.Ui.Mcp;

/// <summary>An MCP server inside an app, over stateless HTTP. Tools are registered before <see cref="Start"/>, through
/// the generic overloads, which keep the build NativeAOT-safe; every tool reaches the app's state through
/// <see cref="Thread"/>, which the app drains once a frame. It leaves the process's signals, such as Ctrl+C, to the
/// app.</summary>
public sealed class McpServerHost(McpHostOptions options) : IAsyncDisposable
{
    const DynamicallyAccessedMemberTypes ToolMembers =
        DynamicallyAccessedMemberTypes.PublicMethods
        | DynamicallyAccessedMemberTypes.NonPublicMethods;

    static readonly JsonSerializerOptions ToolJson = CreateToolJson();

    readonly List<Action<IMcpServerBuilder>> _mcp = [];
    readonly List<Action<IServiceCollection>> _services = [];
    WebApplication? _app;

    /// <summary>Where tools run their work on the app's thread.</summary>
    public McpThread Thread { get; } = new();

    /// <summary>Adds services the tools the server constructs take, such as an app's own objects; runs at
    /// <see cref="Start"/>, which a throw from it leaves unstarted.</summary>
    [Trusted]
    public McpServerHost ConfigureServices(Action<IServiceCollection> configure)
    {
        _services.Add(configure);
        return this;
    }

    /// <summary>Configures the MCP server itself, for what the other methods don't cover; runs at
    /// <see cref="Start"/>, which a throw from it leaves unstarted.</summary>
    [Trusted]
    public McpServerHost ConfigureMcp(Action<IMcpServerBuilder> configure)
    {
        _mcp.Add(configure);
        return this;
    }

    /// <summary>Registers the tools of <typeparamref name="TTool"/>, which the server constructs for each call from
    /// the services, <see cref="Thread"/> among them.</summary>
    public McpServerHost AddTools<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicConstructors | ToolMembers
        )]
            TTool
    >()
        where TTool : class => ConfigureMcp(mcp => mcp.WithTools<TTool>(ToolJson));

    /// <summary>Registers the tools of <paramref name="instance"/>, for tools that keep state between calls.</summary>
    public McpServerHost AddTools<[DynamicallyAccessedMembers(ToolMembers)] TTool>(TTool instance)
        where TTool : class => ConfigureMcp(mcp => mcp.WithTools(instance, ToolJson));

    /// <summary>Registers the UI tools over the views <paramref name="host"/> lists.</summary>
    public McpServerHost AddUiTools(IMcpUiHost host) => AddTools(new UiTools(Thread, host));

    /// <summary>Starts listening, with every tool registered so far and <c>app_wait_frames</c>.</summary>
    /// <returns>The address the server answers MCP at.</returns>
    /// <exception cref="InvalidOperationException">The server is already started.</exception>
    public async Task<Uri> Start(CancellationToken cancellation = default)
    {
        if (_app is not null)
            throw new InvalidOperationException("The server is already started.");

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<IHostLifetime, AppLifetime>();
        builder.WebHost.UseUrls($"http://{options.Host}:{options.Port}");
        builder.Services.AddSingleton(Thread);
        foreach (var configure in _services)
            configure(builder.Services);

        var mcp = builder
            .Services.AddMcpServer(server =>
                server.ServerInfo = new() { Name = options.Name, Version = options.Version }
            )
            .WithHttpTransport(transport => transport.Stateless = true)
            .WithTools(new ThreadTools(Thread), ToolJson);
        foreach (var configure in _mcp)
            configure(mcp);

        var app = builder.Build();
        app.MapMcp();
        await app.StartAsync(cancellation);
        _app = app;
        return new Uri(app.Urls.First());
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not { } app)
            return;
        _app = null;
        Thread.Close();
        await app.StopAsync();
        await app.DisposeAsync();
    }

    // The default lifetime takes SIGINT and SIGTERM from the app and only stops a host nothing waits on.
    sealed class AppLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    static JsonSerializerOptions CreateToolJson()
    {
        var json = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions);
        json.TypeInfoResolverChain.Insert(0, McpJsonContext.Default);
        return json;
    }
}
