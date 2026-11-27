namespace Tralys.Ui.DevTools;

internal struct CharBuffer(int capacity)
{
    char[] _chars = new char[capacity];
    int _length;

    public readonly ReadOnlySpan<char> Chars => _chars.AsSpan(0, _length);

    public readonly TextValue Text => new(_chars, 0, _length);

    public void Set(ReadOnlySpan<char> text)
    {
        if (_chars.Length < text.Length)
            _chars = new char[Math.Max(text.Length, _chars.Length * 2)];
        text.CopyTo(_chars);
        _length = text.Length;
    }

    public void Clear() => _length = 0;
}
