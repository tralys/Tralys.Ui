using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class TabDragTests
{
    static float HoldSeconds => (float)UiView.HoldTime.TotalSeconds + 0.1f;

    [Test]
    public async Task A_tab_dragged_past_its_neighbours_midpoint_reorders_on_that_move_and_not_again_until_laid_out()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(78, 0));
        var shy = (board.Log.ToString(), board.Order);
        press.MoveBy(new Vector2(4, 0), settle: false);
        press.MoveBy(new Vector2(80, 0), settle: false);
        var stale = board.Log.ToString();
        driver.Settle();
        press.MoveBy(new Vector2(2, 0));
        press.Release();

        await Assert.That(shy).IsEqualTo(("", "One,Two,Three"));
        await Assert.That(stale).IsEqualTo("reorder One 0 1");
        await Assert
            .That(board.Log.ToString())
            .IsEqualTo("reorder One 0 1 reorder One 1 2 end One");
        await Assert.That(board.Order).IsEqualTo("Two,Three,One");
    }

    [Test]
    public async Task A_tab_released_on_the_move_that_carried_it_over_another_strip_joins_it_at_the_gap_past_a_hidden_tab()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b", "Three", "Four").HiddenTab = "Three";
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 72), settle: false);
        press.Release();

        await Assert.That(board.Log.ToString()).IsEqualTo("move One b 1 end One");
        await Assert.That(board.Order).IsEqualTo("Two | Three,One,Four");
    }

    [Test]
    public async Task A_tab_its_strips_layout_leaves_out_takes_no_gap_and_marks_no_seam()
    {
        var board = new TabBoard();
        var a = board.Add("a", "One", "Two");
        var b = board.Add("b", "Three", "Four");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                TabStrip.Render(ui, a, board.Group, reorderable: true);
                using (
                    ui.Tabs(
                        width: 320,
                        dragGroup: board.Group,
                        groupKey: b.Key,
                        onTabMove: b.Move,
                        id: b.Key
                    )
                )
                using (ui.TabsList())
                using (ui.Layout(algorithm: LeavesOutLast.Instance, state: 0))
                    foreach (var tab in b.Tabs)
                        ui.TabsTab(value: tab, text: tab, width: 80, key: tab, id: tab);
            }
        });

        var left = driver.Get("Four").IsLayoutHidden;
        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(140, 88) - press.Position);
        var seams = TabBoard.Seams(driver);
        press.Release();

        await Assert.That(left).IsTrue();
        await Assert.That(seams).IsEqualTo("b 80,0 80,32");
        await Assert.That(board.Order).IsEqualTo("Two | Three,One,Four");
    }

    sealed class LeavesOutLast : LayoutAlgorithm<int>
    {
        public static readonly LeavesOutLast Instance = new();

        public override Size Measure(
            ref LayoutContext cx,
            int state,
            AvailableSpace width,
            AvailableSpace height
        )
        {
            var size = default(Size);
            for (var i = 0; i < cx.ChildCount - 1; i++)
            {
                var child = cx.MeasureChild(
                    i,
                    AvailableSpace.MaxContent,
                    AvailableSpace.MaxContent
                );
                size = new Size(size.Width + child.Width, MathF.Max(size.Height, child.Height));
            }
            return size;
        }

        public override void Arrange(ref LayoutContext cx, int state, Size size)
        {
            var x = 0f;
            for (var i = 0; i < cx.ChildCount - 1; i++)
            {
                var child = cx.MeasureChild(
                    i,
                    AvailableSpace.MaxContent,
                    AvailableSpace.MaxContent
                );
                cx.PlaceChild(i, new Rect(x, 0f, child.Width, child.Height));
                x += child.Width;
            }
            cx.HideChild(cx.ChildCount - 1);
        }
    }

    [Test]
    public async Task Only_the_band_of_a_strips_tab_row_takes_a_tab_and_one_dropped_over_no_strip_tears_off_where_it_lands()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 108));
        var seams = TabBoard.Seams(driver);
        press.Release();

        await Assert.That(seams).IsEqualTo("");
        await Assert.That(board.Log.ToString()).IsEqualTo("tear One 60,124 end One");
        await Assert.That(board.Order).IsEqualTo("One,Two | Three");
    }

    [Test]
    public async Task A_strip_with_no_tabs_takes_a_tab_anywhere_over_it_showing_one_marker_at_its_start_as_tall_as_it()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b").Height = 100;
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));
        var seams = new List<string>();

        var press = driver.Hold(driver.Get("One"));
        foreach (var by in (Vector2[])[new(0, 86), new(0, 20), new(160, 10)])
        {
            press.MoveBy(by);
            seams.Add(TabBoard.Seams(driver));
        }
        press.Release();

        await Assert
            .That(string.Join(" ; ", seams))
            .IsEqualTo("b 0,0 0,100 ; b 0,0 0,100 ; b 0,0 0,100");
        await Assert.That(board.Log.ToString()).IsEqualTo("move One b 0 end One");
        await Assert.That(board.Order).IsEqualTo("Two | One");
    }

    [Test]
    public async Task Only_the_strip_under_a_dragged_tab_marks_the_gap_before_or_after_the_tab_by_its_midpoint()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b", "Three", "Four");
        board.Add("c", "Five");
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));
        var seams = new List<string>();

        var press = driver.Hold(driver.Get("One"));
        foreach (
            var to in (Vector2[])
                [new(20, 88), new(60, 88), new(140, 88), new(20, 160), new(100, 16), new(400, 16)]
        )
        {
            press.MoveBy(to - press.Position);
            seams.Add(TabBoard.Seams(driver));
        }

        await Assert
            .That(string.Join(" ; ", seams))
            .IsEqualTo("b 0,0 0,32 ; b 80,0 80,32 ; b 160,0 160,32 ; c 0,0 0,32 ;  ; ");
    }

    [Test]
    public async Task A_tab_dragged_along_a_grouped_strip_that_cant_reorder_moves_nothing_and_still_reports_its_end()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b", "Three");
        using var driver = UiDriver.Render(ui =>
            board.Render(ui, grouped: true, reorderable: false)
        );

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(82, 0));
        press.Release();

        await Assert.That(board.Log.ToString()).IsEqualTo("end One");
        await Assert.That(board.Order).IsEqualTo("One,Two | Three");
    }

    [Test]
    public async Task A_right_click_during_a_left_tab_drag_leaves_the_drag_to_the_left_button()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        using var driver = UiDriver.Render(ui => board.Render(ui));

        var left = driver.Hold(driver.Get("One"));
        left.MoveBy(new Vector2(0, 200));
        driver.Hold(driver.Get("One"), button: MouseButton.Right).Release();
        var whileHeld = board.Log.ToString();
        left.Release();

        await Assert.That(whileHeld).IsEqualTo("");
        await Assert.That(board.Log.ToString()).IsEqualTo("tear One 40,216 end One");
    }

    [Test]
    public async Task A_tab_drag_losing_its_pointer_ends_as_it_is_lost()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 0));
        var midDrag = board.Log.ToString();
        press.LoseRelease();

        await Assert.That(midDrag).IsEqualTo("");
        await Assert.That(board.Log.ToString()).IsEqualTo("end One");
    }

    [Test]
    public async Task A_dragged_tab_removed_or_its_strip_unmounted_mid_drag_reports_its_end_once()
    {
        var removing = new TabBoard();
        var strip = removing.Add("a", "One", "Two");
        using (var driver = UiDriver.Render(ui => removing.Render(ui)))
        {
            var press = driver.Hold(driver.Get("One"));
            press.MoveBy(new Vector2(20, 0));
            strip.Tabs.Remove("One");
            driver.Settle();
            press.Release();
        }
        var unmounting = new TabBoard();
        var gone = unmounting.Add("a", "One", "Two");
        using (var driver = UiDriver.Render(ui => unmounting.Render(ui)))
        {
            var press = driver.Hold(driver.Get("One"));
            press.MoveBy(new Vector2(20, 0));
            gone.Mounted = false;
            driver.Rerender();
            press.Release();
        }

        await Assert.That(removing.Log.ToString()).IsEqualTo("end One");
        await Assert.That(unmounting.Log.ToString()).IsEqualTo("end One");
    }

    [Test]
    public async Task Each_drag_move_reports_the_tab_the_point_and_the_strip_under_it_after_the_strips_show_the_landing()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two").Drag = board.Dragged;
        board.Add("b", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 72));
        var seams = TabBoard.Seams(driver);
        press.MoveBy(new Vector2(360, -72));
        press.Release();

        await Assert.That(seams).IsEqualTo("");
        await Assert
            .That(board.Log.ToString())
            .IsEqualTo("drag One 60,88 b drag One 420,16 - tear One 420,16 end One");
    }

    [Test]
    public async Task A_finger_swipes_an_overflowing_reorderable_list_and_drags_a_tab_only_after_holding_it()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two", "Three", "Four").Width = 160;
        using var driver = UiDriver.Render(ui => board.Render(ui));

        driver.Drag(driver.Get("Two"), new Vector2(-40, 0), PointerKind.Touch);
        var swiped = (driver.Get("One").ViewBounds.X, board.Log.ToString(), board.Order);
        var finger = driver.Hold(driver.Get("Three"), PointerKind.Touch);
        driver.Frame(HoldSeconds);
        finger.MoveBy(new Vector2(-100, 0));
        finger.Release();

        await Assert.That(swiped).IsEqualTo((-40f, "", "One,Two,Three,Four"));
        await Assert.That(board.Log.ToString()).IsEqualTo("reorder Three 2 1 end Three");
        await Assert.That(board.Order).IsEqualTo("One,Three,Two,Four");
        await Assert.That(driver.Get("One").ViewBounds.X).IsEqualTo(-40f);
    }

    [Test]
    public async Task A_finger_drag_without_a_hold_picks_up_no_tab_and_a_second_finger_leaves_a_held_drag_with_the_first()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui));

        driver.Tap(driver.Get("Two"));
        driver.Drag(driver.Get("Three"), new Vector2(40, 0), PointerKind.Touch);
        var swept = (TabLog.SelectedOf(driver), board.Log.ToString());
        var first = driver.Hold(driver.Get("One"), PointerKind.Touch);
        driver.Frame(HoldSeconds);
        first.MoveBy(new Vector2(20, 0));
        driver.Tap(driver.Get("Three"));
        var midDrag = board.Log.ToString();
        first.Release();

        await Assert.That(swept).IsEqualTo(("Two", ""));
        await Assert.That(midDrag).IsEqualTo("");
        await Assert.That(board.Log.ToString()).IsEqualTo("end One");
    }

    [Test]
    public async Task A_finger_swiping_a_page_from_a_reorderable_tab_scrolls_the_page_and_leaves_the_tab_be()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, height: 200, overflow: Overflow.ScrollY))
            {
                board.Render(ui);
                using (ui.Box(height: 2000)) { }
            }
        });

        driver.Drag(driver.Get("One"), new Vector2(0, -100), PointerKind.Touch);

        await Assert.That(driver.Get("One").ViewBounds.Y).IsEqualTo(-100f);
        await Assert.That((board.Log.ToString(), board.Order)).IsEqualTo(("", "One,Two"));
    }

    [Test]
    public async Task A_strip_carried_over_overlapping_strips_is_passed_over_and_the_one_in_front_takes_the_point()
    {
        var board = new TabBoard();
        board.Add("behind", "One");
        board.Add("front", "Two");
        board.Add("carried", "Three");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 320, height: 100))
                foreach (var strip in board.Strips)
                    TabStrip.Render(
                        ui,
                        strip,
                        board.Group,
                        reorderable: true,
                        stacked: true,
                        key: strip.Key
                    );
        });
        var three = driver.Get("Three").ViewBounds;

        var hit = board.Group.HitTest(
            driver.View,
            new Vector2(three.X + 20, three.Y + three.Height / 2),
            driver.Get("carried"),
            out _
        );

        await Assert.That(hit).IsEqualTo((UiKey?)"front");
    }

    [Test]
    public async Task A_tab_released_over_a_box_covering_another_strips_tab_row_joins_no_strip_and_tears_off()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        board.Add("b", "Three", "Four");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 500, height: 400))
            {
                board.Render(ui, grouped: true);
                using (
                    ui.Box(
                        background: Color.FromRgb(50, 50, 50),
                        position: Position.Absolute,
                        left: 0,
                        top: 68,
                        width: 320,
                        height: 40
                    )
                ) { }
            }
        });

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 72), settle: false);
        press.Release();

        await Assert.That(board.Log.ToString()).IsEqualTo("tear One 60,88 end One");
        await Assert.That(board.Order).IsEqualTo("One,Two | Three,Four");
    }

    [Test]
    public async Task A_strip_of_the_group_in_another_view_or_not_shown_is_never_a_drop_target()
    {
        var board = new TabBoard();
        board.Add("gone", "Five").Hidden = true;
        board.Add("a", "One", "Two");
        var elsewhere = new TabBoard();
        elsewhere.Add("b", "Three");
        using var other = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
                TabStrip.Render(ui, elsewhere.Strips[0], board.Group, reorderable: true);
        });
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));

        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(0, -68));
        press.Release();

        await Assert.That(board.Log.ToString()).IsEqualTo("tear One 40,20 end One");
        await Assert.That(elsewhere.Order).IsEqualTo("Three");
    }

    [Test]
    public async Task A_grouped_strip_leaves_its_group_as_it_leaves_the_view_and_rejoins_it_as_it_is_put_back()
    {
        var board = new TabBoard();
        board.Add("a", "One", "Two");
        var back = board.Add("b", "Three");
        using var driver = UiDriver.Render(ui => board.Render(ui, grouped: true));

        back.Mounted = false;
        driver.Rerender();
        var left = board.Group.Count;
        back.Mounted = true;
        driver.Rerender();
        var press = driver.Hold(driver.Get("One"));
        press.MoveBy(new Vector2(20, 72));
        press.Release();

        await Assert.That((left, board.Group.Count)).IsEqualTo((1, 2));
        await Assert.That(board.Order).IsEqualTo("Two | Three,One");
    }
}
