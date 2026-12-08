using System.Numerics;
using Tralys.Ui.Rendering;
using static Tralys.Ui.Bgfx.Tests.TestColors;

namespace Tralys.Ui.Bgfx.Tests;

[NotInParallel(GpuDevice.Key)]
public sealed class PathGpuTests
{
    [Test]
    public async Task AFilledPath_FadesOverOnePixelCentredOnEachEdge_HolesIncluded()
    {
        using var gpu = new GpuDevice();
        var path = new PathBuilder();
        path.AddRectangle(Rect.FromEdges(8.5f, 8.5f, 55.5f, 55.5f));
        path.AddRectangle(Rect.FromEdges(24.5f, 24.5f, 39.5f, 39.5f));

        var frame = gpu.Render(64, 64, dc => dc.DrawPath(path, White, default));

        await Assert.That(frame[7, 32]).IsEqualTo(Pixel.Clear);
        await Assert.That(frame[8, 32].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
        await Assert.That(frame[9, 32]).IsEqualTo(Pixel.Opaque(White));
        await Assert.That(frame[23, 32]).IsEqualTo(Pixel.Opaque(White));
        await Assert.That(frame[24, 32].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
        await Assert.That(frame[25, 32]).IsEqualTo(Pixel.Clear);
    }

    [Test]
    public async Task AFillBandOfAFewMillionthsOfAPixel_StillCoversTheRowItSnapsOnto()
    {
        using var gpu = new GpuDevice();
        var halfSnap = 20.5f + 1f / 512;
        var path = new PathBuilder();
        path.MoveTo(new Vector2(8, 4));
        path.LineTo(new Vector2(56, 4));
        path.LineTo(new Vector2(56, MathF.BitIncrement(halfSnap)));
        path.LineTo(new Vector2(56, 60));
        path.LineTo(new Vector2(8, 60));
        path.LineTo(new Vector2(8, MathF.BitDecrement(halfSnap)));
        path.Close();

        var frame = gpu.Render(64, 64, dc => dc.DrawPath(path, White, default));

        for (var x = 12; x < 52; x++)
            await Assert.That(frame[x, 20]).IsEqualTo(Pixel.Opaque(White));
    }

    [Test]
    public async Task AFillSlitToAPointAndBack_LeavesNoSeam()
    {
        using var gpu = new GpuDevice();
        var slit = new PathBuilder();
        slit.MoveTo(new Vector2(8, 8));
        slit.LineTo(new Vector2(56, 8));
        slit.LineTo(new Vector2(56, 56));
        slit.LineTo(new Vector2(32, 56));
        slit.LineTo(new Vector2(32, 16));
        slit.LineTo(new Vector2(32, 56));
        slit.LineTo(new Vector2(8, 56));
        slit.Close();

        var frame = gpu.Render(64, 64, dc => dc.DrawPath(slit, HalfWhite, default));

        var plain = frame[20, 40];
        var worst = 0;
        for (var y = 24; y < 52; y++)
        for (var x = 30; x < 34; x++)
            worst = Math.Max(worst, frame[x, y].DistanceTo(plain));
        await Assert.That(worst).IsLessThanOrEqualTo(2);
    }

    [Test]
    public async Task ASharpBevel_FadesOverOnePixelAcrossItsCut()
    {
        using var gpu = new GpuDevice();
        var lean = new Vector2(MathF.Sin(MathF.PI / 12), MathF.Cos(MathF.PI / 12));
        var tip = new Vector2(32, 10.75f + 8 * lean.X);
        var vee = new PathBuilder();
        vee.MoveTo(tip + new Vector2(-lean.X, lean.Y) * 40);
        vee.LineTo(tip);
        vee.LineTo(tip + lean * 40);

        var frame = gpu.Render(
            64,
            64,
            dc => dc.DrawPath(vee, default, new Pen(White, 16, PenLineJoin.Bevel))
        );

        await Assert
            .That(frame[32, 10].DistanceTo(new Pixel(64, 64, 64, 255)))
            .IsLessThanOrEqualTo(8)
            .Because("its centre lies a quarter pixel outside the cut");
        await Assert.That(frame[32, 11]).IsEqualTo(Pixel.Opaque(White));
    }

    [Test]
    public async Task ATriangleCap_FadesOverOnePixelAcrossItsSides()
    {
        using var gpu = new GpuDevice();
        var line = new PathBuilder();
        line.MoveTo(new Vector2(8, 32.35355f));
        line.LineTo(new Vector2(40, 32.35355f));

        var frame = gpu.Render(
            64,
            64,
            dc => dc.DrawPath(line, default, new Pen(White, 16, EndLineCap: PenLineCap.Triangle))
        );

        await Assert
            .That(frame[44, 28].DistanceTo(new Pixel(64, 64, 64, 255)))
            .IsLessThanOrEqualTo(8)
            .Because("its centre lies a quarter pixel outside the cap's upper side");
    }

    [Test]
    public async Task AClosedFigureTurningBackAtItsStart_FadesAlongBothEdges()
    {
        using var gpu = new GpuDevice();
        var flat = Segment(32);
        flat.Close();

        var frame = gpu.Render(64, 64, dc => dc.DrawPath(flat, default, new Pen(White, 5)));

        await Assert.That(frame[32, 29].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
        await Assert.That(frame[32, 34].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
    }

    [Test]
    public async Task AStrokeTurningAlmostStraightBack_CoversItsCoreEvenly()
    {
        using var gpu = new GpuDevice();
        var path = Segment(32);
        path.LineTo(new Vector2(8, 33));

        var frame = gpu.Render(64, 64, dc => dc.DrawPath(path, default, new Pen(HalfWhite, 8)));

        var first = frame[12, 30];
        var worst = 0;
        for (var y = 30; y <= 33; y++)
        for (var x = 12; x <= 52; x++)
            worst = Math.Max(worst, frame[x, y].DistanceTo(first));
        await Assert.That(worst).IsLessThanOrEqualTo(2);
    }

    [Test]
    public async Task ACombinedPath_FadesOverOnePixelCentredOnEachEdgeOfTheCombination()
    {
        using var gpu = new GpuDevice();

        var frame = gpu.Render(
            64,
            64,
            dc =>
                dc.DrawPath(
                    Combined(
                        GeometryCombineMode.Exclude,
                        Rect.FromEdges(8.5f, 8.5f, 55.5f, 55.5f),
                        Rect.FromEdges(24.5f, 24.5f, 39.5f, 39.5f)
                    ),
                    White,
                    default
                )
        );

        await Assert.That(frame[7, 32]).IsEqualTo(Pixel.Clear);
        await Assert.That(frame[8, 32].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
        await Assert.That(frame[9, 32]).IsEqualTo(Pixel.Opaque(White));
        await Assert.That(frame[23, 32]).IsEqualTo(Pixel.Opaque(White));
        await Assert.That(frame[24, 32].DistanceTo(Pixel.Half)).IsLessThanOrEqualTo(8);
        await Assert.That(frame[25, 32]).IsEqualTo(Pixel.Clear);
    }

    static PathBuilder Combined(GeometryCombineMode mode, Rect first, Rect second)
    {
        var a = new PathBuilder();
        a.AddRectangle(first);
        var b = new PathBuilder();
        b.AddRectangle(second);
        a.Combine(b, mode);
        return a;
    }

    static PathBuilder Segment(float y)
    {
        var path = new PathBuilder();
        path.MoveTo(new Vector2(8, y));
        path.LineTo(new Vector2(56, y));
        return path;
    }
}
