using Tralys.Ui.Fonts;

namespace Tralys.Ui;

[FramePath]
internal struct MaskedDisplay
{
    const char Bullet = '\u2022';

    int _version = -1;
    bool _masked;
    char[] _bullets = [];
    int[] _stops = [];
    int _stopCount;

    public MaskedDisplay() { }

    public void Show(TextEditor editor, TextBuffer display, bool masked)
    {
        if (_version == editor.Version && masked == _masked)
            return;
        var text = editor.Text;
        _version = editor.Version;
        _masked = masked;
        if (!masked)
        {
            display.SetText(text);
            return;
        }
        SharedArrays<int>.Reserve(ref _stops, text.Length + 1);
        SharedArrays<char>.Reserve(ref _bullets, text.Length);
        var count = 0;
        for (
            var index = 0;
            index < text.Length;
            index = TextClusters.Next(text, index, text.Length)
        )
        {
            _stops[count] = index;
            _bullets[count++] = Bullet;
        }
        _stops[count] = text.Length;
        _stopCount = count + 1;
        display.SetText(_bullets.AsSpan(0, count));
    }

    public readonly int ToDisplay(int index)
    {
        if (!_masked)
            return index;
        var low = 0;
        var high = _stopCount - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >> 1;
            if (_stops[middle] <= index)
                low = middle;
            else
                high = middle - 1;
        }
        return low;
    }

    public readonly int FromDisplay(int index) =>
        _masked ? _stops[Math.Clamp(index, 0, _stopCount - 1)] : index;

    public void Release()
    {
        SharedArrays<int>.Release(ref _stops);
        SharedArrays<char>.Release(ref _bullets);
        _version = -1;
        _masked = false;
        _stopCount = 0;
    }
}
