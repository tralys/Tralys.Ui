namespace Tralys.Ui.Compare.Tests;

public sealed class NoiseTests
{
    [Test]
    public async Task A_noise_file_measuring_one_scope_takes_the_other_from_the_embedded_noise()
    {
        using var scratch = new Scratch();
        List<(string Label, string Dir)> runs = [];
        foreach (var run in (string[])["first", "second"])
        {
            var dir = scratch.Path(run);
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, "route" + Captures.LayoutExtension),
                Layouts.OneBox
            );
            runs.Add((run, dir));
        }
        var noise = scratch.Path("noise.json");
        NoiseCommand.Run(scratch.Path("out.json"), noise, "repeat", null, null, runs);

        var measured = Tolerances.FromNoise(noise);
        var embedded = Tolerances.FromEmbeddedNoise();

        await Assert
            .That(
                (
                    measured.DriverDeltaE,
                    measured.DriverSsim,
                    measured.DriverInkDeltaE,
                    measured.DriverBlurSsim
                )
            )
            .IsEqualTo(
                (
                    embedded.DriverDeltaE,
                    embedded.DriverSsim,
                    embedded.DriverInkDeltaE,
                    embedded.DriverBlurSsim
                )
            );
    }
}
