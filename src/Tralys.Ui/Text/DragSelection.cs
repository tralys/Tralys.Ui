namespace Tralys.Ui;

internal enum DragUnit : byte
{
    Cluster,
    Word,
    All,
}

[FramePath]
internal struct DragSelection
{
    Pointer _pointer;
    int _wordStart;
    int _wordEnd;

    public bool Active { readonly get; private set; }

    public DragUnit Unit { readonly get; private set; }

    public bool ByContact { readonly get; private set; }

    public readonly Pointer Pointer => _pointer;

    public readonly bool Follows(Pointer pointer) => Active && pointer == _pointer;

    public bool Press(int clicks, bool byContact, bool shift)
    {
        ByContact = byContact;
        Unit = clicks switch
        {
            >= 3 => DragUnit.All,
            2 => DragUnit.Word,
            _ => DragUnit.Cluster,
        };
        return Unit == DragUnit.Cluster && shift;
    }

    public void Follow(Pointer pointer)
    {
        Active = true;
        _pointer = pointer;
    }

    public void Stop() => Active = false;

    public (int Anchor, int Caret) Words(int start, int end, bool extend)
    {
        if (!extend)
            (_wordStart, _wordEnd) = (start, end);
        return start < _wordStart ? (_wordEnd, start) : (_wordStart, Math.Max(end, _wordEnd));
    }
}
