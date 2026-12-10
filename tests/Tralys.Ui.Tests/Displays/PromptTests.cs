using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class PromptTests
{
    static readonly Theme Dark = Themes.Dark;

    [Test]
    public async Task An_input_glyph_follows_the_device_in_hand_the_pads_style_and_a_rebinding_and_shows_nothing_after_a_touch()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                using (ui.Box(onClick: Callback.Of(clicks, static c => c.Value++), id: "area"))
                    ui.InputGlyph(action: UiAction.Back, id: "back");
                using (ui.Box(width: 40, height: 40, id: "pad")) { }
            }
        });
        string Shown() =>
            driver.All<Kbd>().Count > 0
                ? Nodes.Find(driver.All<Kbd>()[0], NodeKind.Text).Text.ToString()
            : driver.All<GamepadGlyph>().Count > 0 ? "pad " + Label(driver.All<GamepadGlyph>()[0])
            : "";

        var keyboard = Shown();
        driver.Click(driver.Get("back"));
        driver.Press(GamepadButton.DPadDown);
        var xbox = Shown();
        driver.View.GamepadStyle = GamepadStyle.PlayStation;
        driver.Settle();
        var playStation = Shown();
        driver.View.Context.Actions[UiAction.Back] = new(Key.Q, GamepadButton.North);
        driver.Press(Key.Down);
        var rebound = Shown();
        driver.Tap(driver.Get("pad"));
        var touched = (Shown(), driver.Get("area").Bounds.Size);
        driver.Press(Key.Down);

        await Assert
            .That((keyboard, xbox, playStation, rebound))
            .IsEqualTo(("Esc", "pad B", "pad ", "Q"));
        await Assert.That(touched).IsEqualTo(("", default(Size)));
        await Assert.That(Shown()).IsEqualTo("Q");
        await Assert.That(clicks.Value).IsEqualTo(1);
    }

    [Test]
    public async Task An_action_with_no_binding_on_the_device_in_hand_or_no_action_shows_no_glyph()
    {
        var dodge = new UiAction("Dodge");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.InputGlyph(action: dodge);
                ui.InputGlyph();
            }
        });
        driver.View.Context.Actions[dodge] = new(Key.D, null);
        driver.Settle();
        var keyboard = driver.All<Kbd>().Count;
        driver.Press(GamepadButton.DPadDown);

        await Assert.That(keyboard).IsEqualTo(1);
        await Assert
            .That((driver.All<Kbd>().Count, driver.All<GamepadGlyph>().Count))
            .IsEqualTo((0, 0));
    }

    [Test]
    public async Task A_gamepad_glyph_passes_a_click_through()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, onClick: Callback.Of(clicks, static c => c.Value++)))
                ui.GamepadGlyph(button: GamepadButton.DPadUp, id: "up");
        });

        driver.Click(driver.Get("up"));

        await Assert.That(clicks.Value).IsEqualTo(1);
    }

    [Test]
    public async Task An_action_bar_shows_the_shown_actions_of_the_newest_scope_in_order_against_its_end_edge_and_follows_their_changes()
    {
        var bar = new BarModel();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, width: 600))
            {
                if (bar.Town)
                    using (ui.ActionScope())
                        ui.Action(UiAction.Back, onRun: default, label: "Leave town");
                using (ui.ActionScope(active: bar.Shop))
                {
                    ui.Action(UiAction.Confirm, onRun: default, label: bar.Buy);
                    ui.Action(UiAction.Back, onRun: default, label: "Close shop");
                    ui.Action(UiAction.NextTab, onRun: default, hidden: bar.HideNext);
                    if (bar.Inspect)
                        ui.Action(new UiAction("Inspect"), onRun: default);
                    if (bar.Unnamed)
                        ui.Action(default, onRun: default, label: "Nothing");
                    ui.Button(text: "Sell", action: new UiAction("Sell"));
                    ui.ActionBar(id: "bar");
                }
            }
        });
        string Labels() => string.Join(", ", driver.All<ActionPrompt>().Select(LastText));

        var none = Labels();
        bar.Town = true;
        bar.Shop = true;
        bar.Unnamed = true;
        driver.Rerender();
        var shop = Labels();
        var prompts = driver.All<ActionPrompt>().Select(UiDriver.RootOf).ToArray();
        var edge = (
            driver.Get("bar").ViewBounds.Right - prompts[^1].ViewBounds.Right,
            prompts[1].ViewBounds.X - prompts[0].ViewBounds.Right
        );
        bar.Buy = "Buy all";
        bar.HideNext = false;
        bar.Inspect = true;
        driver.Rerender();
        var changed = Labels();
        bar.Shop = false;
        driver.Rerender();

        await Assert.That(none).IsEqualTo("");
        await Assert.That(shop).IsEqualTo("Buy, Close shop");
        await Assert.That(edge).IsEqualTo((0f, 24f));
        await Assert.That(changed).IsEqualTo("Buy all, Close shop, NextTab, Inspect");
        await Assert.That(Labels()).IsEqualTo("Leave town");
    }

    [Test]
    public async Task An_action_registered_twice_in_a_scope_shows_one_prompt_saying_what_would_run_and_disabled_while_nothing_can()
    {
        var log = new Log();
        var publish = new Command(
            Callback.Of(log, static l => l.Add("publish")),
            Query<bool>.Of(() => false)
        );
        var draft = new Model();
        var save = new Command(
            Callback.Of(log, static l => l.Add("save")),
            Query<bool>.Of(() => draft.On)
        );
        var lead = new Model { On = true };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.ActionScope())
            using (
                ui.Box(
                    direction: Direction.Column,
                    width: 600,
                    onClick: Callback.Of(log, static l => l.Add("outer"))
                )
            )
            {
                if (lead.On)
                    ui.Action(UiAction.Back, onRun: default, label: "Back");
                ui.Action(UiAction.Confirm, onRun: publish, label: "Publish");
                ui.Action(UiAction.Confirm, onRun: save, label: "Save draft");
                ui.ActionBar();
            }
        });
        Node Prompt() => UiDriver.RootOf(driver.All<ActionPrompt>()[^1]);

        driver.Hover(Prompt());
        var refused = (
            LastText(Prompt()),
            (Prompt().States & InputStates.Disabled) != 0,
            driver.Cursor
        );
        driver.Click(Prompt());
        draft.On = true;
        lead.On = false;
        driver.Settle();
        driver.Click(Prompt());

        await Assert.That(refused).IsEqualTo(("Publish", true, (Cursor?)null));
        await Assert.That(driver.All<ActionPrompt>().Count).IsEqualTo(1);
        await Assert.That(LastText(Prompt())).IsEqualTo("Save draft");
        await Assert.That(log.ToString()).IsEqualTo("save");
    }

    [Test]
    public async Task A_prompt_whose_action_only_a_box_would_press_is_live_while_that_box_is_and_its_click_presses_it()
    {
        var log = new Log();
        var refused = new Command(
            Callback.Of(log, static l => l.Add("refused")),
            Query<bool>.Of(() => false)
        );
        var box = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.ActionScope())
            using (ui.Box(direction: Direction.Column, width: 600))
            {
                ui.Action(UiAction.Confirm, onRun: refused, label: "Buy");
                ui.Button(
                    text: "Buy now",
                    action: UiAction.Confirm,
                    disabled: box.On,
                    onClick: Callback.Of(log, static l => l.Add("box"))
                );
                ui.ActionBar();
            }
        });
        Node Prompt() => UiDriver.RootOf(driver.All<ActionPrompt>()[0]);
        bool Disabled() => (Prompt().States & InputStates.Disabled) != 0;

        var live = !Disabled();
        driver.Click(Prompt());
        box.On = true;
        driver.Settle();
        var dimmed = Disabled();
        driver.Click(Prompt());

        await Assert.That((live, dimmed)).IsEqualTo((true, true));
        await Assert.That(log.ToString()).IsEqualTo("box");
    }

    [Test]
    public async Task A_prompt_runs_its_action_once_when_clicked_or_tapped_nothing_when_dragged_off_and_is_never_a_tab_stop()
    {
        var log = new Log();
        var refused = new Command(
            Callback.Of(log, static l => l.Add("refused")),
            Query<bool>.Of(() => false)
        );
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.ActionScope())
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                ui.Action(
                    UiAction.Confirm,
                    onRun: Callback.Of(log, static l => l.Add("confirm")),
                    label: "Buy"
                );
                ui.Action(UiAction.Back, onRun: refused, label: "Leave");
                ui.ActionPrompt(action: UiAction.Confirm, label: "Buy", id: "buy");
                ui.ActionPrompt(action: UiAction.Back, label: "Leave", id: "leave");
                using (ui.Box(width: 40, height: 40, id: "away")) { }
                ui.Button(text: "Focus me", id: "button");
            }
        });
        var buy = driver.Get("buy");
        var label = driver.GetText("Buy");
        var glyph = UiDriver.RootOf(driver.All<Kbd>()[0]);

        driver.Click(buy);
        driver.Tap(buy);
        driver.Click(driver.Get("leave"));
        var strayed = driver.Hold(buy);
        strayed.MoveTo(driver.Get("away"));
        strayed.Release();
        driver.Hover(buy);
        var hovered = (Nodes.Find(buy, NodeKind.Text).Env.Color, driver.Cursor);
        driver.Unhover();
        driver.Tab();
        driver.Tab();

        await Assert.That(log.ToString()).IsEqualTo("confirm confirm");
        await Assert.That(label.ViewBounds.X - glyph.ViewBounds.Right).IsEqualTo(8f);
        await Assert
            .That(hovered)
            .IsEqualTo(((Paint)Dark.Color(ColorToken.FgStrong), (Cursor?)Cursors.Hand));
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("button"));
    }

    static string Label(Node glyph)
    {
        foreach (var child in glyph.Children)
        foreach (var part in child.Children)
            if (part.Kind == NodeKind.Text)
                return part.Text.ToString();
        return "";
    }

    static string LastText(Node node)
    {
        var last = "";
        foreach (var child in node.Children)
        {
            if (child.Kind == NodeKind.Text)
                last = child.Text.ToString();
            else if (LastText(child) is { Length: > 0 } inner)
                last = inner;
        }
        return last;
    }

    sealed class BarModel
    {
        public bool Town;
        public bool Shop;
        public bool Unnamed;
        public bool HideNext = true;
        public bool Inspect;
        public string Buy = "Buy";
    }
}
