using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class ScrollAreaTests
{
    static readonly string[] Ids =
    [
        "content0",
        "content1",
        "content2",
        "content3",
        "content4",
        "content5",
    ];

    [Test]
    public async Task An_arrow_glides_a_line_unless_smooth_scrolling_is_off_and_the_thumb_moves_the_content_at_once()
    {
        var area = new AreaFixture();
        using var driver = area.Render();
        var handle = area.Handle;
        var down = Bars.Arrow(driver, forward: true);

        driver.Click(down, settle: false);
        driver.Frame();
        driver.Frame();
        var gliding = handle.Offset.Y;
        driver.Settle();
        var glided = handle.Offset.Y;
        var held = driver.Hold(Bars.Thumb(driver));
        held.MoveBy(new Vector2(0f, 2f), settle: false);
        driver.Frame();
        var dragged = handle.Offset.Y;
        held.Release();
        driver.View.Context.SmoothScrolling = false;
        driver.Click(down, settle: false);
        driver.Frame();

        var track = Bars.Track(driver).ViewBounds.Height;
        var room = track - Bars.Thumb(driver).ViewBounds.Height;
        await Assert.That(gliding).IsGreaterThan(0f).And.IsLessThan(16f);
        await Assert.That(glided).IsEqualTo(16f);
        await Assert.That(dragged).IsEqualTo(16f + 2f * 900f / room).Within(0.01f);
        await Assert.That(handle.Offset.Y).IsEqualTo(dragged + 16f).Within(0.01f);
    }

    [Test]
    public async Task A_held_press_on_the_track_pages_at_once_then_every_100_ms_after_250_ms_until_the_thumb_reaches_the_pointer()
    {
        var area = new AreaFixture();
        using var driver = area.Render(static c => c.SmoothScrolling = false);
        var handle = area.Handle;

        var held = driver.Hold(Bars.Page(driver, forward: true), settle: false);
        driver.Frame();
        var pressed = handle.Offset.Y;
        driver.Frame(0.2f);
        var waiting = handle.Offset.Y;
        driver.Frame(0.1f);
        var repeated = handle.Offset.Y;
        for (var i = 0; i < 180; i++)
            driver.Frame();
        var thumb = Bars.Thumb(driver).ViewBounds;
        held.Release(settle: false);
        driver.Frame(0.7f);

        await Assert.That((pressed, waiting, repeated)).IsEqualTo((100f, 100f, 200f));
        await Assert.That(handle.Offset.Y).IsGreaterThan(200f).And.IsLessThan(900f);
        await Assert.That(thumb.Y).IsLessThanOrEqualTo(held.Position.Y);
        await Assert.That(thumb.Bottom).IsGreaterThan(held.Position.Y);
    }

    [Test]
    public async Task Idle_bars_rest_dim_and_show_while_hovered_focused_within_or_dragged_fading_back_after_a_pause()
    {
        var area = new AreaFixture();
        using var driver = area.Render();
        float Shown() => UiDriver.RootOf(driver.All<ScrollAreaBar>()[0]).Visual.Opacity ?? 1f;

        var resting = Shown();
        driver.Hover(driver.Get("area"));
        var hovered = Shown();
        driver.Unhover(settle: false);
        driver.Frame(1f);
        var pausing = Shown();
        driver.Frame(0.5f);
        driver.Settle();
        var faded = Shown();
        driver.Tab();
        driver.Tab();
        var focused = Shown();
        driver.Focus(driver.Get("outside"));
        var held = driver.Hold(Bars.Thumb(driver));
        held.MoveTo(driver.Get("outside"), settle: false);
        driver.Frame(3f);
        var dragged = Shown();
        held.Release(settle: false);
        driver.Frame(0.5f);
        var released = Shown();
        driver.Settle();
        area.ContentHeight = 2000f;
        driver.Rerender();
        var handle = area.Handle;
        handle.ScrollToEnd();
        driver.Settle();

        await Assert.That((resting, hovered, pausing, faded)).IsEqualTo((0.35f, 1f, 1f, 0.35f));
        await Assert.That((focused, dragged, released)).IsEqualTo((1f, 1f, 1f));
        await Assert.That(handle.Offset.Y).IsGreaterThan(900f);
        await Assert.That(Shown()).IsEqualTo(0.35f);
    }

    [Test]
    public async Task An_auto_bar_shows_only_while_the_content_overflows_and_a_hidden_one_takes_no_space_yet_scrolls()
    {
        var area = new AreaFixture { ContentHeight = 50f, Padding = 12f };
        using var driver = area.Render();
        var handle = area.Handle;
        var fitting = (Bars.Shown(driver), handle.Viewport);
        area.ContentHeight = 300f;
        driver.Rerender();
        var overflowing = (Bars.Shown(driver), handle.Viewport);
        var origin = driver.Get("area").ViewBounds;
        var bar = UiDriver.RootOf(driver.All<Scrollbar>()[0]).ViewBounds;
        var content = driver.Get("content").ViewBounds;
        area.Vertical = ScrollbarVisibility.Hidden;
        driver.Rerender();
        var hidden = (Bars.Shown(driver), handle.Viewport);
        driver.Wheel(driver.Get("content"), new Vector2(0f, -1f));
        var wheeled = handle.Offset.Y;
        area.ContentHeight = 50f;
        area.Vertical = ScrollbarVisibility.Visible;
        driver.Rerender();

        var beside = area.Width - ScrollAreaBar.Space;
        await Assert.That(fitting).IsEqualTo((0, new Size(area.Width, 100f)));
        await Assert.That(overflowing).IsEqualTo((1, new Size(beside, 100f)));
        await Assert
            .That(bar)
            .IsEqualTo(new Rect(origin.X + beside, origin.Y, ScrollAreaBar.Space, 100f));
        await Assert.That((content.X - origin.X, content.Y - origin.Y)).IsEqualTo((12f, 12f));
        await Assert.That(hidden).IsEqualTo((0, new Size(area.Width, 100f)));
        await Assert.That(wheeled).IsEqualTo(48f);
        await Assert.That(Bars.Shown(driver)).IsEqualTo(1);
        await Assert.That(driver.All<ScrollbarThumb>().Count).IsEqualTo(0);
    }

    [Test]
    public async Task Its_border_holds_its_bars_and_its_viewport_inside()
    {
        var area = new AreaFixture { ContentHeight = 300f, Edge = 2f };
        using var driver = area.Render();

        var origin = driver.Get("area").ViewBounds;
        var bar = UiDriver.RootOf(driver.All<Scrollbar>()[0]).ViewBounds;
        var content = driver.Get("content").ViewBounds;

        var inside = area.Width - 2f * area.Edge;
        await Assert
            .That(bar)
            .IsEqualTo(
                new Rect(
                    origin.X + area.Edge + inside - ScrollAreaBar.Space,
                    origin.Y + area.Edge,
                    ScrollAreaBar.Space,
                    100f - 2f * area.Edge
                )
            );
        await Assert
            .That((content.X - origin.X, content.Y - origin.Y))
            .IsEqualTo((area.Edge, area.Edge));
        await Assert
            .That(area.Handle.Viewport)
            .IsEqualTo(new Size(inside - ScrollAreaBar.Space, 100f - 2f * area.Edge));
    }

    [Test]
    public async Task An_axis_with_scrolling_off_has_no_bar_and_wraps_its_content_to_the_viewport()
    {
        var area = new AreaFixture
        {
            Horizontal = ScrollbarVisibility.Disabled,
            ContentHeight = 0f,
            Text =
                "A line long enough to wrap many times over inside a viewport only two hundred wide",
        };
        using var driver = area.Render();

        driver.Wheel(driver.Get("content"), new Vector2(1f, 0f));

        await Assert.That(Bars.Shown(driver)).IsEqualTo(0);
        await Assert.That(driver.GetText(area.Text).ViewBounds.Width).IsLessThanOrEqualTo(200f);
        await Assert.That(driver.GetText(area.Text).ViewBounds.Height).IsGreaterThan(40f);
        var handle = area.Handle;
        await Assert.That(handle.IsNone).IsFalse();
        await Assert.That(handle.Offset.X).IsEqualTo(0f);
    }

    [Test]
    public async Task A_turn_over_the_areas_empty_part_still_scrolls_it()
    {
        var area = new AreaFixture { ContentWidth = 40f };
        using var driver = area.Render();

        driver.Wheel(driver.Get("area"), new Vector2(0f, -1f));

        var handle = area.Handle;
        await Assert.That(handle.Offset.Y).IsEqualTo(48f);
    }

    [Test]
    public async Task A_turn_over_its_bar_scrolls_it()
    {
        var area = new AreaFixture();
        using var driver = area.Render();

        driver.Wheel(Bars.Track(driver), new Vector2(0f, -1f));

        var handle = area.Handle;
        await Assert.That(handle.Offset.Y).IsEqualTo(48f);
    }

    [Test]
    public async Task A_turn_the_view_scrolls_past_the_area_reaches_what_holds_it_and_one_it_scrolls_there_stops_at_it()
    {
        var turns = new List<Vector2>();
        var page = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = page.Value = ui.ScrollHandle();
                using (
                    ui.Box(
                        direction: Direction.Column,
                        onWheel: Handler<WheelEvent>.Of(
                            turns,
                            static (t, ref e) => t.Add(e.Notches)
                        )
                    )
                )
                using (
                    ui.Box(
                        direction: Direction.Column,
                        width: 200,
                        height: 100,
                        overflow: Overflow.ScrollY,
                        scroll: scroll
                    )
                )
                {
                    using (ui.Box(width: 200, height: 60)) { }
                    using (ui.ScrollArea(vertical: ScrollbarVisibility.Disabled, width: 200))
                    using (ui.Box(width: 600, height: 20, id: "wide")) { }
                    using (ui.Box(width: 200, height: 400)) { }
                }
            },
            new Size(300, 200),
            context: c => c.SmoothScrolling = false
        );

        driver.Wheel(driver.Get("wide"), new Vector2(0.25f, -1f));
        var down = (turns.Count, page.Value.Offset.Y > 0f);
        driver.Wheel(driver.Get("wide"), new Vector2(1f, -0.25f));

        await Assert.That(down).IsEqualTo((1, true));
        await Assert.That(turns.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Each_panning_mode_takes_only_the_axes_and_moves_it_allows()
    {
        Panning[] modes =
        [
            Panning.HorizontalFirst,
            Panning.HorizontalFirst,
            Panning.VerticalOnly,
            Panning.HorizontalOnly,
            Panning.VerticalFirst,
            Panning.VerticalFirst,
        ];
        var handles = new ScrollHandle[modes.Length];
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(gap: 8))
                    for (var i = 0; i < modes.Length; i++)
                    {
                        handles[i] = ui.ScrollHandle(key: i);
                        using (
                            ui.ScrollArea(
                                scroll: handles[i],
                                panning: modes[i],
                                width: 100,
                                height: 100,
                                key: i
                            )
                        )
                        using (ui.Box(width: 400, height: 400, id: Ids[i])) { }
                    }
            },
            new Size(700, 200)
        );

        driver.Drag(driver.Get("content0"), new Vector2(-10f, -40f), PointerKind.Touch);
        driver.Drag(driver.Get("content1"), new Vector2(-40f, -30f), PointerKind.Touch);
        driver.Drag(driver.Get("content2"), new Vector2(-20f, -40f), PointerKind.Touch);
        driver.Drag(driver.Get("content3"), new Vector2(-40f, -20f), PointerKind.Touch);
        driver.Drag(driver.Get("content4"), new Vector2(-40f, -10f), PointerKind.Touch);
        driver.Drag(driver.Get("content5"), new Vector2(-30f, -40f), PointerKind.Touch);

        await Assert
            .That(handles.Select(static h => h.Offset))
            .IsEquivalentTo(
                [
                    default(ScrollOffset),
                    new ScrollOffset(40, 30),
                    new ScrollOffset(0, 40),
                    new ScrollOffset(40, 0),
                    default(ScrollOffset),
                    new ScrollOffset(30, 40),
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task A_finger_lifted_slowly_or_after_holding_still_leaves_the_content_where_it_is_and_a_coast_stops_at_the_end()
    {
        var area = new AreaFixture { ContentHeight = 4000f };
        using var driver = area.Render();
        var handle = area.Handle;
        var content = driver.Get("content");

        var slow = driver.Hold(content, PointerKind.Touch, settle: false);
        slow.MoveBy(new Vector2(0f, -20f), steps: 20, seconds: 1f, settle: false);
        slow.Release();
        var crept = handle.Offset.Y;
        var still = driver.Hold(content, PointerKind.Touch, settle: false);
        still.MoveBy(new Vector2(0f, -100f), steps: 5, seconds: 0.08f, settle: false);
        driver.Frame(0.15f);
        still.Release();
        var held = handle.Offset.Y;
        driver.Fling(content, new Vector2(0f, -40f), seconds: 0.1f);

        await Assert.That(crept).IsEqualTo(20f);
        await Assert.That(held).IsEqualTo(120f);
        await Assert.That(handle.Offset.Y).IsGreaterThan(160f + 40f).And.IsLessThan(160f + 120f);
    }

    [Test]
    public async Task Of_nested_areas_each_pans_only_the_way_it_scrolls()
    {
        var state = new ScrollState();
        using var driver = UiDriver.Render(
            ui =>
            {
                state.Outer = ui.ScrollHandle();
                state.Inner = ui.ScrollHandle();
                using (
                    ui.ScrollArea(
                        scroll: state.Outer,
                        horizontal: ScrollbarVisibility.Disabled,
                        width: 280,
                        height: 160
                    )
                )
                using (ui.Box(direction: Direction.Column, gap: 16))
                {
                    using (
                        ui.ScrollArea(
                            scroll: state.Inner,
                            vertical: ScrollbarVisibility.Disabled,
                            height: 48
                        )
                    )
                    using (ui.Box(gap: 16, id: "strip"))
                        for (var i = 0; i < 3; i++)
                            using (ui.Box(width: 120, height: 20, key: i)) { }
                    using (ui.Box(height: 400, shrink: 0)) { }
                }
            },
            new Size(400, 300)
        );

        driver.Fling(driver.Get("strip"), new Vector2(-40f, 4f));
        var across = (state.Inner.Offset, state.Outer.Offset);
        driver.Drag(driver.Get("strip"), new Vector2(4f, -40f), PointerKind.Touch);

        await Assert.That(across.Item1.X).IsGreaterThan(40f);
        await Assert.That(across.Item2).IsEqualTo(Vector2.Zero);
        await Assert.That(state.Outer.Offset).IsEqualTo(new Vector2(0f, 40f));
        await Assert.That(state.Inner.Offset).IsEqualTo(across.Item1);
    }

    [Test]
    public async Task A_drag_to_pan_area_rests_under_the_scroll_all_cursor_and_pans_only_past_the_threshold_without_coasting()
    {
        var area = new AreaFixture
        {
            DragToPan = true,
            ContentWidth = 400f,
            ContentHeight = 400f,
            Cursor = Cursors.Hand,
        };
        using var driver = area.Render();
        var handle = area.Handle;
        var content = driver.Get("content");

        driver.Hover(content);
        var resting = driver.Cursor;
        driver.Hover(Bars.Thumb(driver));
        var overBar = driver.Cursor;
        var mouse = driver.Hold(content);
        mouse.MoveBy(new Vector2(-3f, 0f));
        var jittered = handle.Offset;
        mouse.MoveBy(new Vector2(0f, -3f));
        var crossed = handle.Offset;
        mouse.MoveBy(new Vector2(-17f, -17f));
        var panning = driver.Cursor;
        mouse.Release(settle: false);
        for (var i = 0; i < 30; i++)
            driver.Frame();
        var released = handle.Offset;
        area.DragToPan = false;
        driver.Rerender();
        driver.Hover(content);

        await Assert
            .That((resting, overBar, panning))
            .IsEqualTo((Cursors.ScrollAll, Cursors.Arrow, Cursors.ScrollAll));
        await Assert.That(jittered).IsEqualTo(Vector2.Zero);
        await Assert.That(crossed).IsEqualTo(new Vector2(3f, 3f));
        await Assert.That(released).IsEqualTo(new Vector2(20f, 20f));
        await Assert.That(driver.Cursor).IsEqualTo(Cursors.Hand);
    }

    [Test]
    public async Task A_drag_to_pan_area_leaves_a_drag_from_its_bar_a_thumb_or_another_button_alone()
    {
        var area = new AreaFixture
        {
            DragToPan = true,
            ContentWidth = 400f,
            ContentHeight = 400f,
            WithThumb = true,
        };
        using var driver = area.Render();
        var content = driver.Get("content");

        var right = driver.Hold(content, button: MouseButton.Right);
        right.MoveBy(new Vector2(-30f, -30f));
        right.Release();
        var held = driver.Hold(driver.Get("thumb"));
        for (var i = 0; i < 8; i++)
            held.MoveBy(new Vector2(10f, 4f));
        held.Release();
        var bar = driver.Hold(Bars.Thumb(driver));
        bar.MoveBy(new Vector2(0f, 10f));
        bar.Release();

        var handle = area.Handle;
        await Assert.That(area.Dragged).IsEqualTo(new Vector2(80f, 32f));
        await Assert.That(handle.Offset.X).IsEqualTo(0f);
        await Assert.That(handle.Offset.Y).IsGreaterThan(0f);
    }

    [Test]
    public async Task Of_nested_drag_to_pan_areas_the_inner_takes_the_drag_and_hovering_after_pans_nothing()
    {
        var state = new ScrollState();
        using var driver = UiDriver.Render(
            ui =>
            {
                state.Outer = ui.ScrollHandle();
                state.Inner = ui.ScrollHandle();
                using (ui.ScrollArea(scroll: state.Outer, dragToPan: true, width: 200, height: 200))
                using (ui.Box(width: 600, height: 600))
                using (ui.ScrollArea(scroll: state.Inner, dragToPan: true, width: 100, height: 100))
                using (ui.Box(width: 300, height: 300, id: "inner")) { }
            },
            new Size(400, 400)
        );

        var mouse = driver.Hold(driver.Get("inner"));
        mouse.MoveBy(new Vector2(-10f, 0f));
        mouse.Release();
        driver.Hover(driver.Get("inner"));

        await Assert.That(state.Inner.Offset).IsEqualTo(new Vector2(10f, 0f));
        await Assert.That(state.Outer.IsNone).IsFalse();
        await Assert.That(state.Outer.Offset).IsEqualTo(Vector2.Zero);
    }

    [Test]
    public async Task Neither_a_drag_inside_an_overlay_nor_a_finger_running_past_the_end_of_an_area_in_it_pans_the_drag_to_pan_area_behind_it()
    {
        var state = new ScrollState();
        using var driver = UiDriver.Render(
            ui =>
            {
                state.Outer = ui.ScrollHandle();
                state.Inner = ui.ScrollHandle();
                using (ui.ScrollArea(scroll: state.Outer, dragToPan: true, width: 200, height: 200))
                using (ui.Box(width: 600, height: 600))
                using (ui.Box(width: 200, height: 200))
                using (ui.Overlay(open: true))
                {
                    using (ui.Box(width: 100, height: 40, id: "body")) { }
                    using (ui.ScrollArea(scroll: state.Inner, width: 100, height: 60))
                    using (ui.Box(width: 50, height: 100, id: "inner")) { }
                }
            },
            new Size(400, 400)
        );

        driver.Drag(driver.Get("body"), new Vector2(-30f, -30f));
        driver.Drag(driver.Get("inner"), new Vector2(0f, -60f), PointerKind.Touch);

        await Assert.That(state.Inner.Offset).IsEqualTo(new Vector2(0f, 40f));
        await Assert.That(state.Outer.Offset).IsEqualTo(Vector2.Zero);
    }

    [Test]
    public async Task Followers_hold_the_leads_horizontal_range_and_offset_and_scrolling_either_moves_both()
    {
        var follow = new FollowFixture();
        using var driver = follow.Render();
        var lead = follow.Lead;
        var header = follow.Header;
        var footer = follow.Footer;

        driver.Drag(driver.Get("board"), new Vector2(-30f, 0f));
        var panned = (lead.Offset.X, header.Offset.X, footer.Offset.X);
        header.ScrollTo(150f, null);
        driver.Settle();
        var asked = (lead.Offset.X, header.Offset.X);
        driver.Wheel(driver.Get("header"), new Vector2(1f, 0f));
        var wheeled = (lead.Offset.X, header.Offset.X);
        lead.ScrollTo(1000f, null);
        driver.Settle();

        await Assert.That(panned).IsEqualTo((30f, 30f, 30f));
        await Assert.That(asked).IsEqualTo((150f, 150f));
        await Assert.That(wheeled).IsEqualTo((198f, 198f));
        await Assert.That(lead.Offset.X).IsEqualTo(500f);
        await Assert.That(header.Offset.X).IsEqualTo(500f);
    }

    [Test]
    public async Task Bringing_a_node_into_view_scrolls_the_least_that_shows_it_and_replaces_a_glide()
    {
        var area = new AreaFixture { ContentHeight = 2000f, WithMarks = true };
        using var driver = area.Render();
        var handle = area.Handle;
        var offsets = new List<double>();

        void Reveal(string id)
        {
            area.Mark(id).ScrollIntoView();
            driver.Settle();
            offsets.Add(handle.Offset.Y);
        }

        Reveal("shown");
        Reveal("below");
        Reveal("above");
        Reveal("tall");
        driver.Wheel(driver.Get("content"), new Vector2(0f, -1f), settle: false);
        driver.Frame();
        area.Mark("far").ScrollIntoView();
        driver.Settle();

        await Assert.That(offsets).IsEquivalentTo([0d, 140d, 100d, 400d]);
        await Assert.That(handle.Offset.Y).IsEqualTo(940f);
    }

    [Test]
    public async Task Code_scrolls_clamped_at_once_stopping_a_glide_or_a_coast_and_pages_by_the_viewport()
    {
        var area = new AreaFixture();
        using var driver = area.Render();
        var handle = area.Handle;
        var offsets = new List<double>();

        void Then()
        {
            driver.Settle();
            offsets.Add(handle.Offset.Y);
        }

        handle.ScrollTo(null, -50f);
        Then();
        handle.ScrollTo(null, 5000f);
        Then();
        handle.PageBy(-1);
        driver.Frame();
        offsets.Add(handle.Offset.Y);
        driver.Wheel(driver.Get("content"), new Vector2(0f, 1f), settle: false);
        driver.Frame();
        handle.ScrollTo(null, 300f);
        Then();
        driver.Fling(driver.Get("content"), new Vector2(0f, -60f), settle: false);
        driver.Frame();
        handle.ScrollTo(null, 300f);
        Then();
        area.ContentHeight = 50f;
        driver.Rerender();
        offsets.Add(handle.Offset.Y);

        await Assert.That(offsets).IsEquivalentTo([0d, 900d, 800d, 300d, 300d, 0d]);
    }

    [Test]
    public async Task An_offset_asked_before_the_first_layout_is_kept_as_another_area_settles()
    {
        var state = new ScrollState();
        using var driver = UiDriver.Render(ui =>
        {
            var first = ui.ScrollHandle();
            var second = ui.ScrollHandle();
            if (state.Handle.IsNone)
                first.ScrollTo(null, 300f);
            state.Handle = first;
            state.Follower = second;
            using (ui.Box(gap: 8))
            {
                using (
                    ui.ScrollArea(
                        scroll: first,
                        onScrollChange: Callback<ScrollChange>.Of(
                            second,
                            static (s, change) => s.ScrollTo(null, change.Offset.Y)
                        ),
                        width: 100,
                        height: 100
                    )
                )
                using (ui.Box(height: 1000)) { }
                using (ui.ScrollArea(scroll: second, width: 100, height: 100))
                using (ui.Box(height: 1000)) { }
            }
        });

        await Assert.That(state.Handle.Offset.Y).IsEqualTo(300f);
        await Assert.That(state.Follower.Offset.Y).IsEqualTo(300f);
    }

    [Test]
    public async Task It_reports_each_layout_that_changed_its_offset_extent_or_viewport_with_the_changes_and_no_other()
    {
        var area = new AreaFixture { Reports = [] };
        using var driver = area.Render();
        area.Reports.Clear();

        area.ContentHeight = 1200f;
        driver.Rerender();
        area.Width = 150f;
        driver.Rerender();
        driver.Rerender();

        await Assert.That(area.Reports.Count).IsEqualTo(2);
        await Assert.That(area.Reports[0].ExtentDelta).IsEqualTo(new Size(0f, 200f));
        await Assert.That(area.Reports[1].ViewportDelta).IsEqualTo(new Size(-50f, 0f));
    }
}
