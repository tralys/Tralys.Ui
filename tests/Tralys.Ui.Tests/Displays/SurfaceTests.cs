using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class SurfaceTests
{
    static readonly Theme Dark = Themes.Dark;

    [Test]
    public async Task A_card_both_selected_and_highlighted_takes_the_highlighted_fill_inside_the_selected_edge()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, gap: 8))
            {
                using (ui.Card(highlighted: true, width: 40, height: 40, id: "lit")) { }
                using (
                    ui.Card(selected: true, highlighted: true, width: 40, height: 40, id: "both")
                ) { }
            }
        });
        var both = driver.Get("both");

        await Assert
            .That((both.Visual.Background, both.Visual.BorderPaint))
            .IsEqualTo(
                (driver.Get("lit").Visual.Background, (Paint)Dark.Color(ColorToken.BorderSelected))
            );
    }

    [Test]
    public async Task A_skeleton_passes_a_click_through()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, onClick: Callback.Of(clicks, static c => c.Value++)))
                ui.Skeleton(width: 100, id: "line");
        });

        driver.Click(driver.Get("line"));

        await Assert.That(clicks.Value).IsEqualTo(1);
    }

    [Test]
    public async Task A_separator_keeps_the_space_its_caller_gives_either_side()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, width: 300))
            {
                ui.Separator(spacing: 4, id: "near");
                using (ui.Box(height: 50))
                    ui.Separator(orientation: Orientation.Vertical, spacing: 0, id: "flush");
            }
        });

        await Assert
            .That((driver.Get("near").Bounds.Height, driver.Get("flush").Bounds.Width))
            .IsEqualTo((9f, 1f));
    }

    [Test]
    public async Task An_empty_state_centres_its_muted_message_under_its_emblem_within_the_measure_and_shows_nothing_without_one()
    {
        var state = new EmptyModel
        {
            Text = "Nothing here yet, so add something to see it in this list.",
        };
        var clicks = new Counter();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Box(
                        direction: Direction.Column,
                        align: Align.Start,
                        width: 600,
                        height: 400,
                        onClick: Callback.Of(clicks, static c => c.Value++),
                        id: "area"
                    )
                )
                {
                    ui.EmptyState(
                        text: state.Text,
                        emblem: "icon",
                        noMatchText: state.NoMatch,
                        searchMiss: state.Miss,
                        backdrop: state.Backdrop,
                        id: "empty"
                    );
                    using (ui.Box(width: 10, height: 10, id: "after")) { }
                }
            },
            textures: new CountingTextures()
        );
        var empty = driver.Get("empty");
        var image = Nodes.Find(empty, NodeKind.Image);
        var message = Nodes.Find(empty, NodeKind.Text);
        var measure = Dark.Dimensions(Density.Pointer).Size(ComponentSize.Sm).Measure;
        var shown = (
            empty.Bounds.Width <= measure,
            message.Env.Color,
            message.Env.TextAlign,
            image.Bounds.Size,
            image.Visual.Opacity,
            message.ViewBounds.Y - image.ViewBounds.Bottom
        );
        driver.Click(message);

        state.Backdrop = true;
        driver.Rerender();
        var fade = Kids.Of(driver.Get("empty"))[0];
        var backdrop = (
            fade.ViewBounds.X - driver.Get("empty").ViewBounds.X,
            fade.ViewBounds.Bottom - driver.Get("empty").ViewBounds.Bottom,
            fade.Visual.Background.Kind
        );

        state.Miss = true;
        driver.Rerender();
        var missWithout = driver.Get("after").ViewBounds.Y;
        state.NoMatch = "No match";
        driver.Rerender();
        var miss = (
            driver.GetText("No match") is not null,
            driver.Get("empty").Any(static n => n.Kind == NodeKind.Image)
        );
        state.Miss = false;
        state.Text = "";
        driver.Rerender();

        await Assert
            .That(shown)
            .IsEqualTo(
                (
                    true,
                    (Paint)Dark.Color(ColorToken.FgMuted),
                    TextAlign.Center,
                    new Size(72f, 72f),
                    (float?)0.75f,
                    12f
                )
            );
        await Assert.That(clicks.Value).IsEqualTo(1);
        await Assert.That(backdrop).IsEqualTo((-40f, 24f, PaintKind.RadialGradient));
        await Assert.That(missWithout).IsEqualTo(0f);
        await Assert.That(miss).IsEqualTo((true, false));
        await Assert.That(driver.Get("after").ViewBounds.Y).IsEqualTo(0f);
    }

    sealed class EmptyModel
    {
        public string Text = "";
        public string? NoMatch;
        public bool Miss;
        public bool Backdrop;
    }
}
