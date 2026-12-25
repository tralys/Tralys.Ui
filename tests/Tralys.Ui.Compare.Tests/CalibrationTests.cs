namespace Tralys.Ui.Compare.Tests;

public sealed class CalibrationTests
{
    [Test]
    public async Task Calibration_over_the_goldens_flags_every_injection_and_nothing_else()
    {
        var goldens = Path.Combine(AppContext.BaseDirectory, "Goldens");
        using var staged = new Scratch();
        foreach (
            var layout in Directory.EnumerateFiles(
                goldens,
                "*.pointer" + Captures.LayoutExtension,
                SearchOption.AllDirectories
            )
        )
        {
            var name = Path.GetFileName(layout)[..^(".pointer" + Captures.LayoutExtension).Length];
            File.Copy(layout, staged.Path(name + Captures.LayoutExtension));
            if (
                Directory
                    .EnumerateFiles(goldens, name + ".dark.png", SearchOption.AllDirectories)
                    .FirstOrDefault() is
                { } png
            )
                File.Copy(png, staged.Path(name + ".png"));
        }

        await Assert.That(Calibrate.Run(staged.Root)).IsEqualTo(0);
    }

    [Test]
    [Arguments((byte)0, (byte)120, (byte)255)]
    [Arguments((byte)0, (byte)0, (byte)0)]
    public async Task Calibration_tints_a_thin_bar_or_past_a_black_one_and_moves_only_what_draws(
        byte barR,
        byte barG,
        byte barB
    )
    {
        using var staged = new Scratch();
        var (width, height) = (120, 80);
        var rgb = new byte[width * height * 3];
        void Fill(int x, int y, int w, int h, byte r, byte g, byte b)
        {
            for (var row = y; row < y + h; row++)
            for (var column = x; column < x + w; column++)
            {
                var at = (row * width + column) * 3;
                (rgb[at], rgb[at + 1], rgb[at + 2]) = (r, g, b);
            }
        }
        Fill(0, 0, width, height, 30, 30, 34);
        Fill(63, 13, 8, 8, 230, 230, 230);
        Fill(10, 60, 40, 2, barR, barG, barB);
        new Frame(width, height, rgb).SavePng(staged.Path("bar.png"));
        File.WriteAllText(
            staged.Path("bar" + Captures.LayoutExtension),
            """
            {"view":{"width":120,"height":80,"scale":1},"nodes":[
            {"path":"Box[0]","x":0,"y":0,"width":120,"height":80},
            {"path":"Box[0]/EditableText[0]","x":10,"y":10,"width":40,"height":14},
            {"path":"Box[0]/Icon[1]/Text[0]","x":60,"y":10,"width":14,"height":14,"text":""},
            {"path":"Box[0]/Box[2]","x":10,"y":50,"width":100,"height":20},
            {"path":"Box[0]/Box[2]/Box[0]","x":10,"y":60,"width":40,"height":2}
            ],"consume":[]}
            """
        );

        await Assert.That(Calibrate.Run(staged.Root)).IsEqualTo(0);
    }
}
