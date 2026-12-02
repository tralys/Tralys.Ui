using System.Runtime.CompilerServices;
using Tralys.Ui.Gallery;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Demo.Tests;

public sealed class GalleryAllocationTests
{
    [Test]
    public async Task Stepping_back_and_forth_between_two_stories_allocates_nothing_once_warm()
    {
        var model = new GalleryModel("Button.Active", false, null) { OpenLink = static _ => { } };
        using var driver = UiDriver.Render(
            ui => GalleryShell.Root(ui, model),
            size: new Size(1280, 720)
        );

        var bytes = driver.WorstFrameBytes(static d =>
        {
            d.Press(Key.Down);
            d.Press(Key.Up);
        });

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Opening_a_phones_sheet_picking_a_story_there_and_stepping_allocates_nothing_once_warm()
    {
        var model = new GalleryModel("Button.Active", false, null) { OpenLink = static _ => { } };
        using var driver = UiDriver.Render(
            ui => GalleryShell.Root(ui, model),
            size: new Size(390, 844)
        );
        var browse = driver.Get("stories");
        driver.Tap(browse);
        var rows = new[]
        {
            driver.CentreOf(driver.GetText("Sizes")),
            driver.CentreOf(driver.GetText("Flashing")),
        };
        driver.Press(Key.Escape);
        var picks = new StrongBox<int>();

        var bytes = driver.WorstFrameBytes(
            (browse, rows, picks),
            static (d, s) =>
            {
                d.Tap(s.browse);
                d.Click(s.rows[++s.picks.Value % 2]);
                d.Press(Key.Down);
                d.Press(Key.Up);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(model.Browsing).IsFalse();
        await Assert
            .That(model.Stories[model.Shown].Key)
            .IsEqualTo(picks.Value % 2 == 0 ? "Button.Sizes" : "Button.Flashing");
    }
}
