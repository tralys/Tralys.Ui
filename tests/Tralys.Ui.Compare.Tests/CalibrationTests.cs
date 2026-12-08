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
}
