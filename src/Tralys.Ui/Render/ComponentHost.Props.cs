namespace Tralys.Ui;

internal abstract partial class ComponentHost
{
    // A store writes into the buffer the current props don't use, so a text it copies is never one it overwrites.
    char[]? _textFront;
    char[]? _textBack;
    int _textUsed;

    internal abstract bool DescribeProps(IPropsVisitor visitor);

    internal TextValue KeepText(TextValue text)
    {
        if (!text.IsBorrowed)
            return text;
        var chars = text.Span;
        if (chars.IsEmpty)
            return "";
        var at = _textUsed;
        _textUsed += chars.Length;
        // Past the buffer's end a text stays borrowed: the store keeps every text again in a buffer that fits them.
        if (_textBack is null || _textBack.Length < _textUsed)
            return text;
        chars.CopyTo(_textBack.AsSpan(at));
        return new TextValue(_textBack, at, chars.Length);
    }

    private protected void BeginKeep() => _textUsed = 0;

    private protected bool GrowKept(out char[]? outgrown)
    {
        outgrown = _textBack;
        if (_textUsed <= (_textBack?.Length ?? 0))
            return false;
        _textBack = SharedArrays<char>.Rent(_textUsed);
        _textUsed = 0;
        return true;
    }

    private protected void EndKeep() => (_textFront, _textBack) = (_textBack, _textFront);

    private protected void ReleaseKept()
    {
        SharedArrays<char>.Release(ref _textFront);
        SharedArrays<char>.Release(ref _textBack);
        _textUsed = 0;
    }

    private protected void WriteDisabled(bool disabled)
    {
        if (!IsMounted)
            return;
        var inherit = Node.Inherit;
        if (inherit.Disabled == disabled)
            return;
        inherit.Disabled = disabled;
        if (Node.WriteInherit(inherit))
            View.Stats.NodeWrites++;
    }
}

internal sealed partial class ComponentHost<TProps>
{
    internal void Store(in TProps props)
    {
        Value = props;
        if (PropsShape<TProps>.Current is not { } shape)
            return;
        BeginKeep();
        shape.Retain(ref Value, new TextKeeper(this));
        if (GrowKept(out var outgrown))
        {
            shape.Retain(ref Value, new TextKeeper(this));
            SharedArrays<char>.Release(ref outgrown);
        }
        EndKeep();
        if (shape.Disabled(in Value) is { } disabled)
            WriteDisabled(disabled);
    }

    internal override bool DescribeProps(IPropsVisitor visitor)
    {
        if (PropsShape<TProps>.Current is not { } shape)
            return false;
        shape.Describe(in Value, visitor);
        return true;
    }
}
