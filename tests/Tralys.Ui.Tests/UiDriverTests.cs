using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Fonts;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class UiDriverTests
{
    [Test]
    public async Task A_click_on_a_node_covered_at_its_centre_throws_and_lands_on_it_once_the_cover_leaves_its_centre()
    {
        var cover = new Model { Count = 40 };
        var presses = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 100, height: 100))
            {
                using (
                    ui.Box(
                        position: Position.Absolute,
                        left: 0,
                        top: 0,
                        width: 40,
                        height: 40,
                        onClick: Callback.Of(presses, static c => c.Value++),
                        id: "target"
                    )
                ) { }
                using (
                    ui.Box(
                        position: Position.Absolute,
                        left: 0,
                        top: 0,
                        width: cover.Count,
                        height: 40,
                        background: Color.FromRgb(9, 9, 9)
                    )
                ) { }
            }
        });

        var threw = false;
        try
        {
            driver.Click(driver.Get("target"));
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }
        cover.Count = 15;
        driver.Settle();
        driver.Click(driver.Get("target"));

        await Assert.That(threw).IsTrue();
        await Assert.That(presses.Value).IsEqualTo(1);
    }

    [Test]
    public async Task A_click_by_node_or_by_offset_lands_where_a_turned_and_scaled_parent_draws_the_node()
    {
        var presses = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
            using (
                ui.Box(
                    width: 200,
                    height: 200,
                    margin: new Thickness(300, 50, 0, 0),
                    align: Align.Start,
                    transform: Transform.Rotate(90).Then(Transform.Scale(0.5f)),
                    transformOrigin: Vector2.Zero
                )
            )
            using (
                ui.Box(
                    width: 40,
                    height: 40,
                    margin: new Thickness(100, 20, 0, 0),
                    onClick: Callback.Of(presses, static c => c.Value++),
                    id: "target"
                )
            ) { }
        });

        driver.Click(driver.Get("target"));
        driver.Click(driver.Get("target"), new Vector2(5, 35));

        await Assert.That(presses.Value).IsEqualTo(2);
    }

    [Test]
    public async Task A_click_by_node_aims_at_what_shows_of_it_beside_a_scrollers_gutter_not_into_the_gutter()
    {
        var presses = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
            using (
                ui.Box(
                    width: 100,
                    height: 100,
                    overflow: Overflow.ScrollY,
                    gutter: new ScrollGutter(10, GutterMode.Always)
                )
            )
            using (
                ui.Box(
                    position: Position.Absolute,
                    left: 84,
                    top: 0,
                    width: 20,
                    height: 20,
                    onClick: Callback.Of(presses, static c => c.Value++),
                    id: "target"
                )
            ) { }
        });

        driver.Click(driver.Get("target"));

        await Assert.That(presses.Value).IsEqualTo(1);
    }

    [Test]
    public async Task A_click_by_node_lands_inside_what_a_clip_leaves_of_a_sheared_box_where_the_centre_of_its_visible_bounds_lies_on_its_edge()
    {
        var presses = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, padding: new Thickness(20)))
            using (ui.Box(width: 100, height: 100, overflow: Overflow.Clip))
            using (
                ui.Box(
                    position: Position.Absolute,
                    left: 70,
                    top: -50,
                    width: 40,
                    height: 40,
                    transform: Transform.FromMatrix(new Matrix3x2(1, 1, 0, 1, 0, 0)),
                    transformOrigin: Vector2.Zero,
                    onClick: Callback.Of(presses, static c => c.Value++),
                    id: "target"
                )
            ) { }
        });

        driver.Click(driver.Get("target"));

        await Assert.That(presses.Value).IsEqualTo(1);
    }

    [Test]
    public async Task Settling_under_a_held_repeat_button_is_still_busy_as_its_repeats_outlast_the_frames()
    {
        using var driver = UiDriver.Render(static ui => ui.RepeatButton(text: "More", id: "more"));
        driver.Hold(driver.Get("more"), settle: false);

        string? busy = null;
        try
        {
            driver.Settle();
        }
        catch (InvalidOperationException e)
        {
            busy = e.Message;
        }

        await Assert.That(busy).Contains("still busy");
    }

    [Test]
    public async Task A_post_timed_for_the_last_two_frames_of_a_settle_waits_unrun_and_the_view_is_settled()
    {
        var ran = new Counter();
        using var driver = UiDriver.Render(static _ => { });
        var context = driver.View.Context;
        context.Dispatcher.PostAt(
            context.Now + TimeSpan.FromSeconds(9.99),
            Callback.Of(ran, static r => r.Value++)
        );

        driver.Settle();

        await Assert.That(ran.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_test_the_driver_runs_that_fails_fails_with_its_own_exception_not_the_sweeps_after_it()
    {
        var renders = new Counter();
        var failure = new InvalidOperationException("the test's own");
        Exception? thrown = null;
        try
        {
            await UiDriver.Run(
                ui => ui.Text(ui.Format($"{renders.Value++}")),
                _ => Task.FromException(failure)
            );
        }
        catch (Exception e)
        {
            thrown = e;
        }

        await Assert.That(thrown).IsSameReferenceAs(failure);
    }

    [Test]
    public async Task A_test_failing_inside_a_using_driver_keeps_its_own_failure_beside_the_sweeps()
    {
        var renders = new Counter();
        var failure = new InvalidOperationException("the test's own");
        Exception? thrown = null;
        try
        {
            using var driver = UiDriver.Render(ui => ui.Text(ui.Format($"{renders.Value++}")));
            throw failure;
        }
        catch (Exception e)
        {
            thrown = e;
        }

        await Assert
            .That(
                thrown?.InnerException is AggregateException { InnerExceptions: [_, var own] }
                    && own == failure
            )
            .IsTrue();
    }

    [Test]
    public async Task A_focus_from_the_driver_hands_a_throwing_focus_handler_to_on_fault()
    {
        var faults = new List<Exception>();
        using var driver = UiDriver.Render(
            static ui =>
            {
                using (
                    ui.Box(
                        width: 40,
                        height: 40,
                        focusable: true,
                        onFocusChange: Callback<FocusChange>.Of(static _ =>
                            throw new InvalidOperationException()
                        ),
                        id: "target"
                    )
                ) { }
            },
            onFault: faults.Add
        );

        driver.Focus(driver.Get("target"));

        await Assert.That(faults.Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_driver_given_the_apps_fonts_lays_its_text_out_and_draws_it_in_them()
    {
        using var fonts = new FontCollection();
        using var stream = await Assert
            .That(
                typeof(UiDriver).Assembly.GetManifestResourceStream(
                    "Tralys.Ui.Testing.Inter-Regular.otf"
                )
            )
            .IsNotNull();
        using var text = new TextServices(
            fonts,
            fonts.Add(stream),
            new Texels(),
            atlasPageSize: 512
        );

        using var driver = UiDriver.Render(static ui => ui.Text("Hello"), text: text);

        await Assert.That(text.Atlas.MissCount).IsGreaterThan(0);
    }

    sealed class Texels : ITextureFactory
    {
        public WritableTexture CreateWritable(int width, int height) => new Page(width, height);

        sealed class Page(int width, int height) : WritableTexture
        {
            public override int Width => width;

            public override int Height => height;

            public override void Write(
                int x,
                int y,
                int width,
                int height,
                ReadOnlySpan<byte> texels,
                int stride
            ) { }

            public override void Dispose() { }
        }
    }
}
