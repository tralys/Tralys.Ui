namespace Tralys.Ui.Compare.Tests;

public sealed class CalibrationTests
{
    [Test]
    public async Task Calibration_over_the_goldens_flags_every_injection_and_nothing_else()
    {
        var goldens = Path.Combine(AppContext.BaseDirectory, "Goldens");
        var staged = Directory.CreateTempSubdirectory("ui-compare-calibration-");
        try
        {
            foreach (
                var layout in Directory.EnumerateFiles(
                    goldens,
                    "*.pointer" + Captures.LayoutExtension,
                    SearchOption.AllDirectories
                )
            )
            {
                var name = Path.GetFileName(layout)[
                    ..^(".pointer" + Captures.LayoutExtension).Length
                ];
                File.Copy(layout, Path.Combine(staged.FullName, name + Captures.LayoutExtension));
                if (
                    Directory
                        .EnumerateFiles(goldens, name + ".dark.png", SearchOption.AllDirectories)
                        .FirstOrDefault() is
                    { } png
                )
                    File.Copy(png, Path.Combine(staged.FullName, name + ".png"));
            }

            await Assert.That(Calibrate.Run(staged.FullName)).IsEqualTo(0);
        }
        finally
        {
            staged.Delete(recursive: true);
        }
    }
}
