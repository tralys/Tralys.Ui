using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class DrawCommandStreamTests
{
    [Test]
    public async Task What_the_view_pushes_itself_is_under_view_ahead_of_what_its_nodes_draw()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(width: 10, height: 10, background: Color.FromRgb(9, 9, 9), id: "box"))
                { }
            },
            new Size(50, 50),
            scale: 2
        );

        var lines = driver.Draw().Lines;

        await Assert.That(lines[0]).StartsWith("(view): ");
        await Assert.That(lines[1]).Contains("Box#box: ");
    }

    [Test]
    public async Task A_trace_between_frames_leaves_the_next_frame_to_draw_what_changed()
    {
        var text = new ObservableText();
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(text: text, id: "field", width: 200)
        );
        driver.Focus(driver.Get("field"));

        driver.Type("a", settle: false);
        driver.Draw();

        await Assert.That(() => driver.Frame()).ThrowsNothing();
    }

    [Test]
    public async Task A_trace_between_frames_leaves_the_next_frame_to_move_the_caret()
    {
        var text = new ObservableText();
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(text: text, id: "field", width: 200)
        );
        driver.Focus(driver.Get("field"));
        driver.Type("ab");

        driver.Press(Key.Left, settle: false);
        driver.Draw();

        await Assert.That(() => driver.Frame()).ThrowsNothing();
    }

    [Test]
    public async Task A_rounded_scroll_box_keeping_a_gutter_clips_round_at_its_own_corners_and_square_at_the_gutter()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    width: 120,
                    height: 80,
                    radius: 12,
                    overflow: Overflow.ScrollY,
                    gutter: new ScrollGutter(6, GutterMode.Always),
                    id: "box"
                )
            )
            using (ui.Box(height: 200, shrink: 0)) { }
        });

        var clips = driver
            .Draw()
            .Commands.Where(static c => c.Path.EndsWith("Box#box") && c.Name == "clip")
            .Select(static c => c.Operands);

        await Assert
            .That(clips)
            .IsEquivalentTo(
                ["0,0 120x80 radius 12,12,12,12", "0,0 114x80"],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task A_text_with_a_shadow_draws_its_glyphs_over_their_shadow_and_one_without_draws_none()
    {
        var shadow = new DropShadow(Color.FromRgb(0, 0, 0), 270f, 1f, 8f, 0.9f);
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                ui.Text("Caption", shadow: shadow, id: "caption");
                ui.Text("Plain", id: "plain");
            }
        });

        var lines = driver.Draw().Lines;
        var caption = lines.Where(l => l.Contains("Text#caption")).ToArray();

        await Assert.That(caption.Length).IsEqualTo(2);
        await Assert
            .That(caption[0])
            .Contains("drop-shadow #000000 direction 270 depth 1 blur 8 opacity 0.9");
        await Assert.That(caption[1]).Contains("glyphs");
        await Assert.That(lines.Where(l => l.Contains("Text#plain")).Count()).IsEqualTo(1);
    }
}
