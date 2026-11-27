using System.Runtime.CompilerServices;

namespace Tralys.Ui;

[FramePath]
internal readonly struct CallSite : IEquatable<CallSite>
{
    public readonly string? File;
    public readonly int Line;
    public readonly UiKey Key;
    public readonly int Occurrence;

    public CallSite(string? file, int line, UiKey key, int occurrence)
    {
        File = file;
        Line = line;
        Key = key;
        Occurrence = occurrence;
    }

    public bool Is(string? file, int line, UiKey key) =>
        Line == line && Key == key && SameFile(File, file);

    public bool IsUnkeyedAt(string? file, int line) =>
        Line == line && !Key.IsKeyed && SameFile(File, file);

    public CallSite WithKey(UiKey key) => new(File, Line, key, Occurrence);

    public bool Equals(CallSite other) =>
        Occurrence == other.Occurrence && Is(other.File, other.Line, other.Key);

    public override bool Equals(object? obj) => obj is CallSite other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Line, Key.GetHashCode(), Occurrence);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static bool SameFile(string? a, string? b) =>
        ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.Ordinal);
}
