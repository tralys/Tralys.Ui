using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class VirtualListTests
{
    static readonly Size View = new(300, 200);

    [Test]
    public async Task A_render_reading_a_row_list_or_an_adapted_collection_renders_again_as_it_changes()
    {
        var rows = new RowList<string>();
        rows.Add("a");
        rows.Apply();
        var names = new ObservableList<string> { "x" };
        var adapted = ItemsSource.From(names);
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                ui.SourceCount(source: rows, id: "rows");
                ui.SourceCount(source: adapted, id: "adapted");
                ui.RowWalk(rows: rows, id: "walked");
            }
        });

        rows.Add("a");
        rows.Add("b");
        rows.Apply();
        names.Add("y");
        driver.Settle();

        await Assert
            .That(
                (
                    driver.Get("rows").Text.ToString(),
                    driver.Get("adapted").Text.ToString(),
                    driver.Get("walked").Text.ToString()
                )
            )
            .IsEqualTo(("2", "2", "2"));
    }

    [Test]
    public async Task Render_before_first_layout_realizes_only_rows_in_reach()
    {
        var lines = Line.Many(10_000);
        var seen = new HashSet<int>();
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Seen(seen),
                    height: 200
                ),
            View
        );

        await Assert.That(seen.Count).IsEqualTo(15);
        await Assert.That(seen.Max()).IsEqualTo(14);
    }

    [Test]
    public async Task A_far_scroll_pending_at_the_first_layout_renders_no_rows_from_the_top()
    {
        var lines = Line.Many(10_000);
        var seen = new HashSet<int>();
        var requested = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                if (requested.Scroll.IsNone)
                {
                    requested.Scroll = scroll;
                    scroll.ScrollToIndex(5000);
                }
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Seen(seen),
                    scroll: scroll,
                    height: 200
                );
            },
            View
        );

        var shown = driver.Get("line 5000").ViewBounds;
        await Assert.That(seen.Min()).IsGreaterThan(4950);
        await Assert.That(shown.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(shown.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task A_recycled_row_is_a_new_identity_with_fresh_state()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        var mounts = new Dictionary<Node, long>();
        for (var i = 0; i < 10; i++)
        {
            driver.Click(driver.Get(lines[i].Name));
            var row = driver.Get<LineRow>(lines[i].Name);
            mounts[row] = driver.MountId(row);
        }
        driver.Focus(driver.Get("list"));

        var scroll = state.Scroll;
        scroll.ScrollTo(null, 4000);
        driver.Settle();
        scroll.ScrollTo(null, 4400);
        driver.Settle();

        var reused = 0;
        for (var i = 220; i < 230; i++)
        {
            await Assert.That(Nodes.Texts(driver.Get(lines[i].Name))[1]).IsEqualTo("clicks 0");
            var row = driver.Get<LineRow>(lines[i].Name);
            if (mounts.TryGetValue(row, out var before))
            {
                reused++;
                await Assert.That(driver.MountId(row)).IsNotEqualTo(before);
            }
        }
        await Assert.That(reused).IsGreaterThan(0);
    }

    [Test]
    public async Task A_retired_rows_item_notifies_nothing()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();

        var scroll = state.Scroll;
        scroll.ScrollTo(null, 4000);
        driver.Settle();
        lines[0].Name = "renamed";
        driver.Frame();
        var retired = driver.Stats.Renders;
        lines[205].Name = "shown";
        driver.Frame();

        await Assert.That(retired).IsEqualTo(0);
        driver.GetText("shown");
    }

    [Test]
    public async Task A_hovered_row_scrolled_out_of_reach_hears_the_pointer_leave()
    {
        var bounce = new Bounce();
        using var driver = bounce.Render(Line.Many(1000));

        driver.Hover(driver.Get("line 0"));
        bounce.Scroll.ScrollToIndex(999);
        driver.Settle();

        await Assert.That(bounce.Hovers).Contains((0, false));
    }

    [Test]
    public async Task A_hovered_row_reused_for_another_item_before_its_leave_is_told_tells_the_item_it_showed()
    {
        var bounce = new Bounce();
        using var driver = bounce.Render(Line.Many(1000));
        var shown = driver.Get("line 0");
        driver.Hover(shown);

        bounce.ScrollAwayAndBackInOneUpdate(500);
        driver.Settle();

        await Assert.That(shown.IsMounted).IsTrue();
        await Assert.That(shown.Id).IsNotEqualTo("line 0");
        await Assert
            .That(bounce.Hovers)
            .IsEquivalentTo([(0, true), (0, false), (0, true)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_handle_taken_of_a_spare_rows_node_lets_go_once_the_row_is_reused()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        state.Scroll.ScrollTo(null, 4000);
        driver.Settle();
        Node? found = null;
        foreach (var row in driver.Get("list").Children)
            found ??= row.IsSpareRow ? row : null;
        var spare = await Assert.That(found).IsNotNull();
        var handle = spare.Handle;

        state.Scroll.ScrollTo(null, 8000);
        driver.Settle();

        await Assert.That(spare.IsSpareRow).IsFalse();
        await Assert.That(handle.IsNone).IsTrue();
    }

    [Test]
    public async Task A_focused_editor_retired_with_its_item_commits_the_edit_to_that_item_though_its_row_shows_another_by_then()
    {
        var edits = new RowEdits(3);
        using var driver = edits.Render();
        var shown = driver.Get("line 0");
        driver.Focus(shown);
        driver.Type("x");

        edits.RemoveFirstAndAddOneInOneUpdate();
        driver.Settle();

        await Assert.That(shown.Id).IsEqualTo("line 3");
        await Assert.That(edits.Commits).IsEquivalentTo([0]);
    }

    [Test]
    public async Task A_rows_editor_shown_again_for_another_item_commits_nothing_and_undoes_nothing_of_the_item_it_showed()
    {
        var edits = new RowEdits(1000);
        using var driver = edits.Render();
        var shown = driver.Get("line 0");

        edits.Scroll.ScrollToIndex(500);
        driver.Settle();
        edits.Scroll.ScrollToIndex(700);
        driver.Settle();
        var now = shown.Id ?? "";
        var kept = driver.Draw();
        driver.View.RelayoutAll();
        driver.Settle();
        var afresh = driver.Draw();
        driver.Focus(shown);
        driver.Press(Key.Z, ModifierKeys.Control);

        await Assert.That(now).IsNotEqualTo("line 0");
        await Assert.That(kept).IsEqualTo(afresh);
        await Assert.That(edits.Commits).IsEmpty();
        var id = int.Parse(now.AsSpan(5), CultureInfo.InvariantCulture);
        await Assert.That(edits.TextOf(id).ToString()).IsEqualTo("text " + id);
    }

    [Test]
    public async Task Selection_follows_keys_as_items_come_and_move()
    {
        var lines = Line.Many(20);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Click(driver.Get("line 3"));

        lines.Insert(0, new Line { Id = 100, Name = "line 100" });
        lines.Move(4, 10);
        driver.Settle();

        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)3);
        await Assert.That(Selected(driver.Get("list"))).IsEquivalentTo(["line 3"]);
    }

    [Test]
    public async Task A_reorder_with_unequal_row_heights_keeps_bounds_and_hits_right()
    {
        var lines = new ObservableList<Line>
        {
            new()
            {
                Id = 0,
                Name = "line 0",
                Height = 10,
            },
            new()
            {
                Id = 1,
                Name = "line 1",
                Height = 20,
            },
            new()
            {
                Id = 2,
                Name = "line 2",
                Height = 30,
            },
        };
        using var driver = new ListState(lines).Render();

        lines.Move(2, 0);
        driver.Settle();
        driver.Click(new Vector2(150, 25));
        driver.Click(new Vector2(150, 35));

        await Assert.That(driver.Get("line 2").ViewBounds).IsEqualTo(new Rect(0, 0, 300, 30));
        await Assert.That(driver.Get("line 0").ViewBounds).IsEqualTo(new Rect(0, 30, 300, 10));
        await Assert.That(driver.Get("line 1").ViewBounds).IsEqualTo(new Rect(0, 40, 300, 20));
        await Assert.That(Nodes.Texts(driver.Get("line 2"))[1]).IsEqualTo("clicks 1");
        await Assert.That(Nodes.Texts(driver.Get("line 0"))[1]).IsEqualTo("clicks 1");
    }

    [Test]
    public async Task A_focused_row_scrolled_away_stays_until_its_item_goes()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        var row = driver.Get("line 1");
        driver.Focus(row);

        var scroll = state.Scroll;
        scroll.ScrollTo(null, 4000);
        driver.Settle();

        await Assert.That(driver.Focused).IsSameReferenceAs(row);
        await Assert.That(driver.Get("line 1")).IsSameReferenceAs(row);
        await Assert.That(row.ViewBounds.Bottom).IsLessThanOrEqualTo(0f);

        lines.RemoveAt(1);
        driver.Settle();

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("list"));
    }

    [Test]
    public async Task A_focused_row_scrolled_away_goes_as_its_list_is_emptied()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        driver.Focus(driver.Get("line 1"));
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 4000);
        driver.Settle();

        lines.Clear();
        driver.Settle();

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("list"));
        await Assert.That(driver.Has("line 1")).IsFalse();
    }

    [Test]
    public async Task A_focused_row_scrolled_away_whose_item_is_replaced_hands_focus_to_the_row_now_there()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        driver.Focus(driver.Get("line 1"));
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 4000);
        driver.Settle();

        lines[1] = new Line { Id = 5000, Name = "fresh" };
        driver.Settle();
        var fresh = driver.Get("fresh");
        var focused = driver.Focused;
        lines[1] = new Line { Id = 5000, Name = "renamed" };
        driver.Settle();
        var renamed = driver.Get("renamed");
        scroll.ScrollTo(null, 0);
        driver.Settle();

        await Assert.That(focused).IsSameReferenceAs(fresh);
        await Assert.That(renamed).IsSameReferenceAs(fresh);
        await Assert.That(driver.Get("renamed")).IsSameReferenceAs(fresh);
        await Assert.That(driver.Focused).IsSameReferenceAs(fresh);
    }

    [Test]
    public async Task Items_inserted_above_the_realized_rows_leave_the_rows_in_view_still()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 2000);
        driver.Settle();

        for (var i = 0; i < 5; i++)
            lines.Insert(0, new Line { Id = 2000 + i, Name = "new" });
        driver.Settle();

        await Assert.That(driver.Get("line 100").ViewBounds.Y).IsEqualTo(0f);
        await Assert.That(scroll.Offset.Y).IsEqualTo(2100f);
    }

    [Test]
    public async Task Scrolling_to_a_far_item_among_rows_taller_than_the_estimate_shows_it_whole()
    {
        var lines = Line.Many(1000);
        for (var i = 590; i <= 610; i++)
            lines[i].Height = 80;
        var state = new ListState(lines);
        using var driver = state.Render();

        var scroll = state.Scroll;
        scroll.ScrollToIndex(600);
        driver.Settle();

        var shown = driver.Get("line 600").ViewBounds;
        await Assert.That(shown.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(shown.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task Scrolling_to_the_line_past_either_end_of_the_realized_rows_moves_the_offset_as_far_as_the_rows_and_one_far_above_shows_at_the_top()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var state = new ListState(lines);
        using var driver = state.Render();
        state.Scroll.ScrollTo(null, 3000);
        driver.Settle();

        var down = ScrollPastRealized(driver, state, down: true);
        var up = ScrollPastRealized(driver, state, down: false);
        state.Scroll.ScrollToIndex(60);
        driver.Settle();

        await Assert.That(down.Rows).IsEqualTo(down.Offset);
        await Assert.That(up.Rows).IsEqualTo(up.Offset);
        await Assert.That(driver.Get("line 60").ViewBounds.Y).IsEqualTo(0f);
    }

    static (double Rows, double Offset) ScrollPastRealized(
        UiDriver driver,
        ListState state,
        bool down
    )
    {
        var edge = down ? int.MinValue : int.MaxValue;
        foreach (var root in Rows.Roots(driver.Get("list")))
        {
            var line = int.Parse((root.Id ?? "").AsSpan(5), CultureInfo.InvariantCulture);
            edge = down ? Math.Max(edge, line) : Math.Min(edge, line);
        }
        var name = "line " + edge;
        var (y, offset) = (driver.Get(name).ViewBounds.Y, state.Scroll.Offset.Y);
        state.Scroll.ScrollToIndex(down ? edge + 1 : edge - 1);
        driver.Settle();
        return (y - driver.Get(name).ViewBounds.Y, state.Scroll.Offset.Y - offset);
    }

    [Test]
    public async Task A_thumb_dragged_far_from_rows_unlike_those_above_them_stays_under_the_pointer()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var scroll = default(ScrollHandle);
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll = ui.ScrollHandle();
                using (ui.Box(direction: Direction.Row, height: 200))
                {
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: LineSlots.Rows,
                        scroll: scroll,
                        grow: 1,
                        height: 200
                    );
                    ui.ScrollAreaBar(
                        handle: scroll,
                        vertical: true,
                        visibility: ScrollbarVisibility.Visible,
                        shown: true
                    );
                }
            },
            View
        );
        scroll.ScrollTo(null, 3000);
        driver.Settle();
        var before = Bars.Thumb(driver).ViewBounds.Y;

        driver.Drag(Bars.Thumb(driver), new Vector2(0, 60));

        await Assert.That(Bars.Thumb(driver).ViewBounds.Y - before).IsEqualTo(60f).Within(0.5f);
    }

    [Test]
    public async Task Scrolling_to_an_item_replaced_before_the_list_lays_out_shows_its_replacement()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();

        state.Scroll.ScrollToIndex(500);
        lines[500] = new Line { Id = 5000, Name = "fresh" };
        driver.Settle();

        var shown = driver.Get("fresh").ViewBounds;
        await Assert.That(shown.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(shown.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task Scrolling_to_an_item_the_frame_the_gutter_appears_aligns_it_at_the_narrower_width()
    {
        var lines = Line.Many(1);
        var scroll = default(ScrollHandle);
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll = ui.ScrollHandle();
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        static (ui, line, _) =>
                        {
                            using (ui.Box(aspectRatio: 2f, id: line.Name)) { }
                        }
                    ),
                    scroll: scroll,
                    gutter: new ScrollGutter(20f),
                    height: 200
                );
            },
            new Size(200, 200)
        );

        for (var i = 1; i < 6; i++)
            lines.Add(new Line { Id = i, Name = "line " + i });
        scroll.ScrollToIndex(2, ScrollAlign.End);
        driver.Settle();

        await Assert.That(driver.Get("line 2").ViewBounds.Bottom).IsEqualTo(200f);
    }

    [Test]
    public async Task Arrows_and_End_move_the_selection_and_hand_the_focus_on_even_far()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Focus(driver.Get("line 0"));

        driver.Press(Key.Down);

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("line 1"));
        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)1);

        driver.Press(Key.End);

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("line 999"));
        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)999);
        await Assert.That(driver.Get("line 999").ViewBounds.Bottom).IsEqualTo(200f);
    }

    [Test]
    public async Task An_arrow_passes_over_a_row_whose_root_is_hidden()
    {
        var state = new ListState(Line.Many(5));
        using var driver = UiDriver.Render(ui =>
            ui.VirtualList(
                items: state.Items,
                itemKey: Line.ById,
                item: SecondHidden,
                selectionMode: SelectionMode.Single,
                selection: state.Selection,
                onSelectionChange: state.OnSelectionChange,
                height: 200
            )
        );
        driver.Focus(driver.Get("line 0"));

        driver.Press(Key.Down);

        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)2);
        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("line 2"));
    }

    static readonly Slot<Line> SecondHidden = Slot<Line>.Of(
        static (ui, line, _) =>
        {
            using (ui.Box(height: 20, hidden: line.Id == 1, id: line.Name))
                ui.Text(line.Name);
        }
    );

    [Test]
    public async Task A_glide_to_a_far_item_among_rows_unlike_those_shown_starts_from_the_rows_shown()
    {
        var lines = Line.Many(1000);
        for (var i = 500; i <= 700; i++)
            lines[i].Height = 100;
        var state = new ListState(lines);
        using var driver = state.Render();
        state.Scroll.ScrollTo(null, 1010);
        driver.Settle();
        var before = driver.Get("line 50").ViewBounds.Y;

        state.Scroll.ScrollToIndex(600, animate: true);
        driver.Frame(0f);

        await Assert
            .That(driver.Has("line 50") ? driver.Get("line 50").ViewBounds.Y : float.NaN)
            .IsEqualTo(before);
    }

    [Test]
    public async Task A_glide_to_a_far_item_past_rows_unlike_the_estimate_lands_on_it_as_aligned()
    {
        var lines = Line.Many(2000);
        for (var i = 1000; i < 1900; i++)
            lines[i].Height = 60;
        var state = new ListState(lines);
        using var driver = state.Render();

        state.Scroll.ScrollToIndex(1950, ScrollAlign.Center, animate: true);
        driver.Settle();

        await Assert
            .That(driver.Has("line 1950") ? driver.Get("line 1950").ViewBounds.Y : float.NaN)
            .IsEqualTo(90f);
    }

    [Test]
    public async Task An_animated_scroll_to_an_index_with_smooth_scrolling_off_lands_at_once_and_stops_a_running_glide()
    {
        var state = new ListState(Line.Many(1000));
        using var driver = state.Render();
        state.Scroll.ScrollToIndex(500, animate: true);
        driver.Frame();
        driver.View.Context.SmoothScrolling = false;

        state.Scroll.ScrollToIndex(20, ScrollAlign.Start, animate: true);
        driver.Settle();

        await Assert
            .That(driver.Has("line 20") ? driver.Get("line 20").ViewBounds.Y : float.NaN)
            .IsEqualTo(0f);
    }

    [Test]
    public async Task An_arrow_stops_a_running_glide_and_shows_the_row_it_moves_to()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Focus(driver.Get("line 0"));
        state.Scroll.ScrollToIndex(500, animate: true);
        driver.Frame();

        driver.Press(Key.Down);

        var shown = driver.Get("line 1").ViewBounds;
        await Assert.That(shown.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(shown.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task Tab_enters_a_list_once_on_its_selected_row()
    {
        var lines = Line.Many(20);
        var state = new ListState(lines);
        state.Apply(new SelectionChange(SelectionAction.Replace, 5, 5));
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column))
                {
                    using (ui.Box(height: 20, focusable: true, id: "before")) { }
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: LineSlots.Rows,
                        selectionMode: SelectionMode.Single,
                        selection: state.Selection,
                        height: 150
                    );
                    using (ui.Box(height: 20, focusable: true, id: "after")) { }
                }
            },
            View
        );
        driver.Focus(driver.Get("before"));

        driver.Tab();

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("line 5"));

        driver.Tab();

        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("after"));
    }

    [Test]
    public async Task Control_toggles_and_shift_ranges_in_multiple_selection()
    {
        var lines = Line.Many(20);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Multiple);

        driver.Click(driver.Get("line 2"));
        driver.Click(driver.Get("line 5"), modifiers: ModifierKeys.Control);
        await Assert.That(Selected(driver.Get("list"))).IsEquivalentTo(["line 2", "line 5"]);

        driver.Click(driver.Get("line 7"), modifiers: ModifierKeys.Shift);
        await Assert
            .That(Selected(driver.Get("list")))
            .IsEquivalentTo(["line 5", "line 6", "line 7"]);
    }

    [Test]
    public async Task Control_a_in_multiple_selection_selects_every_row_though_the_last_is_selected_already()
    {
        var state = new ListState(Line.Many(4));
        using var driver = state.Render(SelectionMode.Multiple);
        driver.Click(driver.Get("line 3"));

        driver.Press(Key.A, ModifierKeys.Control);

        await Assert
            .That(Selected(driver.Get("list")))
            .IsEquivalentTo(["line 0", "line 1", "line 2", "line 3"]);
    }

    [Test]
    public async Task Enter_on_a_pressable_in_a_row_that_leaves_enter_to_its_form_runs_the_lists_action_and_south_presses_it()
    {
        var lines = Line.Many(3);
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: SpaceOnlyRows,
                    onAction: Callback<UiKey>.Of(log, static (l, key) => l.Add(key.ToString())),
                    height: 200
                ),
            View
        );
        driver.Focus(driver.Get("line 1"));

        driver.Press(Key.Enter);
        driver.Press(GamepadButton.South);

        await Assert.That(log.ToString()).IsEqualTo("1");
    }

    [Test]
    public async Task Space_on_a_pressable_in_a_multiple_selection_row_presses_it_and_leaves_the_selection()
    {
        var lines = Line.Many(3);
        var state = new ListState(lines);
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        log,
                        static (ui, log, line, _) =>
                        {
                            using (ui.Box(height: 20))
                            using (
                                ui.Box(
                                    width: 20,
                                    height: 20,
                                    onClick: Callback.Of(log, static l => l.Add("pressed")),
                                    pressKeys: PressKeys.Space,
                                    id: line.Name
                                )
                            ) { }
                        }
                    ),
                    selectionMode: SelectionMode.Multiple,
                    selection: state.Selection,
                    onSelectionChange: state.OnSelectionChange,
                    height: 200
                ),
            View
        );
        driver.Focus(driver.Get("line 1"));

        driver.Press(Key.Space);

        await Assert.That(log.ToString()).IsEqualTo("pressed");
        await Assert.That(state.Selection.Count).IsEqualTo(0);
    }

    [Test]
    public async Task A_press_on_a_pressable_inside_a_row_leaves_the_selection_while_one_beside_it_selects()
    {
        var lines = Line.Many(3);
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: SpaceOnlyRows,
                    selectionMode: SelectionMode.Single,
                    selection: state.Selection,
                    onSelectionChange: state.OnSelectionChange,
                    height: 200
                ),
            View
        );

        driver.Click(driver.Get("line 1"));
        var pressedInside = state.Selection.Count;
        var row = await Assert.That(driver.Get("line 1").Parent).IsNotNull();
        driver.Click(row, new Vector2(100, 10));

        await Assert.That(pressedInside).IsEqualTo(0);
        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)1);
    }

    [Test]
    public async Task A_grid_left_to_its_own_width_is_its_columns_of_its_widest_cell_wide()
    {
        var lines = Line.Many(9);
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Row, overflow: Overflow.ScrollX))
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: Squares,
                        columns: 3,
                        gap: 4,
                        height: 100,
                        id: "grid"
                    );
            },
            View
        );

        await Assert.That(driver.Get("grid").ViewBounds.Width).IsEqualTo(3 * 20f + 2 * 4f);
    }

    [Test]
    public async Task A_scrolled_list_going_from_one_column_to_three_and_back_keeps_the_item_its_first_line_starts_with()
    {
        var lines = Line.Many(300);
        var items = ItemsSource.From(lines);
        var columns = 1;
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var s = ui.ScrollHandle();
                scroll.Value = s;
                ui.VirtualList(
                    items: items,
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    columns: columns,
                    scroll: s,
                    height: 200,
                    id: "list"
                );
            },
            View
        );
        scroll.Value.ScrollTo(null, 400);
        driver.Settle();
        var one = FirstInView(driver);

        columns = 3;
        driver.Rerender();
        var three = FirstInView(driver);
        columns = 1;
        driver.Rerender();

        await Assert
            .That((one, three, FirstInView(driver)))
            .IsEqualTo(("line 20", "line 18", "line 18"));
    }

    static string? FirstInView(UiDriver driver)
    {
        var list = driver.Get("list");
        var top = list.ViewBounds.Y;
        Node? first = null;
        foreach (var root in Rows.Roots(list))
        {
            if (root.ViewBounds.Bottom <= top + 0.5f)
                continue;
            var at = root.ViewBounds;
            if (
                first is null
                || at.Y < first.ViewBounds.Y
                || (at.Y == first.ViewBounds.Y && at.X < first.ViewBounds.X)
            )
                first = root;
        }
        return first?.Id;
    }

    static readonly Slot<Line> Squares = Slot<Line>.Of(
        static (ui, _, _) =>
        {
            using (ui.Box(width: 20, height: 20)) { }
        }
    );

    static readonly Slot<Line> SpaceOnlyRows = Slot<Line>.Of(
        static (ui, line, _) =>
        {
            using (ui.Box(height: 20))
            using (
                ui.Box(
                    width: 20,
                    height: 20,
                    onClick: Callback.Of(static () => { }),
                    pressKeys: PressKeys.Space,
                    id: line.Name
                )
            ) { }
        }
    );

    [Test]
    public async Task A_matching_source_builds_no_row_for_what_doesnt_match_and_scrolls_by_source_index()
    {
        var source = new PickSource(200);
        var state = new Seen<ScrollHandle>();
        var seen = new HashSet<int>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Value = scroll;
                ui.VirtualList(
                    items: ItemsSource.Matching<Pick>(source),
                    itemKey: Pick.ById,
                    item: Slot<Pick>.Of(
                        seen,
                        static (ui, s, pick, _) =>
                        {
                            s.Add(pick.Id);
                            using (ui.Box(height: 20))
                                ui.Text(pick.Name);
                        }
                    ),
                    scroll: scroll,
                    height: 200
                );
            },
            View
        );

        var scroll = state.Value;
        scroll.ScrollToIndex(150);
        driver.Settle();

        await Assert.That(seen.All(static id => id % 2 == 0)).IsTrue();
        var shown = driver.GetText("pick 150").ViewBounds;
        await Assert.That(shown.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(shown.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task With_no_items_the_empty_content_fills_the_viewport()
    {
        var lines = new ObservableList<Line>();
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    empty: Slot.Of(static ui =>
                    {
                        using (ui.Box(id: "empty"))
                            ui.Text("nothing");
                    }),
                    padding: 10,
                    height: 200
                ),
            View
        );

        await Assert.That(driver.Get("empty").ViewBounds).IsEqualTo(new Rect(0, 0, 300, 200));

        lines.Add(new Line { Id = 1, Name = "line 1" });
        driver.Settle();

        await Assert.That(driver.Has("empty")).IsFalse();
        await Assert.That(driver.Get("line 1").ViewBounds.Y).IsEqualTo(10f);
    }

    [Test]
    public async Task A_list_sized_to_its_rows_keeps_its_widest_rows_width_once_scrolled_past_it()
    {
        var lines = Line.Many(1000, height: 100);
        lines[0].Height = 300;
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start))
                {
                    var scroll = ui.ScrollHandle();
                    state.Scroll = scroll;
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: Slot<Line>.Of(
                            static (ui, line, _) =>
                            {
                                using (ui.Box(width: line.Height, height: 20)) { }
                            }
                        ),
                        scroll: scroll,
                        height: 200,
                        id: "list"
                    );
                }
            },
            View
        );
        var before = driver.Get("list").ViewBounds.Width;

        var scroll = state.Scroll;
        await Assert.That(scroll.IsNone).IsFalse();
        scroll.ScrollTo(null, 10000);
        driver.Settle();

        await Assert.That((before, driver.Get("list").ViewBounds.Width)).IsEqualTo((300f, 300f));
    }

    [Test]
    public async Task A_row_wider_than_the_grid_a_boxed_list_shares_a_column_with_widens_neither_once_scrolled_past()
    {
        var lines = Line.Many(1000, height: 100);
        lines[500].Height = 900;
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Grid(
                        columns: new GridTracks(Track.Fr(1)),
                        rows: new GridTracks(Track.Auto, Track.Fr(1)),
                        width: 440,
                        height: 300
                    )
                )
                {
                    using (ui.Box(height: 20, row: 1, id: "header")) { }
                    using (ui.Box(direction: Direction.Column, row: 2, minHeight: 0))
                    {
                        var scroll = ui.ScrollHandle();
                        state.Scroll = scroll;
                        ui.VirtualList(
                            items: state.Items,
                            itemKey: Line.ById,
                            item: Slot<Line>.Of(
                                static (ui, line, _) =>
                                {
                                    using (ui.Box(width: line.Height, height: 20)) { }
                                }
                            ),
                            scroll: scroll,
                            grow: 1,
                            basis: 0,
                            id: "list"
                        );
                    }
                }
            },
            new Size(600, 400)
        );

        state.Scroll.ScrollToShown(500);
        driver.Settle();
        state.Scroll.ScrollTo(null, 0);
        driver.Settle();

        await Assert
            .That((driver.Get("header").ViewBounds.Width, driver.Get("list").ViewBounds.Width))
            .IsEqualTo((440f, 440f));
    }

    [Test]
    public async Task A_list_an_auto_column_fits_beside_a_share_of_the_rest_keeps_its_widest_row_clear_of_its_bar()
    {
        var lines = Line.Many(200, height: 100);
        lines[3].Height = 220;
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Grid(
                        columns: new GridTracks(Track.Auto, Track.Fr(1)),
                        rows: new GridTracks(Track.Fr(1)),
                        width: 500,
                        height: 300
                    )
                )
                {
                    var scroll = ui.ScrollHandle();
                    state.Scroll = scroll;
                    ui.VirtualList(
                        items: state.Items,
                        itemKey: Line.ById,
                        item: Slot<Line>.Of(
                            static (ui, line, _) =>
                            {
                                using (ui.Box(width: line.Height, height: 20)) { }
                            }
                        ),
                        scroll: scroll,
                        gutter: ScrollAreaBar.Gutter(ScrollbarVisibility.Auto),
                        column: 1
                    );
                    using (ui.Box(column: 2)) { }
                }
            },
            new Size(600, 400)
        );
        driver.Settle();

        await Assert.That(state.Scroll.Viewport.Width).IsEqualTo(220d);
    }

    [Test]
    public async Task A_list_keeping_room_for_its_bar_lays_out_at_each_size_as_it_would_first_shown_there()
    {
        var five = ItemsSource.From(Line.Many(5));
        var size = new Size(300, 90);
        var row = Slot<Line>.Of(
            static (ui, _, _) =>
            {
                using (ui.Box(width: 402, height: 30)) { }
            }
        );
        UiDriver Render() =>
            UiDriver.Render(
                ui =>
                {
                    using (
                        ui.Box(width: size.Width, height: size.Height, direction: Direction.Column)
                    )
                    using (
                        ui.Box(
                            direction: Direction.Column,
                            grow: 1,
                            basis: 0,
                            overflow: Overflow.ScrollX,
                            gutter: ScrollAreaBar.Gutter(
                                ScrollbarVisibility.Hidden,
                                ScrollbarVisibility.Auto
                            )
                        )
                    )
                        ui.VirtualList(
                            items: five,
                            itemKey: Line.ById,
                            item: row,
                            rowHeight: 30,
                            fixedRowHeight: true,
                            gutter: ScrollAreaBar.Gutter(ScrollbarVisibility.Auto),
                            grow: 1,
                            minWidth: Length.Full,
                            id: "list"
                        );
                },
                new Size(1200, 700)
            );
        var differ = new List<string>();
        for (var w = 402f; w <= 414f; w += 12f)
        {
            for (var h = 146f; h <= 166f; h += 4f)
            {
                size = new Size(300, 90);
                using var resized = Render();
                size = new Size(w, h);
                resized.Rerender();
                resized.Settle();
                using var fresh = Render();
                if (resized.Get("list").ViewBounds != fresh.Get("list").ViewBounds)
                    differ.Add($"{w}x{h}");
            }
        }

        await Assert.That(differ).IsEmpty();
    }

    [Test]
    public async Task A_rows_own_height_stands_across_a_horizontal_list()
    {
        var lines = Line.Many(3, height: 40);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        static (ui, line, _) =>
                        {
                            using (ui.Box(width: 88, height: line.Height, id: line.Name)) { }
                        }
                    ),
                    horizontal: true,
                    height: 112
                ),
            View
        );

        await Assert.That(driver.Get("line 1").ViewBounds).IsEqualTo(new Rect(88, 0, 88, 40));
    }

    [Test]
    public async Task A_list_in_a_grids_fr_row_realizes_only_the_rows_in_reach()
    {
        var lines = Line.Many(1000);
        var seen = new HashSet<int>();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Grid(
                        columns: new GridTracks(Track.Px(250)),
                        rows: new GridTracks(Track.Auto, Track.Fr(1))
                    )
                )
                {
                    ui.Text("Head");
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: LineSlots.Seen(seen)
                    );
                }
            },
            View
        );

        await Assert.That(seen.Max()).IsLessThan(20);
    }

    [Test]
    public async Task A_row_whose_root_changed_while_its_list_was_collapsed_leaves_the_node_another_row_took_as_it_was()
    {
        var swap = new Model();
        var later = new ObservableList<string> { "b" };
        var collapsed = false;
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                ui.VirtualList(
                    items: ItemsSource.From(later),
                    itemKey: Words.ByText,
                    item: Slot<string>.Of(
                        static (ui, item, _) =>
                        {
                            using (ui.Box(width: 50, height: 20, id: item)) { }
                        }
                    ),
                    selectionMode: SelectionMode.Single,
                    selection: Everything.Selected,
                    height: 60
                );
                using (ui.Box(collapsed: collapsed))
                    ui.VirtualList(
                        items: Words.Of("a"),
                        itemKey: Words.ByText,
                        item: Slot<string>.Of(
                            swap,
                            static (ui, s, _, _) =>
                            {
                                if (s.On)
                                    using (ui.Box(width: 50, height: 20, key: 1)) { }
                                else
                                    using (ui.Box(width: 50, height: 20, key: 2)) { }
                            }
                        ),
                        selectionMode: SelectionMode.Single,
                        selection: Everything.Selected,
                        height: 60
                    );
            }
        });
        collapsed = true;
        driver.Rerender();

        swap.On = true;
        driver.Frame();
        later.Add("c");
        driver.Frame();
        collapsed = false;
        driver.Rerender();

        await Assert
            .That(driver.Get("c").States & InputStates.Selected)
            .IsEqualTo(InputStates.Selected);
    }

    [Test]
    public async Task A_list_whose_call_site_changes_its_item_type_shows_only_the_new_items_rows()
    {
        var numbers = false;
        using var driver = UiDriver.Render(ui => Listed(ui, numbers));

        numbers = true;
        driver.Rerender();

        await Assert.That(driver.All<VirtualListRow>().Count).IsEqualTo(2);
    }

    static readonly IItemsSource<string> Letters = Words.Of("a", "b", "c");

    static readonly IItemsSource<int> Digits = ItemsSource.From(new[] { 1, 2 });

    [FramePath]
    static void Listed(
        Ui ui,
        bool numbers,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        if (numbers)
            Show(ui, Digits, KeyOf<int>.Of(static n => n), file, line);
        else
            Show(ui, Letters, Words.ByText, file, line);
    }

    [FramePath]
    static void Show<T>(
        Ui ui,
        IItemsSource<T> items,
        KeyOf<T> key,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.VirtualList(
            items: items,
            itemKey: key,
            item: Slot<T>.Of(
                static (ui, _, _) =>
                {
                    using (ui.Box(width: 50, height: 20)) { }
                }
            ),
            height: 100,
            file: file,
            line: line
        );

    [Test]
    public async Task A_list_a_grids_auto_column_measures_with_no_height_limit_realizes_only_the_rows_in_reach_goes_idle_and_faults_nothing()
    {
        var lines = Line.Many(200);
        var seen = new HashSet<int>();
        var shown = false;
        using var driver = UiDriver.Render(
            ui =>
            {
                if (!shown)
                    return;
                using (ui.Grid(rows: new GridTracks(Track.Auto, Track.Fr(1))))
                {
                    ui.Text("Head");
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: Slot<Line>.Of(
                            seen,
                            static (ui, s, line, _) =>
                            {
                                s.Add(line.Id);
                                using (ui.Box(width: 50 + line.Id, height: 20)) { }
                            }
                        ),
                        justifySelf: AlignSelf.Start
                    );
                }
            },
            View
        );
        shown = true;
        driver.Rerender();
        driver.View.Size = new Size(320, 200);
        driver.Settle();

        driver.Frame();

        await Assert.That(seen.Max()).IsLessThan(20);
        await Assert.That(driver.Stats.Layouts).IsEqualTo(0);
    }

    [Test]
    public async Task A_list_left_with_no_height_limit_faults_once()
    {
        var lines = Line.Many(50);
        var faults = new List<Exception>();
        var shown = false;
        using var driver = UiDriver.Render(
            ui =>
            {
                if (!shown)
                    return;
                using (ui.Box(direction: Direction.Column, overflow: Overflow.ScrollY, height: 200))
                    ui.VirtualList(
                        items: ItemsSource.From(lines),
                        itemKey: Line.ById,
                        item: Squares
                    );
            },
            View,
            onFault: faults.Add
        );
        shown = true;
        driver.Rerender();
        driver.Settle();
        driver.Frame();

        await Assert.That(faults.Count).IsEqualTo(1);
        await Assert.That(faults[0]).IsTypeOf<InvalidOperationException>();
    }

    [Test]
    public async Task Items_sharing_a_key_fault_once_and_scrolling_among_them_leaves_no_row_behind()
    {
        var lines = Line.Many(200);
        var items = ItemsSource.From(lines);
        var faults = new List<Exception>();
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var s = ui.ScrollHandle();
                scroll.Value = s;
                ui.VirtualList(
                    items: items,
                    itemKey: Paired,
                    item: LineSlots.Rows,
                    scroll: s,
                    height: 200,
                    id: "list"
                );
            },
            View,
            onFault: faults.Add
        );
        var start = Rows.Realized(driver.Get("list")).Count;

        for (var i = 0; i < 6; i++)
        {
            scroll.Value.ScrollTo(null, 10 + i * 3);
            driver.Settle();
        }
        scroll.Value.ScrollTo(null, 0);
        driver.Settle();

        await Assert.That(Rows.Realized(driver.Get("list")).Count).IsEqualTo(start);
        await Assert.That(faults.Count).IsEqualTo(1);
    }

    static readonly KeyOf<Line> Paired = KeyOf<Line>.Of(static line => line.Id / 2);

    [Test]
    public async Task A_single_selection_reports_no_click_or_space_on_its_selected_row_nor_a_modified_arrow_and_an_arrow_on_the_focused_list_keeps_the_focus_there()
    {
        var lines = Line.Many(20);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);

        driver.Click(driver.Get("line 2"));
        driver.Click(driver.Get("line 2"));
        driver.Press(Key.Space);
        driver.Press(Key.Down, ModifierKeys.Control);
        driver.Press(Key.Down, ModifierKeys.Alt);
        var still = (state.Reports, state.Selection.Single, driver.Focused?.Id);
        driver.Focus(driver.Get("list"));
        driver.Press(Key.Down);

        await Assert.That(still).IsEqualTo((1, (UiKey?)2, "line 2"));
        await Assert.That(state.Selection.Single).IsEqualTo((UiKey)3);
        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("list"));
    }

    [Test]
    public async Task A_horizontal_list_steps_on_left_and_right_and_leaves_up_and_down_alone()
    {
        var lines = Line.Many(10);
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        static (ui, line, _) =>
                        {
                            using (ui.Box(width: 40, height: 20, id: line.Name)) { }
                        }
                    ),
                    horizontal: true,
                    selectionMode: SelectionMode.Single,
                    selection: state.Selection,
                    onSelectionChange: state.OnSelectionChange,
                    height: 20
                ),
            View
        );
        driver.Click(driver.Get("line 1"));
        var steps = new List<UiKey?>();

        foreach (var key in (Key[])[Key.Right, Key.Right, Key.Left, Key.Down, Key.Up])
        {
            driver.Press(key);
            steps.Add(state.Selection.Single);
        }

        await Assert.That(string.Join(" ", steps)).IsEqualTo("2 3 2 2 2");
    }

    [Test]
    public async Task Page_down_and_up_go_to_the_last_or_first_whole_row_in_view_then_a_page_further()
    {
        var lines = Line.Many(10_000);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Click(driver.Get("line 0"));
        var steps = new List<UiKey?>();

        foreach (var key in (Key[])[Key.PageDown, Key.PageDown, Key.PageUp, Key.PageUp])
        {
            driver.Press(key);
            steps.Add(state.Selection.Single);
        }

        await Assert.That(string.Join(" ", steps)).IsEqualTo("9 19 10 0");
        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("line 0"));
    }

    [Test]
    public async Task A_selected_rows_container_recycled_for_another_item_shows_it_unselected_and_the_selection_returns_with_its_item()
    {
        var lines = Line.Many(100);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Click(driver.Get("line 2"));
        driver.Focus(driver.Get("list"));

        var scroll = state.Scroll;
        scroll.ScrollTo(null, 1500);
        driver.Settle();
        var far = Selected(driver.Get("list"));
        scroll.ScrollTo(null, 0);
        driver.Settle();

        await Assert.That(far).IsEmpty();
        await Assert.That(Selected(driver.Get("list"))).IsEquivalentTo(["line 2"]);
    }

    [Test]
    public async Task A_list_follows_inserts_moves_replaces_and_removes_in_order_from_an_observable_list()
    {
        var lines = Line.Many(5);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    realizeAll: true,
                    id: "list"
                ),
            View
        );
        var shown = new List<string>();
        void Check()
        {
            driver.Settle();
            var expected = new List<string?>();
            foreach (var line in lines)
                expected.Add(line.Name);
            shown.Add(Rows.Ids(driver.Get("list")).SequenceEqual(expected) ? "ok" : "off");
        }

        lines.Insert(1, new Line { Id = 10, Name = "line 10" });
        Check();
        lines.Move(0, 3);
        Check();
        lines[2] = new Line { Id = 11, Name = "line 11" };
        Check();
        lines.RemoveAt(4);
        Check();

        await Assert.That(string.Join(" ", shown)).IsEqualTo("ok ok ok ok");
    }

    [Test]
    public async Task A_list_refilled_in_a_new_order_keeps_each_staying_items_row_and_the_selection_on_its_item()
    {
        var lines = Line.Many(10);
        var state = new ListState(lines);
        using var driver = state.Render(SelectionMode.Single);
        driver.Click(driver.Get("line 8"));
        var rows = new Dictionary<string, long>();
        foreach (var line in lines)
            rows[line.Name] = driver.MountId(driver.Get<LineRow>(line.Name));
        var order = new[] { 8, 0, 1, 3, 4, 5, 6, -1, 7, 9 };
        var kept = new List<Line>(lines);

        lines.Clear();
        foreach (var at in order)
            lines.Add(at < 0 ? new Line { Id = 100, Name = "line 100" } : kept[at]);
        driver.Settle();

        var moved = 0;
        foreach (var at in order)
        {
            if (at >= 0 && driver.MountId(driver.Get<LineRow>("line " + at)) != rows["line " + at])
                moved++;
        }
        var expected = new List<string?>();
        foreach (var line in lines)
            expected.Add(line.Name);
        await Assert
            .That(Rows.Ids(driver.Get("list")))
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(moved).IsEqualTo(0);
        await Assert.That(Selected(driver.Get("list"))).IsEquivalentTo(["line 8"]);
    }

    [Test]
    public async Task A_list_out_of_the_view_listens_to_nothing_and_shown_again_shows_what_changed_meanwhile()
    {
        var items = new Counted<Line>(Line.Many(1));
        var shown = new Model { On = true };
        using var driver = UiDriver.Render(
            ui =>
            {
                if (shown.On)
                    ui.VirtualList(
                        items: items,
                        itemKey: Line.ById,
                        item: LineSlots.Rows,
                        height: 200,
                        id: "list"
                    );
            },
            View
        );
        var listening = items.Listeners;

        shown.On = false;
        driver.Settle();
        var away = items.Listeners;
        items.Items.Add(new Line { Id = 1, Name = "line 1" });
        shown.On = true;
        driver.Settle();

        await Assert.That((listening, away)).IsEqualTo((1, 0));
        await Assert
            .That(string.Join(", ", Rows.Ids(driver.Get("list"))))
            .IsEqualTo("line 0, line 1");
    }

    [Test]
    public async Task A_list_keeps_no_more_spare_rows_than_it_shows()
    {
        var lines = Line.Many(100);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    realizeAll: true,
                    id: "list"
                ),
            View
        );

        for (var i = 0; i < 98; i++)
            lines.RemoveAt(0);
        driver.Settle();
        var shrunk = RowNodes(driver.Get("list"));
        lines.Clear();
        driver.Settle();
        var cleared = RowNodes(driver.Get("list"));

        await Assert.That(shrunk).IsLessThanOrEqualTo(4);
        await Assert.That(cleared).IsEqualTo(0);
    }

    [Test]
    public async Task The_extent_counts_rows_never_realized_at_the_estimate_so_items_appended_past_them_grow_it()
    {
        var lines = Line.Many(50);
        var state = new ListState(lines);
        using var driver = state.Render();
        var scroll = state.Scroll;
        var before = scroll.Extent.Height;

        for (var i = 50; i < 60; i++)
            lines.Add(new Line { Id = i, Name = "line " + i });
        driver.Settle();

        await Assert.That((before, scroll.Extent.Height)).IsEqualTo((1000f, 1200f));
    }

    [Test]
    public async Task A_million_rows_down_each_row_sits_its_whole_height_from_the_next_and_one_revealed_lands_at_the_top()
    {
        var items = ItemsSource.From<int>(Enumerable.Range(0, 1_000_000).ToArray());
        var scroll = default(ScrollHandle);
        var revealed = new Seen<NodeRef>();
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll = ui.ScrollHandle();
                ui.VirtualList(
                    items: items,
                    itemKey: KeyOf<int>.Of(static i => i),
                    item: Slot<int>.Of(
                        revealed,
                        static (ui, revealed, i, _) =>
                        {
                            var at = ui.Ref();
                            if (i == 999_990)
                                revealed.Value = at;
                            using (
                                ui.Box(
                                    height: 25,
                                    nodeRef: at,
                                    id: i.ToString(CultureInfo.InvariantCulture)
                                )
                            ) { }
                        }
                    ),
                    scroll: scroll,
                    height: 200,
                    id: "list"
                );
            },
            View
        );
        scroll.ScrollToEnd();
        driver.Settle();

        var misplaced = new List<string?>();
        foreach (var root in Rows.Roots(driver.Get("list")))
        {
            if (
                root.Id is not { } id
                || root.ViewBounds.Bottom
                    != 200f - 25f * (999_999 - int.Parse(id, CultureInfo.InvariantCulture))
            )
                misplaced.Add(root.Id);
        }
        revealed.Value.ScrollIntoView();
        driver.Settle();

        await Assert.That(misplaced).IsEmpty();
        await Assert.That(driver.Get("999990").ViewBounds.Y).IsEqualTo(0f);
    }

    [Test]
    public async Task A_million_rows_down_a_scroll_by_a_pixel_moves_the_offset_and_the_rows_a_pixel()
    {
        var rows = new MillionRows();
        using var driver = rows.Render();
        rows.Scroll.ScrollToEnd();
        driver.Settle();
        var (offset, y) = (rows.Scroll.Offset.Y, driver.Get("marked").ViewBounds.Y);

        rows.Scroll.ScrollBy(new ScrollOffset(0, -1));
        driver.Settle();

        await Assert.That(rows.Scroll.Offset.Y - offset).IsEqualTo(-1d);
        await Assert.That(driver.Get("marked").ViewBounds.Y - y).IsEqualTo(1f);
    }

    [Test]
    public async Task A_horizontal_list_lays_its_items_in_a_row_and_realizes_only_those_in_reach()
    {
        var lines = Line.Many(100);
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Scroll = scroll;
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        static (ui, line, _) =>
                        {
                            using (ui.Box(width: 100, height: 20, id: line.Name)) { }
                        }
                    ),
                    horizontal: true,
                    scroll: scroll,
                    width: 200,
                    height: 20,
                    id: "list"
                );
            },
            View
        );

        var scroll = state.Scroll;
        scroll.ScrollTo(1000, null);
        driver.Settle();

        await Assert.That(scroll.Extent.Width).IsEqualTo(10_000f);
        await Assert.That(driver.Get("line 10").ViewBounds).IsEqualTo(new Rect(0, 0, 100, 20));
        await Assert.That(driver.Get("line 11").ViewBounds.X).IsEqualTo(100f);
        await Assert.That(Rows.Ids(driver.Get("list")).Count).IsLessThan(6);
    }

    [Test]
    public async Task A_row_in_view_growing_leaves_the_rows_above_it_still()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 2000);
        driver.Settle();
        var top = driver.Get("line 100");

        lines[101].Height = 200;
        driver.Settle();

        await Assert.That(driver.Get("line 100")).IsSameReferenceAs(top);
        await Assert.That(top.ViewBounds.Y).IsEqualTo(0f);
        await Assert.That(scroll.Offset.Y).IsEqualTo(2000f);
    }

    [Test]
    public async Task Among_rows_of_mixed_heights_the_rows_in_view_stay_still_as_items_come_go_and_are_replaced_above_them_or_reset()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var items = new Counted<Line>(lines);
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Scroll = scroll;
                ui.VirtualList(
                    items: items,
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    scroll: scroll,
                    height: 200,
                    id: "list"
                );
            },
            View
        );
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 3000);
        driver.Settle();
        var name = InView(driver);
        var row = driver.Get(name);
        var y = row.ViewBounds.Y;
        var offset = scroll.Offset.Y;
        var moves = new List<string>();
        void Still(string step)
        {
            driver.Settle();
            if (driver.Get(name).ViewBounds.Y != y)
                moves.Add(step);
        }

        lines.Insert(0, new Line { Id = 2000, Name = "new" });
        Still("insert");
        var sameRow = driver.Get(name) == row;
        lines.RemoveAt(0);
        Still("remove");
        var back = scroll.Offset.Y;
        var first = FirstShown(driver, lines);
        lines[first] = new Line
        {
            Id = 3000,
            Name = "replaced",
            Height = lines[first].Height,
        };
        Still("replace first");
        lines.RemoveAt(FirstShown(driver, lines));
        Still("remove first");
        var kept = driver.Get(name) == row;
        items.Reset();
        Still("reset");

        await Assert.That(moves).IsEmpty();
        await Assert.That((sameRow, kept)).IsEqualTo((true, true));
        await Assert.That(back).IsEqualTo(offset);
    }

    static int RowNodes(Node list)
    {
        var count = 0;
        foreach (var _ in list.Children)
            count++;
        return count;
    }

    static string InView(UiDriver driver)
    {
        foreach (var root in Rows.Roots(driver.Get("list")))
        {
            if (root is { Id: { } id } && root.ViewBounds.Y >= 20f)
                return id;
        }
        throw new InvalidOperationException("No row shows.");
    }

    static int FirstShown(UiDriver driver, ObservableList<Line> lines)
    {
        foreach (var root in Rows.Roots(driver.Get("list")))
        {
            if (root.Id is not { } id)
                continue;
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].Name == id)
                    return i;
            }
        }
        throw new InvalidOperationException("No row shows.");
    }

    [Test]
    public async Task An_item_added_or_replaced_and_scrolled_to_in_the_same_frame_shows_whole()
    {
        var all = Line.Many(10);
        var allState = new ListState(all);
        using var stack = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                allState.Scroll = scroll;
                ui.VirtualList(
                    items: ItemsSource.From(all),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    realizeAll: true,
                    scroll: scroll,
                    height: 100
                );
            },
            View
        );
        var lines = Line.Many(100);
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Scroll = scroll;
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    scroll: scroll,
                    height: 100
                );
            },
            View
        );

        var allScroll = allState.Scroll;
        var scroll = state.Scroll;
        all.Add(new Line { Id = 10, Name = "line 10" });
        allScroll.ScrollToIndex(10);
        stack.Settle();
        lines[6] = new Line { Id = 600, Name = "line 600" };
        scroll.ScrollToIndex(6);
        driver.Settle();

        await Assert.That(stack.Get("line 10").ViewBounds.Y).IsEqualTo(80f);
        var replaced = driver.Get("line 600").ViewBounds;
        await Assert.That(replaced.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(replaced.Bottom).IsLessThanOrEqualTo(100f);
    }

    [Test]
    public async Task A_focused_row_is_kept_through_a_scroll_while_the_window_is_away_and_one_row_at_a_time()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        using var driver = state.Render();
        driver.Click(driver.Get("line 2"));
        var two = driver.Get("line 2");

        var scroll = state.Scroll;
        driver.WindowFocus(false);
        scroll.ScrollTo(null, 1000);
        driver.Settle();
        scroll.ScrollTo(null, 2000);
        driver.Settle();
        driver.WindowFocus(true);
        var away = (driver.Focused == two, driver.Get("line 2") == two);
        scroll.ScrollTo(null, 1000);
        driver.Settle();
        var fiftyTwo = driver.Get("line 52");
        driver.Focus(fiftyTwo);
        scroll.ScrollTo(null, 4000);
        driver.Settle();

        await Assert.That(away).IsEqualTo((true, true));
        await Assert.That(driver.Focused).IsSameReferenceAs(fiftyTwo);
        await Assert.That(driver.Get("line 52")).IsSameReferenceAs(fiftyTwo);
        await Assert.That(fiftyTwo.ViewBounds.Bottom).IsLessThanOrEqualTo(0f);
        await Assert.That(driver.Has("line 2")).IsFalse();
    }

    [Test]
    public async Task A_kept_focused_row_never_shows_in_the_viewport_wherever_its_estimate_falls()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var state = new ListState(lines);
        using var driver = state.Render();
        var scroll = state.Scroll;
        scroll.ScrollTo(null, 700);
        driver.Settle();
        var row = driver.Get("line 40");
        driver.Focus(row);
        var shownAt = new List<float>();

        for (var y = 1000f; y <= 12_000f; y += 50f)
        {
            scroll.ScrollTo(null, y);
            driver.Settle();
            if (row.ViewBounds.Bottom > 0f && row.ViewBounds.Y < 200f)
                shownAt.Add(y);
        }

        await Assert.That(shownAt).IsEmpty();
        await Assert.That(driver.Focused).IsSameReferenceAs(row);
    }

    [Test]
    public async Task A_kept_focused_row_among_rows_unlike_those_above_them_shows_where_it_is_revealed()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var state = new RevealState(lines, 58);
        using var driver = state.Render();
        state.Scroll.ScrollTo(null, 1200);
        driver.Settle();
        var row = driver.Get("line 58");
        driver.Focus(row);
        state.Scroll.ScrollTo(null, 30_000);
        driver.Settle();

        state.Revealed.ScrollIntoView();
        driver.Settle();

        await Assert.That(driver.Get("line 58")).IsSameReferenceAs(row);
        await Assert.That(row.ViewBounds.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(row.ViewBounds.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task A_kept_focused_row_with_no_room_above_rows_taller_than_it_shows_where_it_is_revealed()
    {
        var lines = Line.Many(1000);
        for (var i = 50; i < lines.Count; i++)
            lines[i].Height = 60;
        var state = new RevealState(lines, 10);
        using var driver = state.Render();
        var row = driver.Get("line 10");
        driver.Focus(row);
        for (var step = 0; step < 40; step++)
        {
            state.Scroll.ScrollBy(new Vector2(0, 150));
            driver.Settle();
        }

        state.Revealed.ScrollIntoView();
        driver.Settle();

        await Assert.That(driver.Get("line 10")).IsSameReferenceAs(row);
        await Assert.That(row.ViewBounds.Y).IsGreaterThanOrEqualTo(0f);
        await Assert.That(row.ViewBounds.Bottom).IsLessThanOrEqualTo(200f);
    }

    [Test]
    public async Task A_focused_rows_item_moved_in_and_out_of_the_realized_run_or_in_a_list_showing_every_row_keeps_the_same_focused_row()
    {
        var lines = Line.Many(200);
        var state = new ListState(lines);
        using var driver = state.Render();
        driver.Click(driver.Get("line 2"));
        var row = driver.Get("line 2");
        var followed = new List<bool>();

        foreach (var (from, to) in (ReadOnlySpan<(int, int)>)[(2, 3), (3, 150), (150, 151)])
        {
            lines.Move(from, to);
            driver.Settle();
            followed.Add(driver.Focused == row && driver.Get("line 2") == row);
        }
        var all = Line.Many(5);
        using var stack = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(all),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    realizeAll: true
                ),
            View
        );
        stack.Click(stack.Get("line 2"));
        var stacked = stack.Get("line 2");
        var y = stacked.ViewBounds.Y;
        all.Move(2, 3);
        stack.Frame();

        await Assert.That(followed).IsEquivalentTo([true, true, true]);
        await Assert.That(stack.Focused).IsSameReferenceAs(stacked);
        await Assert.That(stacked.ViewBounds.Y).IsEqualTo(y + 20f);
    }

    static UiDriver Boxes(
        ObservableList<Line> lines,
        Seen<ScrollHandle> scroll,
        float gap = 0,
        Action<UiContext>? context = null
    ) =>
        UiDriver.Render(
            ui =>
            {
                scroll.Value = ui.ScrollHandle();
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    gap: gap,
                    scroll: scroll.Value,
                    height: 200
                );
            },
            View,
            context: context
        );

    static Line New(int id) => new() { Id = id, Name = "new " + id };

    [Test]
    public async Task An_item_replaced_under_its_key_leaves_the_focus_on_the_control_inside_its_row()
    {
        var lines = Line.Many(3);
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        lines,
                        static (ui, lines, line, _) =>
                        {
                            using (ui.Box(height: 30))
                                ui.Checkbox(
                                    value: line.Name == "on",
                                    onValueChange: Callback<bool>.Of(
                                        lines,
                                        line,
                                        static (lines, line, on) =>
                                            lines[line.Id] = new Line
                                            {
                                                Id = line.Id,
                                                Name = on ? "on" : "off",
                                            }
                                    )
                                );
                        }
                    ),
                    height: 200
                ),
            View
        );
        Node Box() => UiDriver.RootOf(driver.All<Checkbox<bool>>()[1]);
        driver.Click(Box());

        driver.Press(Key.Space);
        driver.Press(Key.Space);
        driver.Press(Key.Space);

        await Assert.That(lines[1].Name).IsEqualTo("off");
        await Assert.That(driver.Focused).IsSameReferenceAs(Box());
    }

    [Test]
    public async Task Cards_that_overflow_only_in_the_columns_beside_no_bar_settle_with_it_kept()
    {
        var lines = Line.Many(4, height: 10);
        lines[3].Height = 100;
        using var driver = UiDriver.Render(
            ui =>
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    columnWidth: 50,
                    gutter: new ScrollGutter(12),
                    width: 205,
                    height: 80
                ),
            View
        );

        await Assert.That(driver.Get("line 3").ViewBounds.X).IsEqualTo(0f);
    }

    [Test]
    public async Task A_row_built_again_for_another_item_starts_unscrolled_and_with_no_cursor_in_the_list_it_holds()
    {
        var outer = Line.Many(100, height: 60);
        var inner = Line.Many(20);
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll.Value = ui.ScrollHandle();
                ui.VirtualList(
                    items: ItemsSource.From(outer),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        inner,
                        static (ui, inner, line, _) =>
                        {
                            using (ui.Box(height: line.Height, id: line.Name))
                                ui.VirtualList(
                                    items: ItemsSource.From(inner),
                                    itemKey: Line.ById,
                                    item: LineSlots.Inner,
                                    height: 60
                                );
                        }
                    ),
                    scroll: scroll.Value,
                    height: 200
                );
            },
            View
        );
        Node In(string name) => Nodes.Find(driver.Get(name), NodeKind.VirtualList);
        foreach (var name in (string[])["line 0", "line 1", "line 2"])
        {
            driver.Focus(In(name));
            for (var i = 0; i < 8; i++)
                driver.Press(Key.Down);
        }
        var moved = driver.ScrollOf(In("line 1")).Offset.Y;

        driver.View.ClearFocus();
        foreach (var to in (double[])[3000, 2800, 2600])
        {
            scroll.Value.ScrollTo(null, to);
            driver.Settle();
        }
        var offsets = new HashSet<double>();
        foreach (var root in Rows.Roots(Nodes.Find(driver.Root, NodeKind.VirtualList)))
            offsets.Add(driver.ScrollOf(In(root.Id ?? "")).Offset.Y);
        var reused = In("line 45");
        driver.Focus(reused);
        driver.Press(Key.Down);

        await Assert.That(moved).IsGreaterThan(0d);
        await Assert.That(offsets).IsEquivalentTo([0d]);
        await Assert.That(driver.ScrollOf(reused).Offset.Y).IsEqualTo(0d);
    }

    [Test]
    public async Task An_offset_asked_for_before_the_first_layout_is_reached_among_rows_taller_than_the_estimate()
    {
        var lines = Line.Many(200, height: 60);
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var handle = ui.ScrollHandle();
                if (scroll.Value.IsNone)
                {
                    scroll.Value = handle;
                    handle.ScrollTo(null, 9000);
                }
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    scroll: handle,
                    height: 200
                );
            },
            View
        );

        await Assert.That(scroll.Value.Offset.Y).IsEqualTo(9000d);
    }

    [Test]
    public async Task A_scroll_asked_for_as_the_items_are_swapped_is_theirs_while_one_an_arrow_made_goes_with_the_old()
    {
        var (first, second) = (Line.Many(100), Line.Many(200));
        var items = first;
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll.Value = ui.ScrollHandle();
                ui.VirtualList(
                    items: ItemsSource.From(items),
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    scroll: scroll.Value,
                    height: 200
                );
            },
            View
        );

        items = second;
        scroll.Value.ScrollToIndex(50, ScrollAlign.Start);
        driver.Rerender();
        var asked = scroll.Value.Offset.Y;
        driver.Focus(driver.Get("line 50"));
        driver.Press(Key.End, settle: false);
        items = first;
        driver.Rerender();

        await Assert.That((asked, scroll.Value.Offset.Y)).IsEqualTo((1000d, 0d));
    }

    [Test]
    public async Task Items_inserted_just_above_the_view_of_a_list_with_a_gap_leave_the_rows_in_view_still()
    {
        var lines = Line.Many(200);
        var scroll = new Seen<ScrollHandle>();
        using var driver = Boxes(lines, scroll, gap: 8);
        scroll.Value.ScrollTo(null, 1130);
        driver.Settle();
        var y = driver.Get("line 42").ViewBounds.Y;

        lines.Insert(39, New(1000));
        lines.Insert(39, New(1001));
        driver.Settle();

        await Assert.That(driver.Get("line 42").ViewBounds.Y).IsEqualTo(y);
    }

    [Test]
    public async Task A_glide_to_an_item_lands_on_it_though_others_come_above_it_on_the_way()
    {
        var lines = Line.Many(1000);
        var scroll = new Seen<ScrollHandle>();
        using var driver = Boxes(lines, scroll, context: static c => c.SmoothScrolling = true);
        scroll.Value.ScrollToIndex(500, ScrollAlign.Start, animate: true);
        driver.Frame();

        for (var i = 0; i < 5; i++)
            lines.Insert(0, New(2000 + i));
        driver.Settle();

        await Assert.That(driver.Get("line 500").ViewBounds.Y).IsEqualTo(0f);
    }

    [Test]
    public async Task An_arrow_across_a_grid_wider_than_the_box_scrolling_it_brings_the_cell_into_view()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(width: 300, height: 200, overflow: Overflow.ScrollX))
                    ui.VirtualList(
                        items: ItemsSource.From(Line.Many(12)),
                        itemKey: Line.ById,
                        item: LineSlots.Rows,
                        columns: 6,
                        width: 1200,
                        shrink: 0,
                        height: 200
                    );
            },
            View
        );
        driver.Focus(driver.Get("line 0"));

        for (var i = 0; i < 5; i++)
            driver.Press(Key.Right);

        await Assert.That(driver.Get("line 5").ViewBounds.Right).IsEqualTo(300f);
    }

    static List<string> Selected(Node list)
    {
        var names = new List<string>();
        foreach (var root in Rows.Roots(list))
        {
            if ((root.States & InputStates.Selected) != 0 && root.Id is { } id)
                names.Add(id);
        }
        return names;
    }
}
