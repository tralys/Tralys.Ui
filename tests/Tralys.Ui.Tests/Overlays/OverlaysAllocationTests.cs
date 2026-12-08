using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class OverlaysAllocationTests
{
    static readonly Slot Body = Slot.Of(static ui =>
    {
        using (ui.Box(width: 60, height: 24, focusable: true)) { }
    });

    [Test]
    public async Task A_popover_opened_by_its_trigger_and_closed_by_a_press_outside_over_and_over_allocates_nothing()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Popover(content: Body))
            using (ui.PopoverTrigger(id: "trigger"))
                ui.Text("Filters");
        });
        var churn = (trigger: driver.Get("trigger"), frames: new Counter(), shown: new Counter());
        for (var i = 0; i < 16; i++)
            Churn(driver, churn);

        var bytes = driver.WorstFrameBytes(churn, Churn);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(churn.shown.Value).IsGreaterThan(0);
    }

    static void Churn(UiDriver driver, (Node trigger, Counter frames, Counter shown) s)
    {
        switch (s.frames.Value++ % 4)
        {
            case 0:
                driver.Click(s.trigger, settle: false);
                break;
            case 2:
                driver.Click(new Vector2(700, 500), settle: false);
                break;
        }
        driver.Frame();
        s.shown.Value += driver.View.Layers.Length;
    }

    [Test]
    public async Task A_positioner_following_an_anchor_that_moves_every_frame_allocates_nothing()
    {
        var shift = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var anchor = ui.Ref();
            var step = shift.Count;
            using (
                ui.Box(
                    width: 20 + step / 8 % 2 * 10,
                    height: 20,
                    margin: new Thickness(step / 4 % 5 * 10, 0, 0, 0),
                    transform: Transform.Translate(step % 7, 0),
                    nodeRef: anchor,
                    id: "anchor"
                )
            ) { }
            using (ui.Positioner(anchor: anchor, sideOffset: 2, id: "placed"))
            {
                using (ui.Box(width: 30, height: 30)) { }
            }
        });
        var follow = new Follow(shift, driver.Get("anchor"), driver.Get("placed"));

        var bytes = driver.WorstFrameBytes(
            follow,
            static (d, f) =>
            {
                f.Model.Count++;
                d.Frame();
                if (f.Placed.ViewBounds.X != f.Anchor.ViewBounds.X + f.Model.Count % 7)
                    f.Wrong++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(follow.Wrong).IsEqualTo(0);
    }

    sealed class Follow(Model model, Node anchor, Node placed)
    {
        public readonly Model Model = model;
        public readonly Node Anchor = anchor;
        public readonly Node Placed = placed;
        public int Wrong;
    }

    [Test]
    public async Task Two_layers_whose_owners_swap_places_every_frame_stack_in_their_new_order_and_allocate_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            for (var i = 0; i < 2; i++)
            {
                var name = (i + model.Count) % 2 == 0 ? "a" : "b";
                using (ui.Box(key: name))
                using (ui.Layer(align: Align.Start, justify: Justify.Start))
                    ui.Text(name);
            }
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);
        var first = model.Count % 2 == 0 ? "a" : "b";

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(Nodes.Texts(driver.View.Layers[0])).IsEquivalentTo([first]);
    }

    [Test]
    public async Task A_dialog_opened_by_enter_and_closed_by_escape_every_10_frames_tabbed_through_meanwhile_allocates_nothing()
    {
        var open = new Switches();
        var frames = new Counter();
        var inside = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            ui.Button(
                text: "Open",
                onClick: Callback.Of(open, static s => s.A = true),
                id: "opener"
            );
            using (
                ui.Dialog(
                    open: open.A,
                    onOpenChange: Callback<bool>.Of(open, static (s, value) => s.A = value)
                )
            )
            {
                ui.DialogTitle(text: "Rename");
                using (ui.Box(focusable: true, width: 40, height: 20)) { }
                using (ui.DialogFooter())
                    ui.DialogClose(text: "Cancel");
            }
        });
        driver.Focus(driver.Get("opener"));

        var bytes = AllocationGate.WorstFrameBytes(() =>
        {
            var n = ++frames.Value;
            if (n % 10 == 0)
                driver.Press(open.A ? Key.Escape : Key.Enter, settle: false);
            else if (open.A && n % 2 == 1)
                driver.Tab(settle: false);
            driver.Frame();
            if (open.A && driver.Focused is not null && driver.View.Layers.Length == 1)
                inside.Value++;
        });

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(inside.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task A_modal_layer_opened_beneath_another_taking_the_focus_as_that_one_closes_every_40_frames_allocates_nothing()
    {
        var open = new Switches();
        var frames = new Counter();
        var entered = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(focusable: true, width: 20, height: 20, id: "page")) { }
            if (open.B)
                using (ui.Layer(modal: true, restoreFocus: true))
                using (ui.Box(focusable: true, width: 20, height: 20, id: "lower")) { }
            if (open.A)
                using (ui.Layer(modal: true, restoreFocus: true))
                using (ui.Box(focusable: true, width: 20, height: 20)) { }
        });
        driver.Focus(driver.Get("page"));

        var bytes = driver.WorstFrameBytes(
            (open, frames, entered),
            static (d, s) =>
            {
                var n = ++s.frames.Value % 40;
                if (n == 0)
                    s.open.A = true;
                else if (n == 10)
                    s.open.B = true;
                else if (n == 20)
                    s.open.A = false;
                else if (n == 30)
                    s.open.B = false;
                d.Frame();
                if (n == 20 && d.Focused?.Id == "lower")
                    s.entered.Value++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(entered.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task A_window_moving_over_a_panel_whose_layer_draws_with_it_allocates_nothing()
    {
        var model = new Model();
        var fill = Color.FromRgb(90, 90, 90);
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 400, height: 300))
            {
                using (
                    ui.Box(
                        width: 200,
                        height: 100,
                        position: Position.Absolute,
                        containsLayers: true
                    )
                )
                using (ui.Layer(align: Align.Start))
                using (ui.Box(width: 150, height: 80, background: fill)) { }
                using (
                    ui.Box(
                        width: 100,
                        height: 100,
                        position: Position.Absolute,
                        left: 50 + model.Count % 50,
                        background: fill
                    )
                ) { }
            }
        });

        var bytes = driver.WorstFrameBytes(
            model,
            static (d, m) =>
            {
                m.Count++;
                d.View.HitTest(new System.Numerics.Vector2(60, 40));
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_dialog_fading_in_and_out_every_10_frames_allocates_nothing()
    {
        var open = new Switches();
        var frames = new Counter();
        var shown = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Dialog(open: open.A, transition: new Transition(0.1f)))
                ui.DialogTitle(text: "Logging in");
        });

        var bytes = AllocationGate.WorstFrameBytes(() =>
        {
            if (++frames.Value % 10 == 0)
                open.A = !open.A;
            driver.Frame();
            shown.Value += driver.View.Layers.Length;
        });

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task A_sheet_sliding_in_and_out_every_10_frames_allocates_nothing()
    {
        var open = new Switches();
        var frames = new Counter();
        var shown = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Sheet(open: open.A, edge: SheetEdge.Right, transition: new Transition(0.1f)))
            using (ui.Box(focusable: true, width: 40, height: 20)) { }
        });

        var bytes = AllocationGate.WorstFrameBytes(() =>
        {
            if (++frames.Value % 10 == 0)
                open.A = !open.A;
            driver.Frame();
            shown.Value += driver.View.Layers.Length;
        });

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task An_overlay_opened_by_a_click_and_closed_by_escape_or_a_scrim_press_in_turn_allocates_nothing()
    {
        var open = new Switches();
        var frames = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 400, height: 200))
            {
                ui.Button(
                    text: "Open",
                    onClick: Callback.Of(open, static s => s.A = true),
                    id: "opener"
                );
                using (
                    ui.Overlay(
                        open: open.A,
                        onOpenChange: Callback<bool>.Of(open, static (s, value) => s.A = value),
                        closesOnScrimClick: true,
                        position: Position.Absolute,
                        left: 0,
                        top: 0,
                        right: 0,
                        bottom: 0
                    )
                )
                using (ui.Box(width: 60, height: 40)) { }
            }
        });
        var opener = driver.Get("opener");
        var shown = new Counter();

        var bytes = driver.WorstFrameBytes(
            (opener, frames, open, shown),
            static (d, s) =>
            {
                switch (++s.frames.Value % 30)
                {
                    case 0 or 15:
                        d.Click(s.opener, settle: false);
                        break;
                    case 10:
                        d.Press(Key.Escape, settle: false);
                        break;
                    case 25:
                        d.Click(new Vector2(390f, 190f), settle: false);
                        break;
                }
                d.Frame();
                if (s.open.A)
                    s.shown.Value++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task An_overlay_clear_of_a_cutout_whose_escape_closes_its_popover_first_allocates_nothing()
    {
        var closes = new Counter();
        var frames = new Counter();
        var shown = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 400, height: 200))
            using (
                ui.Overlay(
                    open: true,
                    onOpenChange: Callback<bool>.Of(closes, static (c, _) => c.Value++),
                    position: Position.Absolute,
                    left: 0,
                    top: 0,
                    right: 0,
                    bottom: 0
                )
            )
            using (
                ui.Popover(
                    content: Slot.Of(static ui =>
                    {
                        using (ui.Box(width: 60, height: 24)) { }
                    })
                )
            )
            using (ui.PopoverTrigger(id: "trigger"))
                ui.Text("More");
        });
        driver.View.SafeInsets = new Thickness(0f, 30f, 0f, 20f);
        driver.Settle();
        var trigger = driver.Get("trigger");

        var bytes = driver.WorstFrameBytes(
            (trigger, frames, shown),
            static (d, s) =>
            {
                switch (++s.frames.Value % 30)
                {
                    case 0:
                        d.Click(s.trigger, settle: false);
                        break;
                    case 10 or 20:
                        d.Press(Key.Escape, settle: false);
                        break;
                }
                d.Frame();
                s.shown.Value += d.View.Layers.Length;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
        await Assert.That(closes.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task A_tip_shown_after_its_delay_hopped_to_the_next_trigger_and_hidden_every_90_frames_allocates_nothing()
    {
        var frames = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8, padding: 40))
            {
                using (ui.Tooltip(text: "Saves the file"))
                    ui.Button(text: "Save", id: "save");
                using (ui.Tooltip(text: "Opens a file"))
                    ui.Button(text: "Load", id: "load");
                using (ui.Box(width: 40, height: 20, id: "blank")) { }
            }
        });
        var nodes = (
            save: driver.Get("save"),
            load: driver.Get("load"),
            blank: driver.Get("blank")
        );
        var shown = new Counter();

        var bytes = driver.WorstFrameBytes(
            (nodes, frames, shown),
            static (d, s) =>
            {
                switch (++s.frames.Value % 90)
                {
                    case 0:
                        d.Hover(s.nodes.save, settle: false);
                        break;
                    case 30:
                        d.Hover(s.nodes.load, settle: false);
                        break;
                    case 60:
                        d.Hover(s.nodes.blank, settle: false);
                        break;
                }
                d.Frame();
                s.shown.Value += d.View.Layers.Length;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
    }

    [Test]
    public async Task A_tip_shown_by_a_held_finger_and_by_keyboard_focus_in_turn_allocates_nothing()
    {
        var frames = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8, padding: 40))
            {
                using (ui.Tooltip(text: "Saves the file"))
                    ui.Button(text: "Save", id: "save");
                using (ui.Tooltip(text: "Opens a file"))
                    ui.Button(text: "Load", id: "load");
            }
        });
        var save = driver.Get("save");
        var shown = new Counter();

        var bytes = driver.WorstFrameBytes(
            (save, frames, shown),
            static (d, s) =>
            {
                if (++s.frames.Value % 10 == 0)
                    d.LongPress(s.save, settle: false);
                else
                    d.Tab(settle: false);
                d.Frame();
                s.shown.Value += d.View.Layers.Length;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(shown.Value).IsGreaterThan(0);
    }
}
