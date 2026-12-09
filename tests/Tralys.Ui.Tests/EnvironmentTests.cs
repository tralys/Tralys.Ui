using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class EnvironmentTests
{
    [Test]
    public async Task An_inherited_disabled_state_and_a_forced_input_state_reach_the_component()
    {
        var gate = new Model { On = true };
        var disabled = new Seen<StateProbe.States>();
        var pressed = new Seen<StateProbe.States>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                using (ui.Box(disabled: gate.On))
                    ui.StateProbe(seen: disabled);
                using (ui.Box(forceStates: InputStates.Pressed))
                    ui.StateProbe(seen: pressed);
            }
        });

        await Assert.That(DisabledAndPressed(disabled)).IsEqualTo((true, false));
        await Assert.That(DisabledAndPressed(pressed)).IsEqualTo((false, true));

        gate.On = false;
        driver.Settle();

        await Assert.That(DisabledAndPressed(disabled)).IsEqualTo((false, false));
    }

    [Test]
    public async Task States_forced_on_a_component_type_reach_only_that_type()
    {
        var named = new Seen<StateProbe.States>();
        var other = new Seen<StateProbe.States>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                using (ui.Box(forceStates: InputStates.Pressed, forceStatesOn: typeof(StateProbe)))
                    ui.StateProbe(seen: named);
                using (ui.Box(forceStates: InputStates.Pressed, forceStatesOn: typeof(Button)))
                    ui.StateProbe(seen: other);
            }
        });

        await Assert.That(DisabledAndPressed(named)).IsEqualTo((false, true));
        await Assert.That(DisabledAndPressed(other)).IsEqualTo((false, false));
    }

    [Test]
    public async Task A_component_type_forced_disabled_takes_no_click()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(forceStates: InputStates.Disabled, forceStatesOn: typeof(Button)))
                ui.Button(
                    text: "Save",
                    onClick: Callback.Of(clicks, static c => c.Value++),
                    id: "save"
                );
        });

        driver.Click(driver.Get("save"));

        await Assert.That(clicks.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_component_reading_the_views_size_renders_again_as_it_changes()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box())
                    ui.ViewSizeProbe();
            },
            new Size(400, 300)
        );
        var before = driver.Shows("400");

        driver.View.Size = new Size(500, 300);
        driver.Settle();

        await Assert.That((before, driver.Shows("500"))).IsEqualTo((true, true));
    }

    [Test]
    public async Task A_component_learns_it_is_hidden_as_an_ancestor_or_its_caller_hides_it_and_shown_again()
    {
        var gate = new Model();
        var under = new Seen<bool>();
        var own = new Seen<bool>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                using (ui.Box(hidden: gate.On))
                using (ui.Box())
                    ui.ShownProbe(seen: under);
                ui.ShownProbe(seen: own, collapsed: gate.Count == 1);
            }
        });
        await Assert.That((under.Value, own.Value)).IsEqualTo((true, true));

        gate.On = true;
        gate.Count = 1;
        driver.Settle();
        await Assert.That((under.Value, own.Value)).IsEqualTo((false, false));

        gate.On = false;
        gate.Count = 0;
        driver.Settle();
        await Assert.That((under.Value, own.Value)).IsEqualTo((true, true));
    }

    [Test]
    public async Task A_faulted_component_and_the_one_whose_root_it_holds_learn_they_are_shown_once_it_renders_again()
    {
        var model = new Model { Count = 200 };
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start))
                    ui.ShownAround(model: model, id: "around");
            },
            onFault: static _ => { }
        );

        model.On = true;
        driver.Settle();
        model.Count = 300;
        driver.Settle();
        model.On = false;
        driver.Settle();

        await Assert.That(driver.Get("around").ViewBounds.Width).IsEqualTo(300f);
    }

    [Test]
    public async Task A_component_whose_root_a_faulted_component_holds_learns_it_is_hidden()
    {
        var model = new Model { Count = 200 };
        var seen = new Seen<bool>();
        using var driver = UiDriver.Render(
            ui => ui.ShownAround(model: model, seen: seen),
            onFault: static _ => { }
        );

        model.On = true;
        driver.Settle();

        await Assert.That(seen.Value).IsFalse();
    }

    [Test]
    public async Task A_component_learns_which_node_inside_it_holds_the_focus_as_focus_moves_between_them()
    {
        var focused = new Seen<string?>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column))
            {
                ui.FocusedProbe(seen: focused);
                using (ui.Box(width: 20, height: 20, focusable: true, id: "outside")) { }
            }
        });

        driver.Click(driver.Get("first"));
        await Assert.That(focused.Value).IsEqualTo("first");
        driver.Click(driver.Get("second"));
        await Assert.That(focused.Value).IsEqualTo("second");
        driver.Click(driver.Get("outside"));
        await Assert.That(focused.Value).IsNull();
    }

    [Test]
    public async Task Hover_and_press_focus_reach_the_component_that_owns_the_root()
    {
        var probe = new Seen<StateProbe.States>();
        using var driver = UiDriver.Render(ui =>
            ui.StateProbe(seen: probe, focusable: true, id: "probe")
        );
        driver.Hover(driver.Get("probe"));
        await Assert.That(probe.Value.Hovered).IsTrue();

        driver.Click(driver.Get("probe"));
        var seen = probe.Value;
        await Assert.That(seen.Focused).IsTrue();
        await Assert.That(seen.FocusVisible).IsFalse();
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("probe"));
    }

    [Test]
    public async Task A_hovered_button_looks_hovered_over_its_focus_ring_and_a_hovered_field_looks_focused()
    {
        var look = new Seen<StateProbe.States>();
        using var driver = UiDriver.Render(ui =>
            ui.StateProbe(seen: look, focusable: true, id: "look")
        );

        driver.Tab();
        driver.Hover(driver.Get("look"));
        var seen = look.Value;

        await Assert
            .That((seen.FocusVisible, seen.Hovered, seen.Look, seen.FieldLook))
            .IsEqualTo((true, true, ComponentState.Hover, ComponentState.Focused));
    }

    [Test]
    public async Task A_theme_change_rerenders_what_read_the_theme()
    {
        var model = new Model { Name = "n" };
        var drawn = new Seen<Color>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box())
            {
                ui.ThemedSwatch(drawn: drawn, id: "swatch");
                ui.Label(model: model);
            }
        });

        driver.View.Context.Theme = Themes.Light;
        driver.Frame();

        await Assert.That(driver.Stats.RendersOf<ThemedSwatch>()).IsEqualTo(1);
        await Assert.That(driver.Stats.RendersOf<Label>()).IsEqualTo(0);
        await Assert.That(drawn.Value).IsEqualTo(Themes.Light.Color(ColorToken.BgRaised));
    }

    static (bool Disabled, bool Pressed) DisabledAndPressed(Seen<StateProbe.States> seen) =>
        (seen.Value.Disabled, seen.Value.Pressed);
}

public readonly record struct ViewSizeProbeProps;

/// <summary>Writes the view's width as it renders.</summary>
public sealed class ViewSizeProbe : Component<ViewSizeProbeProps>
{
    protected override void Render(Ui ui, in ViewSizeProbeProps p) =>
        ui.Text(ui.Format($"{ui.ViewSize.Width:0}"));
}

public readonly record struct StateProbeProps
{
    public required Seen<StateProbe.States> Seen { get; init; }

    public bool Focusable { get; init; }
}

/// <summary>Records the input states each render sees.</summary>
public sealed class StateProbe : Component<StateProbeProps>
{
    public readonly record struct States(
        bool Disabled,
        bool Pressed,
        bool Hovered,
        bool Focused,
        bool FocusVisible,
        ComponentState Look,
        ComponentState FieldLook
    );

    protected override void Render(Ui ui, in StateProbeProps p)
    {
        p.Seen.Value = new States(
            ui.IsDisabled,
            ui.IsPressed,
            ui.IsHovered,
            ui.IsFocused,
            ui.IsFocusVisible,
            ui.ComponentState,
            ui.FieldState
        );
        using (
            ui.Box(
                width: 20,
                height: 20,
                focusable: p.Focusable ? true : null,
                background: Color.FromRgb(5, 5, 5)
            )
        ) { }
    }
}

public readonly record struct ThemedSwatchProps
{
    public required Seen<Color> Drawn { get; init; }
}

/// <summary>Paints a theme colour, so it reads the theme.</summary>
public sealed class ThemedSwatch : Component<ThemedSwatchProps>
{
    protected override void Render(Ui ui, in ThemedSwatchProps p)
    {
        var color = ui.Theme.Color(ColorToken.BgRaised);
        p.Drawn.Value = color;
        using (ui.Box(width: 10, height: 10, background: color)) { }
    }
}

public readonly record struct ShownProbeProps
{
    public required Seen<bool> Seen { get; init; }
}

/// <summary>Records whether each render saw itself shown, through a component its root belongs to.</summary>
public sealed class ShownProbe : Component<ShownProbeProps>
{
    protected override void Render(Ui ui, in ShownProbeProps p)
    {
        p.Seen.Value = ui.IsShown;
        ui.Ticker();
    }
}

public readonly record struct ShownAroundProps
{
    public required Model Model { get; init; }

    public Seen<bool>? Seen { get; init; }
}

/// <summary>A <see cref="BrittleWidth"/> as wide as its model's count while this is shown and half as wide while it is
/// not, so its root is the brittle one's; records whether each render saw itself shown.</summary>
public sealed class ShownAround : Component<ShownAroundProps>
{
    protected override void Render(Ui ui, in ShownAroundProps p)
    {
        var shown = ui.IsShown;
        if (p.Seen is { } seen)
            seen.Value = shown;
        ui.BrittleWidth(model: p.Model, wide: shown ? p.Model.Count : p.Model.Count / 2f);
    }
}

public readonly record struct BrittleWidthProps
{
    public required Model Model { get; init; }
    public required float Wide { get; init; }
}

/// <summary>Throws while its model is on, and is otherwise a box as wide as its props say while it is shown and a
/// quarter as wide while it is not.</summary>
public sealed class BrittleWidth : Component<BrittleWidthProps>
{
    protected override void Render(Ui ui, in BrittleWidthProps p)
    {
        if (p.Model.On)
            throw new InvalidOperationException("The render failed.");
        using (ui.Box(width: ui.IsShown ? p.Wide : p.Wide / 4, height: 20)) { }
    }
}

public readonly record struct FocusedProbeProps
{
    public required Seen<string?> Seen { get; init; }
}

/// <summary>Records the id of the node inside it that each render saw holding the focus.</summary>
public sealed class FocusedProbe : Component<FocusedProbeProps>
{
    protected override void Render(Ui ui, in FocusedProbeProps p)
    {
        p.Seen.Value = ui.FocusedWithin?.Id;
        using (ui.Box(gap: 4))
        {
            using (ui.Box(width: 20, height: 20, focusable: true, id: "first")) { }
            using (ui.Box(width: 20, height: 20, focusable: true, id: "second")) { }
        }
    }
}
