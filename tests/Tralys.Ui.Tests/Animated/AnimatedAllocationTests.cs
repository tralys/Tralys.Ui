using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class AnimatedAllocationTests
{
    [Test]
    public async Task An_overflowing_marquee_whose_width_changes_every_frame_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Marquee(width: 100 + model.Count % 3 * 20))
            using (ui.Box(width: 300, height: 10)) { }
        });

        var bytes = driver.WorstFrameBytes(
            model,
            static (d, m) =>
            {
                m.Count++;
                d.Frame(0.1f);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_progress_bar_and_ring_whose_value_steps_every_frame_allocate_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                ui.Progress(value: model.Count, width: 300);
                using (ui.CircularProgress(value: model.Count, width: 40, height: 40)) { }
            }
        });

        var bytes = driver.WorstFrameBytes(
            model,
            static (d, m) =>
            {
                m.Count = (m.Count + 1) % 101;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }
}
