namespace Tralys.Ui;

/// <summary>Where in the code a node was written: the file and line of the call that wrote it, as
/// <see cref="Node.Source"/> reads it. Every node one call writes shares it, the rows a loop or a list writes among
/// them, and a node written again after it unmounted has it again.</summary>
public readonly record struct NodeSource(string? File, int Line);
