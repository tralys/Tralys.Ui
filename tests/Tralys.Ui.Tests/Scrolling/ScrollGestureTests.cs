using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class ScrollGestureTests
{
    static readonly Size View = new(200, 200);

    static readonly string[] Rows = ScrollScenes.Ids("row", 40);

    static UiDriver Feed(ScrollState state, PressMode press = default) =>
        UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Handle = scroll;
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: Overflow.ScrollY,
                        scroll: scroll,
                        height: 200
                    )
                )
                    ScrollScenes.ClickRows(ui, state, Rows, press);
            },
            View
        );

    [Test]
    public async Task A_pan_ends_at_a_move_whose_buttons_lost_its_release()
    {
        var state = new ScrollState();
        using var driver = ScrollScenes.Pane(state);

        var mouse = driver.Hold(driver.Get("pane"));
        mouse.MoveBy(new Vector2(0, -30));
        mouse.LoseRelease();
        driver.Hover(driver.Get("pane"));

        await Assert.That(state.Handle.Offset).IsEqualTo(new Vector2(0, 30));
    }

    [Test]
    public async Task A_pan_ends_when_the_window_loses_the_focus()
    {
        var state = new ScrollState();
        using var driver = ScrollScenes.Pane(state);

        var mouse = driver.Hold(driver.Get("pane"));
        mouse.MoveBy(new Vector2(0, -30));
        driver.WindowFocus(false);
        driver.WindowFocus(true);
        mouse.MoveBy(new Vector2(0, -30));

        await Assert.That(state.Handle.Offset).IsEqualTo(new Vector2(0, 30));
    }

    [Test]
    public async Task A_flick_after_holding_still_coasts_on_from_its_own_speed()
    {
        var state = new ScrollState();
        using var driver = Feed(state);

        var finger = driver.Hold(driver.Get("row2"), PointerKind.Touch, settle: false);
        driver.Frame(2f);
        finger.MoveBy(new Vector2(0, -4), settle: false);
        finger.MoveBy(new Vector2(0, -56), seconds: 0.05f, settle: false);
        finger.Release();

        await Assert.That(state.Handle.Offset.Y).IsGreaterThan(60f);
    }

    [Test]
    [Arguments(PressMode.Release)]
    [Arguments(PressMode.ReleaseOver)]
    public async Task A_tap_stops_a_coast_where_it_is_and_clicks_no_row_that_clicks_on_its_own_or_any_release_over_it(
        PressMode rows
    )
    {
        var state = new ScrollState();
        using var driver = Feed(state, rows);

        driver.Fling(driver.Get("row2"), new Vector2(0, -60), settle: false);
        driver.Frame();
        var coasting = state.Handle.Offset.Y;
        driver.Tap(driver.Get("row4"));

        await Assert.That(coasting).IsGreaterThan(60f);
        await Assert.That(state.Handle.Offset.Y).IsEqualTo(coasting);
        await Assert.That(state.Clicks).IsEmpty();
    }

    [Test]
    public async Task A_tap_in_a_popover_opened_from_a_coasting_list_clicks_there_and_leaves_the_list_coasting()
    {
        var state = new ScrollState();
        var open = new Switches();
        var ok = new Counter();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Handle = scroll;
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: Overflow.ScrollY,
                        scroll: scroll,
                        height: 200
                    )
                )
                {
                    using (
                        ui.Popover(
                            open: open.A,
                            content: Slot.Of(
                                ok,
                                static (ui, c) =>
                                    ui.Button(
                                        text: "OK",
                                        onClick: Callback.Of(c, static c => c.Value++),
                                        id: "ok"
                                    )
                            )
                        )
                    )
                        ui.Text("More");
                    ScrollScenes.ClickRows(ui, state, Rows);
                }
            },
            View
        );

        driver.Fling(driver.Get("row2"), new Vector2(0, -60), settle: false);
        open.A = true;
        driver.Frame();
        var coasting = state.Handle.Offset.Y;
        driver.Tap(driver.Get("ok"));

        await Assert.That(ok.Value).IsEqualTo(1);
        await Assert.That(state.Handle.Offset.Y).IsGreaterThan(coasting);
    }

    [Test]
    public async Task A_wheel_turn_or_a_drag_at_the_edge_over_an_overlay_in_a_list_neither_scrolls_the_list_nor_reaches_its_wheel_handler()
    {
        var state = new ScrollState();
        var wheels = new Counter();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Handle = scroll;
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: Overflow.ScrollY,
                        scroll: scroll,
                        height: 200,
                        onWheel: Handler<WheelEvent>.Of(
                            wheels,
                            static (Counter c, ref WheelEvent e) => c.Value++
                        )
                    )
                )
                {
                    using (ui.Box(height: 200, shrink: 0))
                    using (
                        ui.Overlay(
                            open: true,
                            position: Position.Absolute,
                            left: 0,
                            top: 0,
                            right: 0,
                            bottom: 0
                        )
                    )
                    using (ui.Box(width: 40, height: 20, dragData: "chip", id: "chip")) { }
                    using (ui.Box(height: 800, shrink: 0)) { }
                }
            },
            View
        );
        var chip = driver.CentreOf(driver.Get("chip"));

        driver.Wheel(driver.Get("chip"), new Vector2(0f, -3f));
        var wheeled = state.Handle.Offset.Y;
        var held = driver.Hold(chip);
        held.MoveTo(new Vector2(chip.X, 196f), settle: false);
        driver.Frame(0.1f);
        driver.Frame(0.1f);
        held.Release();

        await Assert.That((wheels.Value, wheeled)).IsEqualTo((0, 0f));
        await Assert.That(state.Handle.Offset.Y).IsEqualTo(0f);
    }

    [Test]
    public async Task A_drag_near_a_scroll_edge_scrolls_steadily_from_the_frame_it_gets_there_until_it_moves_away()
    {
        var state = new ScrollState();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Handle = scroll;
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: Overflow.ScrollY,
                        scroll: scroll,
                        height: 200
                    )
                )
                {
                    using (ui.Box(height: 40, shrink: 0, dragData: "payload", id: "source")) { }
                    using (ui.Box(height: 800, shrink: 0)) { }
                }
            },
            View
        );

        var mouse = driver.Hold(driver.Get("source"));
        mouse.MoveBy(new Vector2(0, 176), settle: false);
        driver.Frame(5f);
        driver.Frame(0.1f);
        var first = state.Handle.Offset.Y;
        driver.Frame(0.1f);
        var scrolled = state.Handle.Offset.Y;
        mouse.MoveBy(new Vector2(0, -96), settle: false);
        driver.Frame(0.1f);
        driver.Frame(0.1f);

        await Assert.That(first).IsGreaterThan(0f);
        await Assert.That(scrolled).IsEqualTo(first * 2f).Within(0.01f);
        await Assert.That(state.Handle.Offset.Y).IsEqualTo(scrolled);
    }
}
