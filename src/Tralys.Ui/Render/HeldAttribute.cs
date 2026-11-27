namespace Tralys.Ui;

[Flags]
internal enum Holding : byte
{
    Kept = 1,
    Compared = 2,
    Reset = 4,
}

// The analyzers read how a hook holds what the marked type parameter stands for, rather than the hook's name.
[AttributeUsage(AttributeTargets.GenericParameter)]
internal sealed class HeldAttribute(Holding holding) : Attribute
{
    public Holding Holding { get; } = holding;
}
