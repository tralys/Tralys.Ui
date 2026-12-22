using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;
using TUnit.Assertions.Enums;
using static Tralys.Ui.Tests.Paints;
using static Tralys.Ui.Tests.Rows;

namespace Tralys.Ui.Tests;

public sealed class ListBoxTests
{
    static UiDriver Single(
        ListPick pick,
        IItemsSource<string> items,
        float height = 0,
        Func<string, bool>? disabled = null,
        bool activates = false,
        SelectionMode? mode = null
    ) =>
        UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    itemDisabled: disabled is null ? default : Query<string, bool>.Of(disabled),
                    selectionMode: mode,
                    value: pick.Value,
                    onValueChange: pick.OnValueChange,
                    onItemActivate: activates ? pick.OnActivate : default,
                    width: 200,
                    height: height > 0 ? height : Length.Auto
                ),
            new Size(400, 300)
        );

    static UiDriver Multiple(ListPick pick) =>
        UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: pick.Items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    selectionMode: SelectionMode.Multiple,
                    selection: pick.Selection,
                    onSelectionChange: pick.OnSelectionChange,
                    width: 200
                ),
            new Size(400, 300)
        );

    [Test]
    public async Task Control_presses_toggle_rows_in_and_out_and_a_selected_row_fills_in_the_accent()
    {
        var pick = new ListPick();
        using var driver = Multiple(pick);

        foreach (var text in (string[])["a", "c", "a", "d"])
            driver.Click(Of(driver, text), modifiers: ModifierKeys.Control);

        await Assert.That(pick.Selected()).IsEqualTo("c d");
        await Assert.That(IsSelected(driver, "a")).IsFalse();
        await Assert.That(Of(driver, "a").Visual.Background.IsVisible).IsFalse();
        await Assert
            .That(Of(driver, "d").Visual.Background)
            .IsEqualTo(Dark(ComponentColor.RowBgSelected));
        await Assert.That(Of(driver, "d").Inherit.Color).IsEqualTo(Dark(ColorToken.FgAccent));
    }

    [Test]
    public async Task A_list_that_doesnt_fill_its_selection_marks_the_selected_row_by_its_accent_text_alone()
    {
        var pick = new ListPick();
        using var driver = UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: pick.Items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    value: "b",
                    fillsSelection: false,
                    width: 200
                ),
            new Size(400, 300)
        );

        await Assert
            .That((Of(driver, "b").Visual.Background.IsVisible, Of(driver, "b").Inherit.Color))
            .IsEqualTo((false, Dark(ColorToken.FgAccent)));
    }

    [Test]
    public async Task Multiple_selection_arrows_move_without_selecting_and_space_toggles_the_item_reached_wherever_it_went()
    {
        var words = Words.List("a", "b", "c", "d");
        var pick = new ListPick { Items = ItemsSource.From(words) };
        using var driver = Multiple(pick);

        driver.Click(Of(driver, "a"));
        driver.Press(Key.Down);
        driver.Press(Key.Down);
        var arrowed = pick.Toggled.Count;
        driver.Press(Key.Space);
        var added = pick.Selected();
        words.Insert(0, "z");
        driver.Settle();
        driver.Press(Key.Space);

        await Assert.That(arrowed).IsEqualTo(1);
        await Assert.That(added).IsEqualTo("a c");
        await Assert.That(pick.Selected()).IsEqualTo("a");
    }

    [Test]
    public async Task A_press_whose_report_takes_its_item_out_leaves_the_focus_on_the_list()
    {
        var words = Words.List("a", "b", "c");
        var pick = new ListPick();
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: ItemsSource.From(words),
                itemKey: Words.ByText,
                itemText: Words.Text,
                value: pick.Value,
                onValueChange: Callback<UiKey>.Of(
                    words,
                    static (w, key) => w.Remove(key.ToString())
                ),
                width: 200
            )
        );
        driver.Focus(Of(driver, "a"));

        driver.Click(Of(driver, "b"));

        await Assert.That(Shown(driver)).IsEquivalentTo(["a", "c"]);
        await Assert.That(driver.Focused).IsSameReferenceAs(List(driver));
    }

    [Test]
    public async Task Down_reports_and_scrolls_to_each_next_row_to_the_end_and_home_goes_back_to_the_first()
    {
        var pick = new ListPick { Value = "0" };
        using var driver = Single(pick, ItemsSource.From(Words.Numbered(20)), height: 100);
        driver.Focus(Of(driver, "0"));

        for (var i = 0; i < 19; i++)
            driver.Press(Key.Down);
        var last = Of(driver, "19").ViewBounds;
        var list = List(driver).ViewBounds;
        driver.Press(Key.Home);

        await Assert
            .That(string.Join(" ", pick.Reports))
            .IsEqualTo("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 0");
        await Assert.That(last.Bottom).IsEqualTo(list.Bottom);
        await Assert.That(IsSelected(driver, "0")).IsTrue();
        await Assert.That(driver.Focused).IsSameReferenceAs(Of(driver, "0"));
    }

    [Test]
    public async Task Page_down_onto_a_disabled_row_goes_on_to_the_next_enabled_one()
    {
        var pick = new ListPick();
        using var driver = Single(
            pick,
            ItemsSource.From(Words.Numbered(40)),
            height: 120,
            disabled: static text => text.Length == 1 && text != "0"
        );
        driver.Click(Of(driver, "0"));

        driver.Press(Key.PageDown);

        await Assert.That(string.Join(" ", pick.Reports)).IsEqualTo("0 10");
        await Assert.That(driver.Focused).IsSameReferenceAs(Of(driver, "10"));
    }

    [Test]
    [Arguments(ListLayout.Rows, "Up Down")]
    [Arguments(ListLayout.Horizontal, "Left Right")]
    [Arguments(ListLayout.Grid, "Left Up Right Down")]
    public async Task At_its_ends_the_arrows_along_its_layout_keep_the_focus_in_it_and_the_others_pass_it_on(
        ListLayout layout,
        string kept
    )
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Center))
                {
                    using (ui.Box(width: 20, height: 20, focusable: true)) { }
                    using (ui.Box(align: Align.Center))
                    {
                        using (ui.Box(width: 20, height: 20, focusable: true)) { }
                        ui.ListBox(
                            items: Words.Of("a", "b"),
                            itemKey: Words.ByText,
                            itemText: Words.Text,
                            card: Card,
                            layout: layout,
                            itemWidth: 50,
                            itemHeight: 50,
                            realizeAll: true,
                            width: 200,
                            height: 100
                        );
                        using (ui.Box(width: 20, height: 20, focusable: true)) { }
                    }
                    using (ui.Box(width: 20, height: 20, focusable: true)) { }
                }
            },
            new Size(400, 300)
        );
        var held = new List<Key>();

        foreach (var (end, key) in Ends)
        {
            driver.Focus(Of(driver, end));
            driver.Press(key);
            if (driver.Focused == Of(driver, end))
                held.Add(key);
        }

        await Assert.That(string.Join(" ", held)).IsEqualTo(kept);
    }

    static readonly Slot<string> Card = Slot<string>.Of(static (ui, text, _) => ui.Text(text));

    static readonly (string End, Key Key)[] Ends =
    [
        ("a", Key.Left),
        ("a", Key.Up),
        ("b", Key.Right),
        ("b", Key.Down),
    ];

    [Test]
    public async Task Enter_activates_the_focused_item_only_where_there_is_one_and_a_handler_and_otherwise_goes_on()
    {
        var pick = new ListPick();
        using var driver = Single(pick, Words.Of("a", "b", "c"), activates: true);
        var bare = new ListPick();
        using var unhandled = Single(bare, Words.Of("a", "b"));

        driver.Focus(List(driver));
        var onNothing = driver.KeyDown(Key.Enter);
        driver.KeyUp(Key.Enter);
        driver.Click(Of(driver, "b"));
        var onB = driver.KeyDown(Key.Enter);
        driver.KeyUp(Key.Enter);
        unhandled.Click(Of(unhandled, "a"));
        var withoutHandler = unhandled.KeyDown(Key.Enter);

        await Assert.That(onNothing).IsFalse();
        await Assert.That(onB).IsTrue();
        await Assert.That(pick.Activated).IsEquivalentTo(["b"]);
        await Assert.That(withoutHandler).IsFalse();
    }

    [Test]
    public async Task A_value_whose_item_leaves_shows_nothing_selected_and_a_selected_item_moved_stays_selected()
    {
        var words = Words.List("a", "b", "c");
        var pick = new ListPick { Value = "c" };
        using var driver = Single(pick, ItemsSource.From(words));

        words.Remove("c");
        driver.Settle();
        var leftOver = Shown(driver).Count(text => IsSelected(driver, text));
        pick.Value = "b";
        driver.Settle();
        words.Move(0, 1);
        driver.Settle();

        await Assert.That(leftOver).IsEqualTo(0);
        await Assert.That(IsSelected(driver, "b")).IsTrue();
        await Assert.That(IsSelected(driver, "a")).IsFalse();
        await Assert.That(pick.Reports).IsEmpty();
    }

    [Test]
    public async Task A_new_items_list_shows_from_the_top_and_a_reset_of_the_same_keeps_the_offset()
    {
        var shelf = new Shelf(200);
        IItemsSource<string> items = shelf;
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll.Value = ui.ScrollHandle();
                ui.ListBox(
                    items: items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    scroll: scroll.Value,
                    width: 200,
                    height: 100
                );
            },
            new Size(400, 300)
        );

        var handle = scroll.Value;
        handle.ScrollTo(null, 300f);
        driver.Settle();
        shelf.Reverse();
        driver.Settle();
        var kept = handle.Offset.Y;
        items = new Shelf(200);
        driver.Rerender();

        await Assert.That(kept).IsEqualTo(300f);
        await Assert.That(handle.Offset.Y).IsEqualTo(0f);
    }

    [Test]
    public async Task Its_vertical_bar_stands_beside_the_overflowing_rows_and_hidden_they_scroll_with_none()
    {
        IItemsSource<string> items = new Shelf(200);
        var scroll = new Seen<ScrollHandle>();
        using var shown = UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    width: 200,
                    height: 100
                ),
            new Size(400, 300)
        );
        using var hidden = UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    verticalScrollbar: ScrollbarVisibility.Hidden,
                    scroll: scroll.Value = ui.ScrollHandle(),
                    width: 200,
                    height: 100
                ),
            new Size(400, 300),
            context: c => c.SmoothScrolling = false
        );
        var bar = UiDriver.RootOf(shown.All<Scrollbar>().Single()).ViewBounds;
        var list = List(shown).ViewBounds;
        var row = Of(shown, "0").ViewBounds;

        hidden.Wheel(Of(hidden, "0"), new Vector2(0f, -1f));

        await Assert
            .That((bar.Y, bar.Right, bar.Bottom))
            .IsEqualTo((list.Y, list.Right, list.Bottom));
        await Assert.That(row.Right).IsEqualTo(bar.X);
        await Assert.That(hidden.All<Scrollbar>()).IsEmpty();
        await Assert.That(scroll.Value.Offset.Y).IsGreaterThan(0f);
    }

    [Test]
    public async Task A_row_lights_on_the_frame_the_pointer_arrives_under_a_hand_cursor_until_it_leaves()
    {
        var pick = new ListPick();
        using var driver = Single(pick, Words.Of("a", "b", "c"));

        driver.Hover(Of(driver, "b"), settle: false);
        driver.Frame();
        var lit = (Of(driver, "b").Visual.Background, driver.Cursor);
        driver.Unhover();

        await Assert.That(lit).IsEqualTo((Dark(ColorToken.StateHover), Cursors.Hand));
        await Assert.That(Of(driver, "b").Visual.Background.IsVisible).IsFalse();
        await Assert.That(driver.Cursor).IsNotEqualTo(Cursors.Hand);
    }

    [Test]
    public async Task A_row_held_down_shows_pressed_until_released()
    {
        var pick = new ListPick();
        using var driver = Single(pick, Words.Of("a", "b"), mode: SelectionMode.None);

        var press = driver.Hold(Of(driver, "b"));
        var held = Of(driver, "b").Visual.Background;
        press.Release();

        await Assert.That(held).IsEqualTo(Dark(ColorToken.StatePressed));
        await Assert.That(Of(driver, "b").Visual.Background).IsEqualTo(Dark(ColorToken.StateHover));
    }

    [Test]
    public async Task A_disabled_row_greys_out_under_no_hand_and_the_arrows_pass_it_and_a_disabled_list_greys_every_row()
    {
        var pick = new ListPick { Value = "a" };
        var off = false;
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: pick.Items,
                itemKey: Words.ByText,
                itemText: Words.Text,
                itemDisabled: Query<string, bool>.Of(static text => text == "b"),
                value: pick.Value,
                onValueChange: pick.OnValueChange,
                disabled: off,
                width: 200
            )
        );
        driver.Focus(Of(driver, "a"));

        driver.Hover(Of(driver, "b"));
        var cursor = driver.Cursor;
        driver.Press(Key.Down);
        var grey = (Of(driver, "b").Inherit.Color, Of(driver, "a").Inherit.Color.IsVisible);
        driver.Press(Key.Up);
        off = true;
        driver.Rerender();

        await Assert.That(cursor).IsNotEqualTo(Cursors.Hand);
        await Assert.That(pick.Reports).IsEquivalentTo(["c", "a"], CollectionOrdering.Matching);
        await Assert.That(grey).IsEqualTo((Dark(ColorToken.FgDisabled), false));
        await Assert.That(Of(driver, "a").Inherit.Color).IsEqualTo(Dark(ColorToken.FgDisabled));
        await Assert.That(Of(driver, "c").Inherit.Color).IsEqualTo(Dark(ColorToken.FgDisabled));
    }

    [Test]
    public async Task A_letter_typed_again_steps_through_the_rows_starting_with_it_passing_a_disabled_one()
    {
        var pick = new ListPick();
        using var driver = Single(
            pick,
            Words.Of("Analyst", "Baker", "Barber", "Biologist"),
            disabled: static text => text == "Barber"
        );
        driver.Focus(Of(driver, "Analyst"));

        foreach (var key in (Key[])[Key.B, Key.B, Key.B])
            driver.Press(key);

        await Assert
            .That(pick.Reports)
            .IsEquivalentTo(["Baker", "Biologist", "Baker"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task With_no_items_the_empty_text_shows_until_an_item_arrives()
    {
        var words = Words.List();
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: ItemsSource.From(words),
                itemKey: Words.ByText,
                itemText: Words.Text,
                emptyText: "No members yet",
                width: 200,
                height: 120
            )
        );
        var empty = driver.GetText("No members yet").ViewBounds;

        words.Add("a");
        driver.Settle();

        await Assert.That(empty.Y + empty.Height / 2f).IsEqualTo(60f).Within(1f);
        await Assert.That(driver.Shows("No members yet")).IsFalse();
        await Assert.That(Shown(driver)).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task An_empty_lists_text_follows_its_prop_as_it_changes()
    {
        var query = "a";
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: Words.Of(),
                itemKey: Words.ByText,
                itemText: Words.Text,
                emptyText: ui.Format($"No results for {query}"),
                width: 200,
                height: 120
            )
        );

        query = "ab";
        driver.Rerender();

        await Assert.That(driver.Shows("No results for a")).IsFalse();
        await Assert.That(driver.Shows("No results for ab")).IsTrue();
    }

    [Test]
    public async Task A_list_of_rows_with_no_row_height_reports_no_shown_range()
    {
        var ranges = new List<ItemRange>();
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: Words.Of("a", "b"),
                itemKey: Words.ByText,
                itemText: Words.Text,
                onVisibleRangeChange: Callback<ItemRange>.Of(
                    ranges,
                    static (r, range) => r.Add(range)
                ),
                width: 200,
                height: 120
            )
        );

        await Assert.That(ranges).IsEmpty();
    }

    [Test]
    public async Task Rows_stand_the_themes_height_for_their_size_in_every_theme_and_density()
    {
        var heights = new List<string>();
        foreach (var theme in (Theme[])[Themes.Dark, Themes.Light])
        foreach (var density in (Density[])[Density.Pointer, Density.Touch])
        foreach (var size in (ComponentSize?[])[null, .. Enum.GetValues<ComponentSize>()])
        {
            using var driver = UiDriver.Render(
                ui =>
                    ui.ListBox(
                        items: Words.Of("a"),
                        itemKey: Words.ByText,
                        itemText: Words.Text,
                        size: size,
                        width: 200
                    ),
                theme: theme,
                density: density
            );
            var expected = theme.Dimensions(density).Size(size ?? ComponentSize.Md).Height;
            var height = Of(driver, "a").ViewBounds.Height;
            if (MathF.Abs(height - expected) > 0.01f)
                heights.Add($"{size}/{density}: {height} not {expected}");
        }

        await Assert.That(heights).IsEmpty();
    }

    [Test]
    public async Task A_row_height_never_goes_under_the_themes()
    {
        var rung = Themes.Dark.Dimensions(Density.Pointer).Size(ComponentSize.Md).Height;
        var asked = rung / 2f;
        using var driver = UiDriver.Render(ui =>
            ui.ListBox(
                items: Words.Of("a", "b"),
                itemKey: Words.ByText,
                itemText: Words.Text,
                rowHeight: asked,
                width: 200
            )
        );
        var half = Of(driver, "a").ViewBounds.Height;
        asked = rung * 2f;
        driver.Rerender();

        await Assert.That(half).IsEqualTo(rung);
        await Assert.That(Of(driver, "a").ViewBounds.Height).IsEqualTo(rung * 2f);
    }

    [Test]
    public async Task A_finger_swiping_over_a_row_selects_nothing_while_a_tap_selects_what_it_lands_on()
    {
        var pick = new ListPick();
        using var driver = Single(pick, ItemsSource.From(Words.Numbered(40)), height: 100);
        var top = Of(driver, "0").ViewBounds.Y;

        driver.Drag(Of(driver, "1"), new Vector2(0, -30), PointerKind.Touch);
        var scrolled = Of(driver, "0").ViewBounds.Y;
        var finger = driver.Hold(Of(driver, "2"), PointerKind.Touch);
        finger.MoveBy(new Vector2(0, -30));
        finger.MoveBy(new Vector2(0, 30));
        finger.Release();
        driver.Drag(Of(driver, "2"), new Vector2(40, 0), PointerKind.Touch);
        var swiped = pick.Reports.Count;
        driver.Tap(Of(driver, "3"));

        await Assert.That(scrolled).IsLessThan(top);
        await Assert.That(swiped).IsEqualTo(0);
        await Assert.That(pick.Reports).IsEquivalentTo(["3"]);
    }

    [Test]
    public async Task A_range_and_every_row_leave_out_a_disabled_one()
    {
        var pick = new ListPick();
        using var driver = UiDriver.Render(
            ui =>
                ui.ListBox(
                    items: pick.Items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    itemDisabled: Query<string, bool>.Of(static text => text == "b"),
                    selectionMode: SelectionMode.Multiple,
                    selection: pick.Selection,
                    onSelectionChange: pick.OnSelectionChange,
                    width: 200
                ),
            new Size(400, 300)
        );
        driver.Click(Of(driver, "a"));

        driver.Click(Of(driver, "c"), modifiers: ModifierKeys.Shift);
        var range = pick.Selected();
        driver.Press(Key.A, ModifierKeys.Control);

        await Assert.That((range, pick.Selected())).IsEqualTo(("a c", "a c d"));
    }

    [Test]
    public async Task Shift_with_an_arrow_at_its_end_keeps_the_focus_in_it()
    {
        var pick = new ListPick();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                ui.ListBox(
                    items: pick.Items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    height: 150
                );
                using (ui.Box(width: 40, height: 20, focusable: true)) { }
            }
        });
        driver.Focus(Of(driver, "d"));

        driver.Press(Key.Down, ModifierKeys.Shift);

        await Assert.That(driver.Focused).IsSameReferenceAs(Of(driver, "d"));
    }

    [Test]
    public async Task A_space_goes_on_spelling_an_item_it_leads_to_and_otherwise_ticks_the_one_reached()
    {
        var pick = new ListPick { Items = Words.Of("Maine", "New Jersey", "New York") };
        using var driver = Multiple(pick);
        driver.Focus(Of(driver, "Maine"));

        foreach (var key in (Key[])[Key.N, Key.E, Key.W, Key.Space, Key.Y])
            driver.Press(key);
        var spelled = driver.Focused == Of(driver, "New York");
        driver.Press(Key.Space);

        await Assert.That((spelled, pick.Selected())).IsEqualTo((true, "New York"));
    }

    [Test]
    public async Task Rows_going_from_its_end_report_only_the_range_then_shown()
    {
        var items = Words.Numbered(20);
        var ranges = new List<ItemRange>();
        var scroll = new Seen<ScrollHandle>();
        using var driver = UiDriver.Render(
            ui =>
            {
                scroll.Value = ui.ScrollHandle();
                ui.ListBox(
                    items: ItemsSource.From(items),
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    rowHeight: 40,
                    onVisibleRangeChange: Callback<ItemRange>.Of(ranges, static (r, v) => r.Add(v)),
                    scroll: scroll.Value,
                    height: 120
                );
            },
            new Size(400, 300)
        );
        scroll.Value.ScrollToEnd();
        driver.Settle();
        ranges.Clear();

        items.RemoveRange(18, 2);
        driver.Settle();

        await Assert.That(ranges).IsEquivalentTo([new ItemRange(15, 17)]);
    }
}
