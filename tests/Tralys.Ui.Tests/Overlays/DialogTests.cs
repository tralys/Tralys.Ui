using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed partial class DialogTests
{
    static Callback<bool> Applied(Switches open, Reports reports) =>
        Callback<bool>.Of(
            open,
            reports,
            static (s, r, value) =>
            {
                r.Opens.Add(value);
                s.A = value;
            }
        );

    [Test]
    public async Task A_dialog_takes_focus_into_its_panel_as_it_opens_keeps_tab_inside_and_gives_focus_back_as_escape_or_its_close_button_closes_it()
    {
        var open = new Switches();
        var reports = new Reports();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                ui.Button(
                    text: "Open",
                    onClick: Callback.Of(open, static s => s.A = true),
                    id: "opener"
                );
                using (ui.Box(focusable: true, width: 40, height: 20, id: "beneath")) { }
            }
            using (ui.Dialog(open: open.A, onOpenChange: Applied(open, reports)))
            {
                ui.DialogTitle(text: "Rename");
                using (ui.Box(focusable: true, width: 40, height: 20, id: "first")) { }
                using (ui.Box(focusable: true, width: 40, height: 20, id: "second")) { }
                using (ui.DialogFooter())
                    ui.DialogClose(text: "Cancel");
            }
        });
        driver.Focus(driver.Get("opener"));

        driver.KeyDown(Key.Enter, settle: false);
        driver.Frame();
        driver.Frame();
        var layer = driver.View.Layers[0];
        var entered = layer.IsAncestorOrSelfOf(driver.Focused);
        var stops = new List<bool>();
        for (var i = 0; i < 6; i++)
        {
            driver.Tab();
            stops.Add(layer.IsAncestorOrSelfOf(driver.Focused));
        }
        driver.Press(Key.Escape);
        var escaped = (driver.View.Layers.Length, driver.Focused == driver.Get("opener"));
        driver.Click(driver.Get("opener"));
        driver.Click(driver.GetText("Cancel"));

        await Assert.That(entered).IsTrue();
        await Assert.That(stops).IsEquivalentTo([true, true, true, true, true, true]);
        await Assert.That(escaped).IsEqualTo((0, true));
        await Assert.That(reports.Opens).IsEquivalentTo([false, false]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("opener"));
    }

    [Test]
    public async Task A_dialog_given_a_transition_fades_in_as_it_opens_and_stays_drawn_while_it_fades_out_as_it_closes()
    {
        var open = new Switches();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Dialog(open: open.A, transition: new Transition(0.2f)))
                ui.DialogTitle(text: "Logging in");
        });

        open.A = true;
        driver.Frame();
        driver.Frame(0.1f);
        var opening = Scrim(driver).Visual.Opacity;
        driver.Settle();
        var opened = Scrim(driver).Visual.Opacity;
        open.A = false;
        driver.Frame();
        driver.Frame(0.1f);
        var closing = (driver.View.Layers.Length, Scrim(driver).Visual.Opacity);
        driver.Settle();

        await Assert.That(opening).IsNotNull().And.IsBetween(0.01f, 0.99f);
        await Assert.That(opened).IsEqualTo(1f);
        await Assert.That(closing.Item1).IsEqualTo(1);
        await Assert.That(closing.Item2).IsNotNull().And.IsBetween(0.01f, 0.99f);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
    }

    static Node Scrim(UiDriver driver) => driver.BoxOf<Dialog.Scrim>();

    [Test]
    public async Task A_dialog_opening_with_a_field_that_takes_focus_itself_leaves_focus_on_that_field()
    {
        var open = new Switches();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(focusable: true, width: 40, height: 20, id: "opener")) { }
            using (ui.Dialog(open: open.A))
            {
                using (ui.Box(focusable: true, width: 40, height: 20)) { }
                using (ui.Box(focusable: true, autoFocus: true, width: 40, height: 20, id: "field"))
                { }
            }
        });
        driver.Focus(driver.Get("opener"));

        open.A = true;
        driver.Settle();

        await Assert.That(driver.Focused).IsEqualTo(driver.Get("field"));
    }

    [Test]
    public async Task With_nothing_focused_keys_go_to_an_open_dialog_whose_enter_submits_and_whose_tab_focuses_its_first_stop()
    {
        var open = new Switches();
        var reports = new Reports();
        var behind = new Reports();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    direction: Direction.Column,
                    onKeyDown: Handler<KeyEvent>.Of(
                        behind,
                        static (Reports r, ref KeyEvent e) => r.Keys++
                    )
                )
            )
            {
                using (ui.Box(focusable: true, width: 40, height: 20, id: "opener")) { }
                using (ui.Dialog(open: open.A, onSubmit: reports.OnSubmit))
                    ui.Text("Saved");
            }
        });
        driver.Focus(driver.Get("opener"));
        open.A = true;
        driver.Settle();
        driver.View.ClearFocus();

        driver.KeyDown(Key.Enter, settle: false);
        var enterBehind = behind.Keys;
        driver.Type("a", settle: false);
        driver.Tab(settle: false);

        await Assert.That(reports.Submits).IsEqualTo(1);
        await Assert.That(enterBehind).IsEqualTo(0);
        await Assert.That(driver.View.Layers[0].IsAncestorOrSelfOf(driver.Focused)).IsTrue();
    }

    [Test]
    public async Task A_press_on_a_dialogs_scrim_reaches_nothing_beneath_reports_a_close_and_leaves_focus_until_it_closes()
    {
        var open = new Switches { A = true };
        var reports = new Reports();
        var beneath = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    width: 80,
                    height: 30,
                    onClick: Callback.Of(beneath, static c => c.Value++),
                    id: "beneath"
                )
            ) { }
            using (ui.Dialog(open: open.A, onOpenChange: reports.OnOpenChange))
            using (ui.Box(focusable: true, width: 40, height: 20, id: "field")) { }
        });
        var under = driver.CentreOf(driver.Get("beneath"));
        driver.Focus(driver.Get("field"));

        driver.Click(under);
        var held = (beneath.Value, driver.Focused == driver.Get("field"));
        open.A = false;
        driver.Settle();
        driver.Click(under);

        await Assert.That(held).IsEqualTo((0, true));
        await Assert.That(reports.Opens).IsEquivalentTo([false]);
        await Assert.That(beneath.Value).IsEqualTo(1);
    }

    [Test]
    public async Task A_dialog_opened_from_a_popover_takes_a_click_on_its_submit_and_leaves_the_popover_beneath_it_open()
    {
        var open = new Switches();
        var reports = new Reports();
        var popover = new Reports();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(padding: 20, align: Align.Start))
            using (
                ui.Popover(
                    onOpenChange: popover.OnOpenChange,
                    content: Slot.Of(
                        open,
                        static (ui, s) =>
                            ui.Button(
                                text: "Delete...",
                                onClick: Callback.Of(s, static s => s.A = true),
                                id: "ask"
                            )
                    )
                )
            )
            using (ui.PopoverTrigger(id: "trigger"))
                ui.Text("More");
            using (
                ui.Dialog(
                    open: open.A,
                    onOpenChange: Applied(open, reports),
                    onSubmit: reports.OnSubmit
                )
            )
            {
                ui.DialogTitle(text: "Delete the file?");
                using (ui.DialogFooter())
                    ui.DialogSubmit(text: "Delete");
            }
        });

        driver.Click(driver.Get("trigger"));
        driver.Click(driver.Get("ask"));
        var layers = driver.View.Layers.Length;
        driver.Click(driver.GetText("Delete"));

        await Assert.That(layers).IsEqualTo(2);
        await Assert.That(reports.Submits).IsEqualTo(1);
        await Assert.That(popover.Opens).IsEquivalentTo([true]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Pointer_input_on_a_dialogs_body_reaches_no_handler_state_or_cursor_of_the_card_it_is_written_in()
    {
        var log = new Log();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    width: 300,
                    height: 100,
                    cursor: Cursors.Hand,
                    onClick: Callback.Of(log, static l => l.Add("click")),
                    onPreviewPointerDown: Handler<PointerEvent>.Of(
                        log,
                        static (Log l, ref PointerEvent e) => l.Add("preview")
                    ),
                    onPointerDown: Handler<PointerEvent>.Of(
                        log,
                        static (Log l, ref PointerEvent e) => l.Add("down")
                    ),
                    onHoverChange: Callback<bool>.Of(log, static (l, _) => l.Add("hover")),
                    onDrag: Handler<DragEvent>.Of(
                        log,
                        static (Log l, ref DragEvent e) => l.Add("drag")
                    ),
                    onDrop: Handler<DropEvent>.Of(
                        log,
                        static (Log l, ref DropEvent e) => l.Add("drop")
                    ),
                    id: "card"
                )
            )
            {
                ui.Text("Card");
                using (ui.Dialog(open: true))
                {
                    ui.DialogTitle(text: "Details");
                    using (ui.Box(width: 40, height: 20, dragData: "chip", id: "chip")) { }
                    using (ui.Box(width: 120, height: 30, id: "body")) { }
                }
            }
        });
        var card = driver.Get("card");

        driver.Click(driver.Get("body"));
        driver.Drag(driver.Get("body"), new Vector2(40f, 0f));
        var held = driver.Hold(driver.Get("body"));
        var pressed = (card.States & InputStates.Pressed) != 0;
        held.Release();
        var chip = driver.Hold(driver.Get("chip"));
        chip.MoveTo(driver.Get("body"));
        chip.Release();

        await Assert.That(log.ToString()).IsEqualTo("");
        await Assert.That(pressed).IsFalse();
        await Assert.That(driver.Cursor).IsNull();
    }

    [Test]
    public async Task A_double_click_on_a_dialogs_body_runs_no_double_click_of_the_card_it_is_written_in()
    {
        var card = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    width: 300,
                    height: 100,
                    onDoubleClick: Callback.Of(card, static c => c.Value++),
                    id: "card"
                )
            )
            {
                ui.Text("Card");
                using (ui.Dialog(open: true))
                {
                    ui.DialogTitle(text: "Details");
                    using (ui.Box(width: 120, height: 30, id: "body")) { }
                }
            }
        });

        driver.DoubleClick(driver.Get("body"));

        await Assert.That(card.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_dialog_leaving_the_view_with_focus_inside_gives_it_back_to_its_opener_past_a_popup_inside_it_and_tells_its_field_after_it_left()
    {
        var shown = new Switches { A = true };
        var open = new Switches();
        var heard = new List<int>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(focusable: true, width: 40, height: 20, id: "opener")) { }
            if (!shown.A)
                return;
            using (ui.Dialog(open: open.A))
            {
                using (
                    ui.Box(
                        focusable: true,
                        width: 40,
                        height: 20,
                        onFocusChange: Callback<FocusChange>.Of(
                            heard,
                            static (h, change) =>
                            {
                                if (!change.Focused)
                                    h.Add(1);
                            }
                        ),
                        id: "field"
                    )
                ) { }
                using (ui.Popover(open: open.B, content: PopupField))
                    ui.Text("More");
            }
        });
        driver.Focus(driver.Get("opener"));
        open.A = true;
        driver.Settle();
        driver.Focus(driver.Get("field"));

        shown.A = false;
        driver.Frame();
        var left = (driver.View.Layers.Length, driver.Focused == driver.Get("opener"), heard.Count);

        shown.A = true;
        open.A = false;
        driver.Settle();
        driver.Focus(driver.Get("opener"));
        open.A = true;
        driver.Settle();
        driver.Focus(driver.Get("field"));
        open.B = true;
        driver.Settle();
        driver.Focus(driver.Get("popup-field"));
        shown.A = false;
        driver.Settle();

        await Assert.That(left).IsEqualTo((0, true, 1));
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("opener"));
    }

    static readonly Slot PopupField = Slot.Of(static ui =>
    {
        using (ui.Box(focusable: true, width: 40, height: 20, id: "popup-field")) { }
    });

    [Test]
    public async Task Enter_alone_or_with_ctrl_submits_a_dialog_once_unless_the_focused_field_takes_it_or_submitting_is_off_and_no_enter_leaves_it()
    {
        var model = new DialogModel();
        var reports = new Reports();
        var behind = new Reports();
        var plainText = new ObservableText("plain");
        var ownText = new ObservableText("own");
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    onKeyDown: Handler<KeyEvent>.Of(
                        behind,
                        static (Reports r, ref KeyEvent e) => r.Keys++
                    )
                )
            )
            using (
                ui.Dialog(open: true, onSubmit: reports.OnSubmit, submitDisabled: model.Disabled)
            )
            {
                ui.Input(text: plainText, id: "plain");
                ui.Input(
                    text: ownText,
                    onSubmit: Callback.Of(model, static m => m.OwnSubmits++),
                    id: "own"
                );
            }
        });

        driver.Press(Key.Enter);
        var onPanel = reports.Submits;
        driver.Click(driver.Get("own"));
        driver.Press(Key.Enter);
        var ownTook = (model.OwnSubmits, reports.Submits);
        driver.Click(driver.Get("plain"));
        driver.Press(Key.Enter);
        var plain = reports.Submits;
        driver.Press(Key.Enter, ModifierKeys.Shift);
        driver.Press(Key.Enter, ModifierKeys.Alt);
        var modified = reports.Submits;
        driver.Press(Key.Enter, ModifierKeys.Control);
        var ctrl = reports.Submits;
        model.Disabled = true;
        driver.Settle();
        driver.Press(Key.Enter);
        driver.Press(Key.Enter, ModifierKeys.Control);

        await Assert.That(onPanel).IsEqualTo(1);
        await Assert.That(ownTook).IsEqualTo((1, 1));
        await Assert.That(plain).IsEqualTo(2);
        await Assert.That(modified).IsEqualTo(2);
        await Assert.That(ctrl).IsEqualTo(3);
        await Assert.That(reports.Submits).IsEqualTo(3);
        await Assert.That(behind.Keys).IsEqualTo(0);
    }

    [Test]
    public async Task A_dialog_that_can_close_shows_a_corner_and_a_footer_close_button_and_one_that_can_submit_a_submit_button_disabled_while_submitting_is_off()
    {
        var model = new DialogModel();
        var reports = new Reports();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Dialog(
                        open: true,
                        onOpenChange: model.Closable ? reports.OnOpenChange : default,
                        onSubmit: model.Submits ? reports.OnSubmit : default,
                        submitDisabled: model.Disabled
                    )
                )
                using (ui.DialogFooter())
                {
                    ui.DialogClose();
                    ui.DialogSubmit(text: "Delete");
                }
            },
            context: TestIcons.Use
        );

        driver.Click(driver.BoxOf<CloseButton>());
        driver.Click(driver.GetText("Close"));
        driver.Click(driver.GetText("Delete"));
        model.Disabled = true;
        driver.Settle();
        driver.Click(driver.GetText("Delete"));
        var off = (ButtonAround(driver, "Delete").States & InputStates.Disabled) != 0;
        model.Closable = false;
        model.Submits = false;
        driver.Settle();

        await Assert.That(reports.Opens).IsEquivalentTo([false, false]);
        await Assert.That(reports.Submits).IsEqualTo(1);
        await Assert.That(off).IsTrue();
        await Assert.That(driver.All<CloseButton>()).IsEmpty();
        await Assert.That(driver.All<Button>()).IsEmpty();
    }

    [Test]
    public async Task A_dialog_written_without_a_title_or_a_footer_gives_neither_room()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Dialog(open: true))
            using (ui.Box(width: 200, height: 40, id: "body")) { }
        });

        var body = driver.Get("body").ViewBounds;
        var panel = PanelOf(driver.Get<Dialog>());

        await Assert
            .That((body.Y - panel.Y, panel.Bottom - body.Bottom, body.X - panel.X))
            .IsEqualTo((17f, 17f, 17f));
    }

    [Test]
    public async Task A_footers_start_slot_shows_at_its_start_and_follows_the_state_it_reads()
    {
        var label = new Label { Text = "first" };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Dialog(open: true, onOpenChange: Callback<bool>.Of(static _ => { })))
            using (ui.DialogFooter(start: Slot.Of(label, static (ui, l) => ui.Text(l.Text))))
                ui.DialogClose();
        });
        var first = driver.GetText("first").ViewBounds.X < driver.GetText("Close").ViewBounds.X;

        label.Text = "second";
        driver.Settle();

        await Assert.That(first).IsTrue();
        driver.GetText("second");
    }

    [Test]
    public async Task A_dialog_taller_than_the_view_stops_16_short_of_its_edges_and_a_body_written_as_a_scroll_box_scrolls_only_down_under_a_still_title()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Dialog(open: true))
                {
                    ui.DialogTitle(text: "Licence");
                    using (
                        ui.Box(
                            direction: Direction.Column,
                            overflow: Overflow.ScrollY,
                            height: 400,
                            id: "body"
                        )
                    )
                    using (ui.Box(width: 200, height: 800)) { }
                }
            },
            size: new Size(400, 300)
        );
        var panel = PanelOf(driver.Get<Dialog>());
        var title = driver.GetText("Licence").ViewBounds;
        var body = driver.Get("body");
        var top = body.Children.GetEnumerator();
        top.MoveNext();
        var content = top.Current;
        var before = content.ViewBounds;

        driver.Wheel(body, new Vector2(0f, -3f));
        driver.Wheel(body, new Vector2(-3f, 0f));

        await Assert.That((panel.Y, panel.Bottom)).IsEqualTo((16f, 284f));
        await Assert.That(driver.GetText("Licence").ViewBounds).IsEqualTo(title);
        await Assert.That(content.ViewBounds.Y).IsLessThan(before.Y);
        await Assert.That(content.ViewBounds.X).IsEqualTo(before.X);
    }

    static Node ButtonAround(UiDriver driver, string text) =>
        OverlayProbes.BoxOf(
            driver.GetText(text).Above(static n => n.Component == typeof(Button))
                ?? throw new InvalidOperationException($"No button says {text}.")
        );

    static Rect PanelOf(Node dialog) =>
        dialog.All(static n => n.Kind == NodeKind.Box && n.Layout.Border.Left > 0f)[0].ViewBounds;

    sealed partial class DialogModel : ObservableObject
    {
        [ObservableProperty]
        public partial bool Disabled { get; set; }

        [ObservableProperty]
        public partial bool Closable { get; set; } = true;

        [ObservableProperty]
        public partial bool Submits { get; set; } = true;

        public int OwnSubmits;
    }

    sealed partial class Label : ObservableObject
    {
        [ObservableProperty]
        public partial string Text { get; set; } = "";
    }
}
