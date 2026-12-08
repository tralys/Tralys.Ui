using System.Buffers.Binary;
using System.Text;

namespace Tralys.Ui.Fonts.Tests;

public sealed class KerningTests
{
    [Test]
    public async Task AGposClassPair_PullsTheSecondGlyphIn()
    {
        using var fonts = new TestFonts();

        var (advance, x) = SecondGlyph(fonts.Inter, "AV");

        // Inter kerns A V by -140 of 2048 units through PairPos format 2.
        await Assert.That(x).IsEqualTo(advance - 140 * 64 / 2048f);
    }

    [Test]
    public async Task AGposGlyphPair_PullsTheSecondGlyphIn()
    {
        using var fonts = new TestFonts();

        var (advance, x) = SecondGlyph(fonts.Inter, "F.");

        // Inter kerns F period by -69 of 2048 units through PairPos format 1.
        await Assert.That(x).IsEqualTo(advance - 69 * 64 / 2048f);
    }

    [Test]
    public async Task AKernTablePair_PullsTheSecondGlyphIn_WhenTheFaceHasNoGpos()
    {
        var face = new FakeFace(KernTable(left: 1, right: 22, value: -100), unitsPerEm: 1000);
        using var collection = new FontCollection(new FakeBackend(face));
        var font = collection.Add(ReadOnlyMemory<byte>.Empty);

        var (advance, x) = SecondGlyph(font, "AV", size: 10f);

        await Assert.That(advance).IsEqualTo(10f);
        await Assert.That(x).IsEqualTo(9f);
    }

    [Test]
    public async Task AGposPairOnlyLatinsKernFeatureReaches_PullsTheSecondGlyphIn()
    {
        var gpos = Gpos(left: 1, right: 22, value: -100);
        var face = new FakeFace([], unitsPerEm: 1000, gpos: gpos);
        using var collection = new FontCollection(new FakeBackend(face));
        var font = collection.Add(ReadOnlyMemory<byte>.Empty);

        var (advance, x) = SecondGlyph(font, "AV", size: 10f);

        await Assert.That(x).IsEqualTo(advance - 1f);
    }

    [Test]
    public async Task AGposPairDfltAndLatnEachKernInALookupOfItsOwn_PullsTheSecondGlyphInOnce()
    {
        var gpos = Gpos(
            left: 1,
            right: 22,
            value: -100,
            dfltLeft: 1,
            dfltRight: 22,
            dfltValue: -100,
            latnAlso: 0
        );
        var face = new FakeFace([], unitsPerEm: 1000, gpos: gpos);
        using var collection = new FontCollection(new FakeBackend(face));
        var font = collection.Add(ReadOnlyMemory<byte>.Empty);

        var (advance, x) = SecondGlyph(font, "AV", size: 10f);

        await Assert.That(x).IsEqualTo(advance - 1f);
    }

    [Test]
    public async Task AnEmWideGlyph_AdvancesExactlyItsPixelSize()
    {
        using var fonts = new TestFonts();

        var face = fonts.Collection.Resolve(fonts.Cjk, new Rune('你'), out var glyph);

        await Assert.That(face.GetAdvance(glyph, 12f)).IsEqualTo(12f);
    }

    static (float Advance, float X) SecondGlyph(Font font, string pair, float size = 64f)
    {
        var layout = new TextLayout();
        TestFonts.SetText(font, pair, size, Color.FromRgb(255, 255, 255), layout);

        var first = font.Collection.Resolve(font, new Rune(pair[0]), out var glyph);
        return (first.GetAdvance(glyph, size), layout.Glyphs[1].X);
    }

    static byte[] KernTable(int left, int right, short value)
    {
        byte[] table =
        [
            0,
            0,
            0,
            1,
            0,
            0,
            0,
            20,
            0,
            1,
            0,
            1,
            0,
            6,
            0,
            0,
            0,
            0,
            (byte)(left >> 8),
            (byte)left,
            (byte)(right >> 8),
            (byte)right,
            (byte)(value >> 8),
            (byte)value,
        ];
        return table;
    }

    static byte[] Gpos(
        int left,
        int right,
        short value,
        int dfltLeft = 20,
        int dfltRight = 15,
        short dfltValue = -50,
        ushort latnAlso = 1
    )
    {
        ushort[] header = [1, 0, 10, 48, 76];
        ushort[] scripts = [2, 0x4446, 0x4C54, 14, 0x6C61, 0x746E, 26];
        ushort[] dflt = [4, 0, 0, 0xFFFF, 1, 0];
        ushort[] latn = [4, 0, 0, 0xFFFF, 1, 1];
        ushort[] features = [2, 0x6B65, 0x726E, 14, 0x6B65, 0x726E, 20, 0, 1, 1, 0, 2, 0, latnAlso];
        ushort[] lookups = [2, 6, 38];
        ushort[] words =
        [
            .. header,
            .. scripts,
            .. dflt,
            .. latn,
            .. features,
            .. lookups,
            .. PairLookup(left, right, value),
            .. PairLookup(dfltLeft, dfltRight, dfltValue),
        ];
        var table = new byte[words.Length * 2];
        for (var i = 0; i < words.Length; i++)
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), words[i]);
        return table;
    }

    static ushort[] PairLookup(int left, int right, short value) =>
        [2, 0, 1, 8, 1, 18, 4, 0, 1, 12, 1, (ushort)right, (ushort)value, 1, 1, (ushort)left];
}
