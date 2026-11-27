namespace Tralys.Ui;

/// <summary>Has the generator write the record's <c>Same</c>, and one comparer per reader named here, each over the
/// fields whose <see cref="ReadsAttribute"/> names it.</summary>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
sealed class ComparedAttribute(params string[] readers) : Attribute
{
    public string[] Readers { get; } = readers;
}

/// <summary>The readers of a <see cref="ComparedAttribute"/> record that use this field; none, for a field only
/// <c>Same</c> compares.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
sealed class ReadsAttribute(params string[] readers) : Attribute
{
    public string[] Readers { get; } = readers;
}
