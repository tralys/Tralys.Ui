using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;
using static Tralys.Ui.Tests.Paints;

namespace Tralys.Ui.Tests;

public sealed class RadioGroupTests
{
    static readonly RadioGroupVariant[] Variants = Enum.GetValues<RadioGroupVariant>();

    [Test]
    public async Task A_press_space_or_enter_picks_an_option_in_every_look_one_already_picked_reports_nothing_and_a_group_beside_it_keeps_its_own()
    {
        foreach (var variant in Variants)
        {
            var picks = new Picks(new Choices { Picked = 2 });
            using var driver = UiDriver.Render(ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
                {
                    using (
                        ui.RadioGroup(
                            value: picks.Choices.Picked,
                            onValueChange: picks.Report,
                            variant: variant,
                            direction: Direction.Row
                        )
                    )
                        for (var i = 1; i <= 3; i++)
                            ui.Radio(value: i, label: Labels[i], id: Labels[i], key: i);
                    using (ui.RadioGroup(value: 3))
                        for (var i = 1; i <= 3; i++)
                            ui.Radio(value: i, label: Labels[i], id: "other " + Labels[i], key: i);
                }
            });

            driver.Click(driver.Get("three"));
            driver.Focus(driver.Get("one"));
            driver.Press(Key.Space);
            driver.Focus(driver.Get("two"));
            driver.Press(Key.Enter);
            driver.Click(driver.Get("two"));

            await Assert.That(string.Join(" ", picks.Log)).IsEqualTo("3 1 2");
            await Assert.That(IsPicked(driver.Get("two"))).IsTrue();
            await Assert
                .That((IsPicked(driver.Get("one")), IsPicked(driver.Get("three"))))
                .IsEqualTo((false, false));
            await Assert.That(IsPicked(driver.Get("other three"))).IsTrue();
        }
    }

    [Test]
    public async Task Tab_lands_on_the_picked_option_and_arrows_move_the_focus_and_the_pick_across_the_grid_wrapping_at_its_edges_while_ctrl_leaves_them()
    {
        var picks = new Picks(new Choices { Picked = "B" });
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.RadioGroup(
                    value: picks.Choices.Picked,
                    onValueChange: picks.Report,
                    variant: RadioGroupVariant.Segmented,
                    direction: Direction.Row,
                    rows: 2
                )
            )
                foreach (var letter in Letters)
                    ui.Radio(value: letter, label: letter, id: letter, key: letter);
        });
        string Focused() => driver.Focused?.Id ?? "none";

        driver.Tab();
        var landed = Focused();
        driver.Press(Key.Down);
        var below = (Focused(), picks.Choices.Picked.ToString());
        driver.Press(Key.Up);
        driver.Press(Key.Right);
        driver.Press(Key.Right);
        var wrapped = (Focused(), picks.Choices.Picked.ToString());
        var ctrl = driver.KeyDown(Key.Down, ModifierKeys.Control);

        await Assert.That(landed).IsEqualTo("B");
        await Assert.That(below).IsEqualTo(("E", "E"));
        await Assert.That(wrapped).IsEqualTo(("A", "A"));
        await Assert
            .That((ctrl, Focused(), string.Join(" ", picks.Log)))
            .IsEqualTo((false, "A", "E B C A"));
    }

    [Test]
    public async Task Arrows_and_home_and_end_pass_over_unavailable_options_and_an_arrow_with_nowhere_to_go_is_passed_on()
    {
        var picks = new Picks(new Choices { Picked = "A" });
        var solo = new Choices { Picked = "S" };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
            {
                using (
                    ui.RadioGroup(
                        value: picks.Choices.Picked,
                        onValueChange: picks.Report,
                        variant: RadioGroupVariant.Segmented,
                        direction: Direction.Row
                    )
                )
                {
                    ui.Radio(value: "X", label: "X", disabled: true, id: "X");
                    ui.Radio(value: "A", label: "A", id: "A");
                    ui.Radio(value: "B", label: "B", id: "B");
                    ui.Radio(value: "Y", label: "Y", disabled: true, id: "Y");
                }
                using (ui.RadioGroup(value: solo.Picked, onValueChange: solo.SetPicked))
                {
                    ui.Radio(value: "S", label: "Solo", id: "S");
                    ui.Radio(value: "T", label: "Off", disabled: true, id: "T");
                }
            }
        });
        string Focused() => driver.Focused?.Id ?? "none";
        driver.Focus(driver.Get("A"));

        driver.Press(Key.End);
        var end = Focused();
        driver.Press(Key.Home);
        var home = Focused();
        driver.Press(Key.Right);
        driver.Press(Key.Right);
        var wrapped = Focused();
        driver.Click(driver.Get("X"));
        driver.Focus(driver.Get("S"));
        var nowhere = driver.KeyDown(Key.Down);

        await Assert.That((end, home, wrapped)).IsEqualTo(("B", "A", "A"));
        await Assert.That(string.Join(" ", picks.Log)).IsEqualTo("B A B A");
        await Assert
            .That((nowhere, Focused(), solo.Picked.ToString()))
            .IsEqualTo((false, "S", "S"));
    }

    [Test]
    public async Task An_arrow_from_outside_lands_on_the_picked_option_and_into_a_group_with_none_picked_picks_nothing()
    {
        var picks = new Picks(new Choices { Picked = 2 });
        var unpicked = new Picks(new Choices());
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
            {
                ui.Button(text: "Before", id: "before");
                using (ui.RadioGroup(value: picks.Choices.Picked, onValueChange: picks.Report))
                    for (var i = 1; i <= 3; i++)
                        ui.Radio(value: i, label: Labels[i], id: Labels[i], key: i);
                ui.Button(text: "Middle", id: "middle");
                using (
                    ui.RadioGroup(value: unpicked.Choices.Picked, onValueChange: unpicked.Report)
                )
                    for (var i = 4; i <= 5; i++)
                        ui.Radio(value: i, label: Labels[i], id: Labels[i], key: i);
            }
        });
        driver.Focus(driver.Get("before"));

        driver.Press(Key.Down);
        var landed = driver.Focused?.Id;
        driver.Focus(driver.Get("middle"));
        driver.Press(Key.Down);

        await Assert.That((landed, driver.Focused?.Id)).IsEqualTo(("two", "four"));
        await Assert
            .That((string.Join(" ", picks.Log), string.Join(" ", unpicked.Log)))
            .IsEqualTo(("", ""));
    }

    [Test]
    public async Task The_dpad_passes_on_past_the_groups_edge_where_the_arrow_keys_wrap()
    {
        var picks = new Picks(new Choices { Picked = 3 });
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
            {
                using (ui.RadioGroup(value: picks.Choices.Picked, onValueChange: picks.Report))
                    for (var i = 1; i <= 3; i++)
                        ui.Radio(value: i, label: Labels[i], id: Labels[i], key: i);
                ui.Button(text: "After", id: "after");
            }
        });
        driver.Focus(driver.Get("three"));

        driver.Press(GamepadButton.DPadDown);

        await Assert
            .That((driver.Focused?.Id, string.Join(" ", picks.Log)))
            .IsEqualTo(("after", ""));
    }

    [Test]
    public async Task A_picked_radios_content_takes_the_accent_text_as_its_label_would()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.RadioGroup(value: 1))
                ui.Radio(value: 1, content: Slot.Of(static ui => ui.Text("custom")));
        });

        var glyphs = driver.Draw().Commands.Single(static c => c.Name == "glyphs");

        await Assert
            .That(glyphs.Operands)
            .EndsWith(" " + Hex(Themes.Dark.Color(ColorToken.FgAccent)));
    }

    [Test]
    public async Task A_segment_rings_where_its_margin_was_only_when_tabbed_to()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            using (
                ui.RadioGroup(
                    value: "A",
                    variant: RadioGroupVariant.Segmented,
                    direction: Direction.Row
                )
            )
            {
                ui.Radio(value: "A", label: "A", id: "A");
                ui.Radio(value: "B", label: "B", id: "B");
            }
        });
        var ring = Dark(ColorToken.BorderFocus);
        bool Ringed() => driver.Get("A").Any(n => n.Visual.BorderPaint == ring);
        var resting = driver.GetText("A").ViewBounds;

        var atRest = Ringed();
        driver.Tab();

        await Assert
            .That((atRest, Ringed(), driver.GetText("A").ViewBounds))
            .IsEqualTo((false, true, resting));
    }

    [Test]
    public async Task Each_look_lays_its_options_out_its_own_way_and_a_segmented_group_stands_on_its_rung_in_every_size_theme_and_density()
    {
        foreach (var density in Enum.GetValues<Density>())
        foreach (var size in Enum.GetValues<ComponentSize>())
        {
            var row = Ids("row", 3);
            var rows = Ids("rows", 4);
            var stack = Ids("stack", 3);
            using var driver = UiDriver.Render(
                ui =>
                {
                    using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
                    {
                        Group(
                            ui,
                            RadioGroupVariant.Segmented,
                            size,
                            Direction.Row,
                            1,
                            0,
                            "row",
                            row
                        );
                        Group(
                            ui,
                            RadioGroupVariant.Segmented,
                            size,
                            Direction.Row,
                            2,
                            0,
                            "rows",
                            rows
                        );
                        Group(ui, RadioGroupVariant.Segmented, size, null, 0, 0, "stack", stack);
                    }
                },
                density: density
            );
            var rung = Themes.Dark.Dimensions(density).Size(size).Height;

            await Assert.That(driver.Get("row").Bounds.Height).IsEqualTo(rung).Within(0.01f);
            await Assert
                .That(driver.Get("rows").Bounds.Height)
                .IsEqualTo(2f * (rung - 2f) + 2f)
                .Within(0.01f);
            await Assert
                .That(driver.Get("stack").Bounds.Height)
                .IsEqualTo(3f * (rung - 2f) + 2f)
                .Within(0.01f);
        }

        var stacked = Ids("default", 2);
        var across = Ids("across", 2);
        var tiles = Ids("tiles", 2);
        var grid = Ids("cards", 3);
        var oneRow = Ids("card row", 3);
        var equal = Ids("equal", 3);
        using var looks = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 16))
            {
                Group(
                    ui,
                    RadioGroupVariant.Default,
                    ComponentSize.Md,
                    null,
                    0,
                    0,
                    "default",
                    stacked
                );
                Group(
                    ui,
                    RadioGroupVariant.Default,
                    ComponentSize.Md,
                    Direction.Row,
                    0,
                    0,
                    "across",
                    across
                );
                Group(
                    ui,
                    RadioGroupVariant.Tile,
                    ComponentSize.Md,
                    Direction.Row,
                    0,
                    0,
                    "tiles",
                    tiles
                );
                Group(ui, RadioGroupVariant.Card, ComponentSize.Md, null, 0, 2, "cards", grid);
                Group(ui, RadioGroupVariant.Card, ComponentSize.Md, null, 0, 0, "card row", oneRow);
                Group(
                    ui,
                    RadioGroupVariant.Segmented,
                    ComponentSize.Md,
                    Direction.Row,
                    1,
                    0,
                    "equal",
                    equal
                );
            }
        });
        float Gap(string first, string second, bool across)
        {
            var a = looks.Get(first).ViewBounds;
            var b = looks.Get(second).ViewBounds;
            return across ? b.X - a.Right : b.Y - a.Bottom;
        }
        var cards = (
            Gap("cards 1", "cards 2", across: true),
            Gap("cards 1", "cards 3", across: false),
            looks.Get("card row 3").ViewBounds.Y == looks.Get("card row 1").ViewBounds.Y
        );
        var spacing = 2f * Themes.Dark.Dimensions(Density.Pointer).Spacing;

        await Assert
            .That(
                (
                    Gap("default 1", "default 2", across: false),
                    Gap("across 1", "across 2", across: true)
                )
            )
            .IsEqualTo((16f, 16f));
        await Assert.That(Gap("tiles 1", "tiles 2", across: true)).IsEqualTo(8f);
        await Assert.That(cards).IsEqualTo((spacing, spacing, true));
        await Assert
            .That(looks.Get("equal 1").Bounds.Width)
            .IsEqualTo(looks.Get("equal 3").Bounds.Width);
    }

    [FramePath]
    static void Group(
        Ui ui,
        RadioGroupVariant variant,
        ComponentSize size,
        Direction? direction,
        int rows,
        int columns,
        string id,
        string[] radios,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Box(id: id, key: key, file: file, line: line))
        using (
            ui.RadioGroup(
                value: 1,
                variant: variant,
                size: size,
                direction: direction,
                rows: rows,
                columns: columns
            )
        )
            for (var i = 0; i < radios.Length; i++)
                ui.Radio(
                    value: i + 1,
                    label: i == radios.Length - 1 ? "Widest of all" : Labels[i + 1],
                    id: radios[i],
                    key: i
                );
    }

    static string[] Ids(string id, int count)
    {
        var ids = new string[count];
        for (var i = 0; i < count; i++)
            ids[i] = $"{id} {i + 1}";
        return ids;
    }

    static readonly string[] Labels = ["", "one", "two", "three", "four", "five"];

    static readonly string[] Letters = ["A", "B", "C", "D", "E", "F"];

    static bool IsPicked(Node radio) => (radio.States & InputStates.Selected) != 0;

    sealed class Picks(Choices choices)
    {
        public readonly Choices Choices = choices;
        public readonly List<string> Log = [];
        public Callback<UiKey> Report => Callback<UiKey>.Of(this, static (p, key) => p.Picked(key));

        void Picked(UiKey key)
        {
            Log.Add(key.ToString());
            Choices.Picked = key;
        }
    }
}
