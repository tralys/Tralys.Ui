using System.Text;

namespace Tralys.Ui;

/// <summary>One command of a <see cref="DrawCommandStream"/>: the path of the node drawing it, stepped as
/// <see cref="LayoutEntry.Path"/> is, or <c>(view)</c> for what the view pushes itself; what it does, such as
/// <c>box</c>, <c>glyphs</c> or <c>clip path</c>; and its operands as written, in local space.</summary>
public readonly record struct DrawCommand(string Path, string Name, string Operands)
{
    /// <summary>The command as its line of <see cref="DrawCommandStream.Lines"/>.</summary>
    public override string ToString() =>
        Operands.Length == 0 ? $"{Path}: {Name}" : $"{Path}: {Name} {Operands}";
}

/// <summary>What a view draws: each push and primitive as a line in local space, after the path of the node drawing
/// it. Two streams are equal when every line is. With <see cref="LayoutDump"/>, it is what the goldens hold.</summary>
public sealed class DrawCommandStream : IEquatable<DrawCommandStream>
{
    readonly DrawCommand[] _commands;
    readonly string[] _lines;

    DrawCommandStream(DrawCommand[] commands)
    {
        _commands = commands;
        _lines = new string[commands.Length];
        for (var i = 0; i < commands.Length; i++)
            _lines[i] = commands[i].ToString();
    }

    /// <summary>What <paramref name="view"/> draws as it stands.</summary>
    public static DrawCommandStream Of(UiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var lines = view.Trace();
        var commands = new DrawCommand[lines.Count];
        for (var i = 0; i < commands.Length; i++)
        {
            var (drawer, name, operands) = lines[i];
            commands[i] = new DrawCommand(NodePath.Of(drawer as Node), name, operands);
        }
        return new DrawCommandStream(commands);
    }

    /// <summary>Each command, in the order drawn.</summary>
    public IReadOnlyList<DrawCommand> Commands => _commands;

    public IReadOnlyList<string> Lines => _lines;

    public bool Equals(DrawCommandStream? other) =>
        other is not null && _lines.AsSpan().SequenceEqual(other._lines);

    public override bool Equals(object? obj) => obj is DrawCommandStream other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var line in _lines)
            hash.Add(line, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    public static bool operator ==(DrawCommandStream? a, DrawCommandStream? b) =>
        a is null ? b is null : a.Equals(b);

    public static bool operator !=(DrawCommandStream? a, DrawCommandStream? b) => !(a == b);

    /// <summary>One line each, ending in a line break.</summary>
    public override string ToString()
    {
        var text = new StringBuilder();
        foreach (var line in _lines)
            text.Append(line).Append('\n');
        return text.ToString();
    }
}
