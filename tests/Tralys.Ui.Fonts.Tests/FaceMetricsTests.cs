using System.Text;

namespace Tralys.Ui.Fonts.Tests;

public sealed class FaceMetricsTests
{
    [Test]
    public async Task AFace_SetsHalfItsOwnLineGapAboveTheBaseline()
    {
        using var fonts = new FontCollection();
        var lucide = fonts.Add(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "Lucide.ttf"))
        );

        var metrics = lucide.GetMetrics(16f);

        await Assert.That(metrics.Ascent).IsEqualTo(16.72f).Within(1e-3f);
        await Assert
            .That(metrics.Ascent + metrics.Descent + metrics.LineGap)
            .IsEqualTo(18f)
            .Within(1e-4f);
    }

    [Test]
    public async Task AnEmWideGlyph_AdvancesExactlyItsPixelSize()
    {
        using var fonts = new TestFonts();

        var face = fonts.Collection.Resolve(fonts.Cjk, new Rune('你'), out var glyph);

        await Assert.That(face.GetAdvance(glyph, 12f)).IsEqualTo(12f);
    }
}
