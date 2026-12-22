using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class DropdownTests
{
    public enum Picker
    {
        Select,
        MultiSelect,
        Combobox,
        CollectionPicker,
    }

    sealed class Choice(Picker picker)
    {
        public readonly ObservableList<string> Words = Tests.Words.List("a", "b", "c", "d");
        public readonly ListPick Pick = new();
        public bool Changed;

        public UiDriver Render()
        {
            Pick.Items = ItemsSource.From(Words);
            return UiDriver.Render(
                ui =>
                {
                    using (ui.Box(direction: Direction.Column, align: Align.Start))
                        Field(ui);
                },
                new Size(400, 500),
                context: TestIcons.Use
            );
        }

        [FramePath]
        void Field(
            Ui ui,
            UiKey key = default,
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0
        )
        {
            using var _ = ui.Fragment(key: key, file: file, line: line);
            var text = Changed ? Shouted : Tests.Words.Text;
            var disabled = Changed ? IsB : default;
            switch (picker)
            {
                case Picker.Select:
                    ui.Select(
                        items: Pick.Items,
                        itemKey: Tests.Words.ByText,
                        itemText: text,
                        itemDisabled: disabled,
                        value: Pick.Value,
                        onValueChange: Pick.OnValueChange,
                        width: 200
                    );
                    break;
                case Picker.MultiSelect:
                    ui.MultiSelect(
                        items: Pick.Items,
                        itemKey: Tests.Words.ByText,
                        itemText: text,
                        itemDisabled: disabled,
                        value: Pick.Selection,
                        onValueChange: Pick.OnSelectionChange,
                        width: 200
                    );
                    break;
                case Picker.Combobox:
                    ui.Combobox(
                        items: Pick.Items,
                        itemKey: Tests.Words.ByText,
                        itemText: text,
                        value: Pick.Value,
                        onValueChange: Pick.OnValueChange,
                        width: 200
                    );
                    break;
                default:
                    ui.CollectionPicker(
                        items: Pick.Items,
                        itemKey: Tests.Words.ByText,
                        itemText: text,
                        value: Pick.Value,
                        onValueChange: Pick.OnValueChange,
                        defaultLayout: ListLayout.Rows,
                        width: 200
                    );
                    break;
            }
        }

        public void Open(UiDriver driver)
        {
            if (picker == Picker.Combobox)
            {
                driver.Focus(driver.TextOf<Combobox<string>>());
                driver.Press(Key.Down);
                return;
            }
            driver.Click(
                picker switch
                {
                    Picker.Select => driver.BoxOf<Select<string>>(),
                    Picker.MultiSelect => driver.BoxOf<MultiSelect<string>>(),
                    _ => driver.BoxOf<CollectionPicker<string>>(),
                }
            );
        }
    }

    static readonly Query<string, TextValue> Shouted = Query<string, TextValue>.Of(static text =>
        text.ToUpperInvariant()
    );

    static readonly Query<string, bool> IsB = Query<string, bool>.Of(static text => text == "b");

    [Test]
    [Arguments(Picker.Select)]
    [Arguments(Picker.MultiSelect)]
    [Arguments(Picker.Combobox)]
    [Arguments(Picker.CollectionPicker)]
    public async Task An_open_dropdowns_rows_take_a_new_item_text_value_and_item_disabled(
        Picker picker
    )
    {
        var choice = new Choice(picker);
        using var driver = choice.Render();
        choice.Open(driver);

        choice.Changed = true;
        choice.Pick.Value = "c";
        driver.Rerender();
        driver.Settle();

        var rows = Rows.Roots(Rows.List(driver));
        await Assert
            .That(Rows.Shown(driver).Where(static text => text.All(char.IsAsciiLetter)))
            .IsEquivalentTo(["A", "B", "C", "D"], CollectionOrdering.Matching);
        if (picker is Picker.Select or Picker.MultiSelect)
            await Assert.That((rows[1].States & InputStates.Disabled) != 0).IsTrue();
        if (picker == Picker.CollectionPicker)
            await Assert.That((rows[2].States & InputStates.Selected) != 0).IsTrue();
    }

    [Test]
    [Arguments(Picker.Select)]
    [Arguments(Picker.MultiSelect)]
    [Arguments(Picker.Combobox)]
    public async Task The_lit_rows_item_going_lights_the_next_one_which_the_keys_then_take(
        Picker picker
    )
    {
        var choice = new Choice(picker);
        using var driver = choice.Render();
        choice.Open(driver);
        driver.Press(Key.Down);

        choice.Words.Remove("b");
        driver.Settle();
        driver.Press(picker == Picker.MultiSelect ? Key.Space : Key.Enter);

        var taken =
            picker == Picker.MultiSelect
                ? choice.Pick.Selected()
                : string.Join(" ", choice.Pick.Reports);
        await Assert.That(taken).IsEqualTo("c");
    }

    static UiDriver Open(Action<Ui> field) =>
        UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start))
                    field(ui);
            },
            new Size(500, 600),
            context: TestIcons.Use
        );

    [Test]
    public async Task In_touch_density_the_keys_still_reach_a_multi_selects_rows()
    {
        var pick = new ListPick();
        using var driver = UiDriver.Render(
            ui =>
                ui.MultiSelect(
                    items: pick.Items,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    value: pick.Selection,
                    onValueChange: pick.OnSelectionChange
                ),
            density: Density.Touch,
            context: TestIcons.Use
        );
        driver.Focus(driver.BoxOf<MultiSelect<string>>());

        driver.Press(Key.Enter);
        driver.Press(Key.Down);
        driver.Press(Key.Space);

        await Assert.That(pick.Selected()).IsEqualTo("b");
    }

    [Test]
    public async Task A_combobox_its_owner_opens_lights_its_value_and_one_it_refuses_to_open_shows_its_value_again()
    {
        var picked = new Picked { Value = "Apple" };
        var (open, refuses) = (false, false);
        using var driver = Open(ui =>
            ui.Combobox(
                items: Fruits.Items,
                itemKey: Fruits.ByName,
                itemText: Fruits.Named,
                value: picked.Value,
                onValueChange: picked.OnValueChange,
                open: open,
                onOpenChange: Callback<bool>.Of(now => open = now && !refuses)
            )
        );
        void Press(Key key)
        {
            driver.Press(key);
            driver.Rerender();
        }
        var text = driver.TextOf<Combobox<string>>();
        driver.Focus(text);

        Press(Key.Down);
        Press(Key.Down);
        Press(Key.Escape);
        open = true;
        driver.Rerender();
        Press(Key.Enter);
        refuses = true;
        driver.Type("an");

        await Assert.That(picked.Values).IsEmpty();
        await Assert.That(text.Text.ToString()).IsEqualTo("Apple");
    }

    [Test]
    public async Task Items_arriving_once_open_light_a_selects_value_and_the_first_match_typed_in_a_combobox()
    {
        var towns = new ObservableList<string>();
        var select = new Picked { Value = "Town 60" };
        using var box = Open(ui =>
            ui.Select(
                items: ItemsSource.From(towns),
                itemKey: Towns.ByName,
                itemText: Towns.Named,
                value: select.Value,
                onValueChange: select.OnValueChange
            )
        );
        var fruits = new ObservableList<string>();
        var combo = new Picked();
        using var field = Open(ui =>
            ui.Combobox(
                items: ItemsSource.From(fruits),
                itemKey: Fruits.ByName,
                itemText: Fruits.Named,
                value: combo.Value,
                onValueChange: combo.OnValueChange
            )
        );
        box.Click(box.BoxOf<Select<string>>());
        field.Focus(field.TextOf<Combobox<string>>());
        field.Type("an");

        towns.AddRange(Towns.Names(100).AsSpan());
        box.Settle();
        box.Press(Key.Down);
        box.Press(Key.Enter);
        fruits.AddRange(["Apple", "Banana", "Mango"]);
        field.Settle();
        field.Press(Key.Enter);

        await Assert.That((select.Value, combo.Value)).IsEqualTo(("Town 61", "Banana"));
    }

    [Test]
    [Arguments(Picker.Select)]
    [Arguments(Picker.CollectionPicker)]
    public async Task A_new_search_shows_its_first_matches_and_reopened_the_dropdown_starts_again_from_its_top(
        Picker picker
    )
    {
        var towns = Towns.Make(200);
        using var driver = Open(ui =>
        {
            if (picker == Picker.Select)
                ui.Select(
                    items: towns,
                    itemKey: Towns.ByName,
                    itemText: Towns.Named,
                    searchable: true
                );
            else
                ui.CollectionPicker(
                    items: towns,
                    itemKey: Towns.ByName,
                    itemText: Towns.Named,
                    defaultLayout: ListLayout.Rows
                );
        });
        Node Field() =>
            picker == Picker.Select
                ? driver.BoxOf<Select<string>>()
                : driver.BoxOf<CollectionPicker<string>>();
        ScrollHandle Scroll() => driver.ScrollOf(Rows.List(driver));
        driver.Click(Field());
        Scroll().ScrollTo(null, 3000);
        driver.Settle();

        driver.Type("town 1");
        var searched = Scroll().Offset.Y;
        Scroll().ScrollTo(null, 1000);
        driver.Settle();
        driver.Press(Key.Escape);
        driver.Click(Field());

        await Assert.That((searched, Scroll().Offset.Y)).IsEqualTo((0d, 0d));
    }

    [Test]
    public async Task A_press_on_the_edge_of_a_collection_pickers_row_picks_it_and_closes()
    {
        var picked = new Picked();
        using var driver = Open(ui =>
            ui.CollectionPicker(
                items: Fruits.Items,
                itemKey: Fruits.ByName,
                itemText: Fruits.Named,
                value: picked.Value,
                onValueChange: picked.OnValueChange,
                defaultLayout: ListLayout.Rows
            )
        );
        driver.Click(driver.BoxOf<CollectionPicker<string>>());
        var row = Rows.Of(driver, "Cherry").ViewBounds;

        driver.Click(new System.Numerics.Vector2(row.X + 1.5f, row.Y + 1.5f));

        await Assert.That(picked.Values).IsEquivalentTo(["Cherry"]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
    }

    [Test]
    public async Task Tab_closes_a_combobox_with_nowhere_else_to_go()
    {
        var picked = new Picked();
        using var driver = Open(ui =>
            ui.Combobox(
                items: Fruits.Items,
                itemKey: Fruits.ByName,
                itemText: Fruits.Named,
                value: picked.Value,
                onValueChange: picked.OnValueChange
            )
        );
        driver.Focus(driver.TextOf<Combobox<string>>());
        driver.Type("an");

        driver.Press(Key.Tab);

        await Assert.That(picked.Values).IsEquivalentTo(["Banana"]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
    }

    [Test]
    public async Task A_letter_no_item_starts_with_stays_in_an_open_select()
    {
        var leaked = new List<Key>();
        using var driver = Open(ui =>
        {
            using (
                ui.Box(onKeyDown: Handler<KeyEvent>.Of(leaked, static (l, ref e) => l.Add(e.Key)))
            )
                ui.Select(items: Fruits.Items, itemKey: Fruits.ByName, itemText: Fruits.Named);
        });
        driver.Click(driver.BoxOf<Select<string>>());

        driver.Press(Key.X);

        await Assert.That(leaked).IsEmpty();
    }
}
