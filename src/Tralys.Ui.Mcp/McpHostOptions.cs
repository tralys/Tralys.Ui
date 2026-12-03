namespace Tralys.Ui.Mcp;

/// <summary>Where an <see cref="McpServerHost"/> listens and how it names itself.</summary>
/// <param name="Port">The port; 0 takes any free one, which the host's start returns.</param>
/// <param name="Name">The server's name, which a client sees when it connects.</param>
/// <param name="Version">The server's version.</param>
/// <param name="Host">The address to listen on; the loopback one by default, so nothing off the machine reaches it.</param>
public sealed record McpHostOptions(
    int Port,
    string Name,
    string Version = "1.0.0",
    string Host = "127.0.0.1"
);
