namespace Tralys.Ui.Compare.Tests;

public sealed class NoiseTests
{
    [Test]
    public async Task A_noise_file_measuring_one_scope_takes_the_other_from_the_embedded_noise()
    {
        var root = Directory.CreateTempSubdirectory("ui-compare-");
        try
        {
            List<(string Label, string Dir)> runs = [];
            foreach (var run in (string[])["first", "second"])
            {
                var dir = Path.Combine(root.FullName, run);
                Directory.CreateDirectory(dir);
                File.WriteAllText(
                    Path.Combine(dir, "route" + Captures.LayoutExtension),
                    """{"view":{"width":400,"height":300,"scale":1},"nodes":[{"path":"Box[0]","x":0,"y":0,"width":400,"height":300}],"consume":[]}"""
                );
                runs.Add((run, dir));
            }
            var noise = Path.Combine(root.FullName, "noise.json");
            NoiseCommand.Run(
                Path.Combine(root.FullName, "out.json"),
                noise,
                "repeat",
                null,
                null,
                runs
            );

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
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
