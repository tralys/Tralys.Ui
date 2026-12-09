using System.Numerics;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class CanvasTests
{
    [Test]
    public async Task A_canvas_repaints_only_on_its_state_or_a_read_while_drawing()
    {
        var model = new Model { Name = "n" };
        var tint = new Model();
        var draws = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box())
            {
                ui.Canvas(
                    state: new Gauge(model, draws, tint.Count),
                    draw: Gauge.Draw,
                    width: 20,
                    height: 20
                );
                ui.Label(model: model);
            }
        });
        var before = draws.Value;

        model.Name = "unrelated";
        driver.Frame();
        await Assert.That(draws.Value).IsEqualTo(before);

        model.Count = 3;
        driver.Frame();
        await Assert.That(draws.Value).IsEqualTo(before + 1);
        await Assert.That(driver.Stats.Renders).IsEqualTo(0);

        tint.Count = 1;
        driver.Frame();
        await Assert.That(draws.Value).IsEqualTo(before + 2);
    }

    [Test]
    public async Task A_canvas_is_hit_on_what_it_drew_and_not_across_its_bounds()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
                ui.Canvas(state: 0, draw: RingAndDisc, width: 100, height: 40, id: "canvas");
        });

        await Assert.That(HitAt(driver, 20, 20)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 2, 2)).IsNull();
        await Assert.That(HitAt(driver, 52, 20)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 70, 20)).IsNull();
        await Assert.That(HitAt(driver, 51, 1)).IsNull();
    }

    [Test]
    public async Task A_canvas_hit_test_that_throws_reports_the_fault_and_takes_no_hit()
    {
        var faults = new List<Exception>();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(align: Align.Start))
                    ui.Canvas(
                        state: 0,
                        draw: RingAndDisc,
                        hitTest: static (_, _, _) => throw new InvalidOperationException("hit"),
                        width: 100,
                        height: 40,
                        id: "canvas"
                    );
            },
            onFault: faults.Add
        );

        var hit = HitAt(driver, 20, 20);

        await Assert.That(hit).IsNull();
        await Assert.That(faults.Select(static f => f.Message).Distinct()).IsEquivalentTo(["hit"]);
    }

    [Test]
    public async Task A_canvas_whose_draw_threw_before_a_read_draws_again_when_that_read_changes()
    {
        var first = new Model();
        var second = new Model();
        var draws = new Counter();
        var tripwire = new Tripwire();
        using var driver = UiDriver.Render(
            ui =>
                ui.Canvas(
                    state: new TwoReads(first, second, tripwire, draws),
                    draw: TwoReads.Draw,
                    width: 20,
                    height: 20
                ),
            onFault: static _ => { }
        );

        tripwire.Fails = true;
        first.Count = 1;
        driver.Frame();
        tripwire.Fails = false;
        var before = draws.Value;
        second.Count = 1;
        driver.Frame();

        await Assert.That(draws.Value).IsEqualTo(before + 1);
    }

    [Test]
    public async Task A_canvas_is_not_hit_where_a_clip_cut_away_what_it_drew()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
                ui.Canvas(state: 0, draw: Clipped, width: 200, height: 100, id: "canvas");
        });

        await Assert.That(HitAt(driver, 20, 20)).IsNull();
        await Assert.That(HitAt(driver, 80, 20)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 20, 80)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 104, 4)).IsNull();
        await Assert.That(HitAt(driver, 150, 50)).IsEqualTo("canvas");
    }

    static readonly CanvasDraw<int> Clipped = static (dc, _, info) =>
    {
        var ink = Color.FromRgb(9, 9, 9);
        dc.PushClip(new Rect(50, 0, 50, 50));
        dc.DrawRectangle(ink, new Rect(0, 0, 100, 50));
        dc.Pop();
        dc.DrawRectangle(ink, new Rect(0, 50, 100, 50));
        var disc = info.Path();
        disc.AddEllipse(new Rect(100, 0, 100, 100));
        dc.PushClip(disc);
        dc.DrawRectangle(ink, new Rect(100, 0, 100, 100));
        dc.Pop();
    };

    static readonly CanvasDraw<int> RingAndDisc = static (dc, _, _) =>
    {
        var ink = Color.FromRgb(9, 9, 9);
        dc.DrawEllipse(new Rect(0, 0, 40, 40), ink, 0, default);
        dc.DrawBox(new Rect(50, 0, 40, 40), new CornerRadius(20), new Thickness(10), default, ink);
    };

    [Test]
    public async Task A_drawn_path_is_hit_on_its_fill_and_its_stroke_and_not_across_the_rest_of_its_bounds()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
                ui.Canvas(state: 0, draw: WedgeAndHook, width: 220, height: 100, id: "canvas");
        });

        await Assert.That(HitAt(driver, 20, 20)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 80, 80)).IsNull();
        await Assert.That(HitAt(driver, 121, 50)).IsEqualTo("canvas");
        await Assert.That(HitAt(driver, 140, 70)).IsNull();
    }

    static readonly CanvasDraw<int> WedgeAndHook = static (dc, _, info) =>
    {
        var ink = Color.FromRgb(9, 9, 9);
        var wedge = info.Path();
        wedge.MoveTo(new Vector2(0, 0));
        wedge.LineTo(new Vector2(100, 0));
        wedge.LineTo(new Vector2(0, 100));
        wedge.Close();
        dc.DrawPath(wedge, ink, default);
        var hook = info.Path();
        hook.MoveTo(new Vector2(120, 0));
        hook.LineTo(new Vector2(120, 100));
        hook.LineTo(new Vector2(220, 100));
        dc.DrawPath(hook, default, new Pen(ink, 4));
    };

    [Test]
    public async Task A_drawn_box_rounds_its_hole_by_its_radius_less_its_thicker_border_and_caps_a_radius_at_half_its_narrower_side()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
                ui.Canvas(state: 0, draw: FrameAndBar, width: 140, height: 100, id: "canvas");
        });

        await Assert.That(HitAt(driver, 3, 9)).IsNull();
        await Assert.That(HitAt(driver, 105, 9)).IsEqualTo("canvas");
    }

    static readonly CanvasDraw<int> FrameAndBar = static (dc, _, _) =>
    {
        var ink = Color.FromRgb(9, 9, 9);
        dc.DrawBox(
            new Rect(0, 0, 100, 100),
            new CornerRadius(10),
            new Thickness(2, 8, 2, 8),
            default,
            ink
        );
        dc.DrawBox(new Rect(100, 0, 40, 100), new CornerRadius(30), default, ink, default);
    };

    static string? HitAt(UiDriver driver, float x, float y) =>
        driver.View.HitTest(new Vector2(x, y))?.Id;
}

/// <summary>Reads its first model's count, throws while its tripwire is set, then draws a bar as long as its second
/// model's count.</summary>
internal readonly record struct TwoReads(
    Model First,
    Model Second,
    Tripwire Tripwire,
    Counter Draws
)
{
    public static readonly CanvasDraw<TwoReads> Draw = static (dc, reads, info) =>
    {
        _ = reads.First.Count;
        if (reads.Tripwire.Fails)
            throw new InvalidOperationException("The draw failed.");
        reads.Draws.Value++;
        dc.DrawRectangle(
            Color.FromRgb(1, 1, 1),
            new Rect(0, 0, reads.Second.Count + 1, info.Size.Height)
        );
    };
}

/// <summary>Draws a bar as long as its model's count, which it reads while drawing.</summary>
internal readonly record struct Gauge(Model Model, Counter Draws, int Tint)
{
    public static readonly CanvasDraw<Gauge> Draw = static (dc, gauge, info) =>
    {
        gauge.Draws.Value++;
        dc.DrawRectangle(
            Color.FromRgb((byte)gauge.Tint, 0, 0),
            new Rect(0, 0, gauge.Model.Count, info.Size.Height)
        );
        dc.DrawLine(Vector2.Zero, new Vector2(info.Size.Width, 0), 1, Color.FromRgb(1, 1, 1));
    };
}
