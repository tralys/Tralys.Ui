namespace Tralys.Ui.Compare.Tests;

public sealed class PixelScoreTests
{
    const int Width = 96;
    const int Height = 32;

    [Test]
    public async Task ANonTextTint_BesideMaskedText_Flags_AndTheTextDoesNot()
    {
        var text = new Box(4, 8, 30, 16);
        var tint = new Box(60, 8, 24, 16);
        var a = Filled(40, 40, 40);
        var b = Filled(40, 40, 40);
        Paint(a, 8, 12, 20, 2, 220, 220, 220);
        Paint(b, 8, 16, 24, 2, 220, 220, 220);
        Paint(b, (int)tint.X, (int)tint.Y, (int)tint.Width, (int)tint.Height, 80, 40, 40);

        var score = PixelScore.Run(a, b, 0, 0, [text], Tolerances.Zero);

        await Assert.That(score.Clusters.Count).IsEqualTo(1);
        var flagged = score.Clusters[0].Bounds;
        await Assert.That(tint.Intersects(flagged)).IsTrue();
        await Assert.That(text.Intersects(flagged)).IsFalse();
    }

    [Test]
    public async Task AnUnseeableChangeAlongAnEdge_IsFaintOnEdges_AndAcrossAFillIsNot()
    {
        var a = Filled(40, 40, 40);
        Paint(a, 40, 8, 20, 16, 200, 200, 200);
        var edge = Filled(40, 40, 40);
        Paint(edge, 40, 8, 20, 16, 202, 202, 202);
        Paint(edge, 41, 9, 18, 14, 200, 200, 200);
        var fill = Filled(40, 40, 40);
        Paint(fill, 40, 8, 20, 16, 200, 200, 200);
        Paint(fill, 42, 10, 16, 12, 202, 202, 202);

        var alongEdge = PixelScore.Run(a, edge, 0, 0, [], Tolerances.Zero).Clusters;
        var acrossFill = PixelScore.Run(a, fill, 0, 0, [], Tolerances.Zero).Clusters;

        await Assert.That(alongEdge).IsNotEmpty();
        await Assert.That(acrossFill).IsNotEmpty();
        await Assert.That(alongEdge.All(static c => c.FaintOnEdges)).IsTrue();
        await Assert.That(acrossFill.Any(static c => c.FaintOnEdges)).IsFalse();
    }

    [Test]
    public async Task TextOnAGradient_WhoseInkOutnumbersEachShade_ReadsAnInkChangeAsInk()
    {
        var text = new Box(8, 4, 24, 24);
        Frame Drawn(byte red, byte green, byte blue)
        {
            var frame = Filled(0, 0, 0);
            for (var row = 0; row < Height; row++)
                Paint(
                    frame,
                    0,
                    row,
                    Width,
                    1,
                    (byte)(30 + row),
                    (byte)(36 + row),
                    (byte)(45 + row)
                );
            Paint(frame, 12, 8, 2, 16, red, green, blue);
            Paint(frame, 26, 8, 2, 16, red, green, blue);
            return frame;
        }

        var score =
            TextScore.Run(Drawn(220, 220, 220), text, Drawn(220, 120, 60), text)
            ?? throw new InvalidOperationException("The text box lies outside the frame.");

        await Assert.That(score.BackgroundDeltaE).IsEqualTo(0);
        await Assert.That(score.InkDeltaE).IsGreaterThan(0.1);
    }

    static Frame Filled(byte red, byte green, byte blue)
    {
        var frame = new Frame(Width, Height, new byte[Width * Height * 3]);
        Paint(frame, 0, 0, Width, Height, red, green, blue);
        return frame;
    }

    static void Paint(
        Frame frame,
        int x,
        int y,
        int width,
        int height,
        byte red,
        byte green,
        byte blue
    )
    {
        for (var row = y; row < y + height; row++)
        for (var column = x; column < x + width; column++)
        {
            var at = (row * frame.Width + column) * 3;
            frame.Rgb[at] = red;
            frame.Rgb[at + 1] = green;
            frame.Rgb[at + 2] = blue;
        }
    }
}
