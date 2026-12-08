using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using FreeType.Net;
using static FreeType.Net.FT;

namespace Tralys.Ui.Fonts;

sealed unsafe class FreeTypeFace : IFontFace
{
    const FT_LOAD OutlineFlags =
        FT_LOAD.FT_LOAD_NO_SCALE | FT_LOAD.FT_LOAD_NO_BITMAP | FT_LOAD.FT_LOAD_NO_SVG;

    // A tricky face places its subglyphs by hinting, so it loads at one size and scales back to font units.
    const FT_LOAD HintedFlags = FT_LOAD.FT_LOAD_NO_BITMAP | FT_LOAD.FT_LOAD_NO_SVG;

    const uint Os2Tag = 0x4F532F32;
    const uint FvarTag = 0x66766172;
    const uint WeightAxisTag = 0x77676874;
    const uint TrueTypeVersion = 0x00010000;
    const uint TrueTag = 0x74727565;
    const uint Typ1Tag = 0x74797031;
    const uint OpenTypeTag = 0x4F54544F;
    const uint CollectionTag = 0x74746366;
    const int SfntHeaderSize = 12;
    const int SfntRecordSize = 16;

    readonly FreeTypeBackend _backend;
    readonly ReadOnlyMemory<byte> _fontData;
    readonly int _directory;
    readonly bool _tricky;
    readonly float _outlineScale = 1f;
    MemoryHandle _pin;
    FT_FaceRec* _face;

    public FreeTypeFace(FreeTypeBackend backend, ReadOnlyMemory<byte> fontData, int faceIndex)
    {
        _backend = backend;
        _fontData = fontData;
        _pin = fontData.Pin();

        FT_FaceRec* face;
        var error = FT_New_Memory_Face(
            backend.Library,
            (byte*)_pin.Pointer,
            new CLong(fontData.Length),
            new CLong(faceIndex),
            &face
        );
        if (error != FT_Error.FT_Err_Ok)
        {
            _pin.Dispose();
            FreeTypeError.Check(error, nameof(FT_New_Memory_Face));
        }

        if (!FT_IS_SCALABLE(face))
        {
            FT_Done_Face(face);
            _pin.Dispose();
            throw new ArgumentException("The face has no outlines to scale.", nameof(fontData));
        }

        _face = face;
        _tricky = FT_IS_TRICKY(face);
        _directory = FindDirectory(fontData.Span, faceIndex);
        FamilyName = Marshal.PtrToStringUTF8((nint)face->family_name) ?? string.Empty;
        IsItalic = (face->style_flags.Value & (nint)FT_STYLE_FLAG.FT_STYLE_FLAG_ITALIC) != 0;
        UnitsPerEm = face->units_per_EM;
        Metrics = new FaceMetrics(
            face->ascender,
            -face->descender,
            face->height - face->ascender + face->descender,
            -face->underline_position,
            face->underline_thickness
        );
        if (_tricky)
        {
            var size = GlyphAtlas.EmSize * 64f;
            error = FT_Set_Char_Size(face, new CLong(0), new CLong((nint)size), 0, 0);
            if (error != FT_Error.FT_Err_Ok)
            {
                FT_Done_Face(face);
                _face = null;
                _pin.Dispose();
                FreeTypeError.Check(error, nameof(FT_Set_Char_Size));
            }
            _outlineScale = UnitsPerEm / size;
        }
        var os2 = GetTable(Os2Tag).Span;
        var instanceWeight = InstanceWeight(GetTable(FvarTag).Span, faceIndex >> 16);
        Weight =
            instanceWeight > 0 ? instanceWeight
            : os2.Length >= 6
                ? Math.Clamp((int)BinaryPrimitives.ReadUInt16BigEndian(os2[4..]), 1, 1000)
            : (face->style_flags.Value & (nint)FT_STYLE_FLAG.FT_STYLE_FLAG_BOLD) != 0 ? 700
            : 400;
    }

    public string FamilyName { get; }

    /// <summary>How many faces the file holds, this one among them.</summary>
    public int FaceCount => (int)_face->num_faces.Value;

    /// <summary>How many named instances the face's variations hold, the default instance among them; none for a face
    /// that does not vary.</summary>
    public int InstanceCount => (int)(_face->style_flags.Value >> 16);

    /// <summary>Whether the face is an sfnt one, TrueType or OpenType, whose tables <see cref="GetTable"/> reads.</summary>
    public bool IsSfnt => _directory >= 0;

    public int Weight { get; }

    public bool IsItalic { get; }

    public int UnitsPerEm { get; }

    public FaceMetrics Metrics { get; }

    public int GetGlyphIndex(Rune rune)
    {
        ObjectDisposedException.ThrowIf(_face == null, this);
        return (int)FT_Get_Char_Index(_face, new CULong((nuint)rune.Value));
    }

    public float GetAdvance(int glyph)
    {
        ObjectDisposedException.ThrowIf(_face == null, this);
        CLong units;
        return
            FT_Get_Advance(_face, (uint)glyph, FT_LOAD.FT_LOAD_NO_SCALE, &units)
            == FT_Error.FT_Err_Ok
            ? units.Value
            : 0f;
    }

    public bool TryReadOutline<TSink>(int glyph, ref TSink sink)
        where TSink : IGlyphOutlineSink, allows ref struct
    {
        ObjectDisposedException.ThrowIf(_face == null, this);
        return FT_Load_Glyph(_face, (uint)glyph, _tricky ? HintedFlags : OutlineFlags)
                == FT_Error.FT_Err_Ok
            && _face->glyph->format == FT_Glyph_Format.FT_GLYPH_FORMAT_OUTLINE
            && _face->glyph->outline.n_contours > 0
            && Trace(&_face->glyph->outline, _outlineScale, ref sink);
    }

    [FramePath]
    static bool Trace<TSink>(FT_Outline* outline, float scale, ref TSink sink)
        where TSink : IGlyphOutlineSink, allows ref struct
    {
        var points = outline->points;
        var tags = outline->tags;
        var first = 0;
        for (var contour = 0; contour < outline->n_contours; contour++)
        {
            var last = (int)outline->contours[contour];
            if (last < first || last >= outline->n_points)
                return false;

            var start = Point(points, first, scale);
            var limit = last;
            var point = first;
            var tag = tags[first] & 3;
            if (tag == FT_CURVE_TAG_CUBIC)
                return false;

            if (tag != FT_CURVE_TAG_ON)
            {
                if ((tags[last] & 3) == FT_CURVE_TAG_ON)
                {
                    start = Point(points, last, scale);
                    limit--;
                }
                else
                {
                    start = (start + Point(points, last, scale)) / 2;
                }
                point--;
            }

            sink.MoveTo(start);
            while (point < limit)
            {
                point++;
                tag = tags[point] & 3;
                var at = Point(points, point, scale);
                if (tag == FT_CURVE_TAG_ON)
                {
                    sink.LineTo(at);
                    continue;
                }

                if (tag == FT_CURVE_TAG_CUBIC)
                {
                    if (point + 1 > limit || (tags[point + 1] & 3) != FT_CURVE_TAG_CUBIC)
                        return false;

                    var second = Point(points, point + 1, scale);
                    point += 2;
                    sink.CubicTo(at, second, point <= limit ? Point(points, point, scale) : start);
                    continue;
                }

                var control = at;
                var closed = true;
                while (point < limit)
                {
                    point++;
                    tag = tags[point] & 3;
                    at = Point(points, point, scale);
                    if (tag == FT_CURVE_TAG_ON)
                    {
                        sink.QuadraticTo(control, at);
                        closed = false;
                        break;
                    }

                    if (tag == FT_CURVE_TAG_CUBIC)
                        return false;

                    sink.QuadraticTo(control, (control + at) / 2);
                    control = at;
                }

                if (closed)
                    sink.QuadraticTo(control, start);
            }

            first = last + 1;
        }
        return true;
    }

    static Vector2 Point(FT_Vector* points, int index, float scale) =>
        new Vector2(points[index].x.Value, points[index].y.Value) * scale;

    public ReadOnlyMemory<byte> GetTable(uint tag)
    {
        ObjectDisposedException.ThrowIf(_face == null, this);
        if (_directory < 0)
            return default;

        var font = _fontData.Span;
        var count = BinaryPrimitives.ReadUInt16BigEndian(font[(_directory + 4)..]);
        for (var i = 0; i < count; i++)
        {
            var record = _directory + SfntHeaderSize + i * SfntRecordSize;
            if (record > font.Length - SfntRecordSize)
                return default;
            if (BinaryPrimitives.ReadUInt32BigEndian(font[record..]) != tag)
                continue;

            var offset = BinaryPrimitives.ReadUInt32BigEndian(font[(record + 8)..]);
            var length = BinaryPrimitives.ReadUInt32BigEndian(font[(record + 12)..]);
            return offset <= (uint)font.Length && length <= (uint)font.Length - offset
                ? _fontData.Slice((int)offset, (int)length)
                : default;
        }
        return default;
    }

    // FreeType counts named instances from 1, and past fvar's own adds the default instance when fvar lists none.
    static int InstanceWeight(ReadOnlySpan<byte> fvar, int instance)
    {
        if (instance <= 0 || fvar.Length < 16)
            return 0;

        int axes = BinaryPrimitives.ReadUInt16BigEndian(fvar[4..]);
        int axisCount = BinaryPrimitives.ReadUInt16BigEndian(fvar[8..]);
        int axisSize = BinaryPrimitives.ReadUInt16BigEndian(fvar[10..]);
        int instanceCount = BinaryPrimitives.ReadUInt16BigEndian(fvar[12..]);
        int instanceSize = BinaryPrimitives.ReadUInt16BigEndian(fvar[14..]);
        for (var axis = 0; axis < axisCount; axis++)
        {
            var record = axes + axis * axisSize;
            if (record > fvar.Length - 12)
                return 0;
            if (BinaryPrimitives.ReadUInt32BigEndian(fvar[record..]) != WeightAxisTag)
                continue;

            var value =
                instance <= instanceCount
                    ? axes
                        + (long)axisCount * axisSize
                        + (long)(instance - 1) * instanceSize
                        + 4
                        + axis * 4
                    : record + 8;
            if (value > fvar.Length - 4)
                return 0;
            var weight = BinaryPrimitives.ReadInt32BigEndian(fvar[(int)value..]) / 65536f;
            return Math.Clamp((int)MathF.Round(weight), 1, 1000);
        }
        return 0;
    }

    // A WOFF's tables are compressed behind a directory of its own, so it reads as having none.
    static int FindDirectory(ReadOnlySpan<byte> font, int faceIndex)
    {
        if (font.Length < SfntHeaderSize)
            return -1;

        var directory = 0u;
        var signature = BinaryPrimitives.ReadUInt32BigEndian(font);
        if (signature == CollectionTag)
        {
            // The high bits of a FreeType face index name a variation instance.
            var entry = SfntHeaderSize + (faceIndex & 0xFFFF) * sizeof(uint);
            if (entry > font.Length - sizeof(uint))
                return -1;
            directory = BinaryPrimitives.ReadUInt32BigEndian(font[entry..]);
        }
        else if (signature is not (TrueTypeVersion or TrueTag or Typ1Tag or OpenTypeTag))
        {
            return -1;
        }
        return directory <= (uint)(font.Length - SfntHeaderSize) ? (int)directory : -1;
    }

    public void Dispose()
    {
        if (_face == null)
            return;

        FT_Done_Face(_face);
        _face = null;
        _pin.Dispose();
        _backend.Release(this);
    }
}
