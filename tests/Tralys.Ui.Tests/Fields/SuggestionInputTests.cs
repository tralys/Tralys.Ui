using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class SuggestionInputTests
{
    static readonly string[] Projects =
    [
        "Dreamline",
        "Dreamland",
        "Nimbus",
        "Sunrise",
        "Driftwood",
        "Aurora",
        "Ørn Systems",
        "dreamline",
    ];

    static ISuggestionSource Local(string[] names) =>
        new LocalSuggestions(
            names.Length == 0
                ? default
                : Callback<List<string>>.Of(names, static (names, n) => n.AddRange(names))
        );

    [Test]
    public async Task Its_rows_show_its_item_slot_and_its_field_ends_in_its_trailing_slot()
    {
        var owner = new SuggestOwner
        {
            Source = Local(Projects),
            Item = Slot<SuggestionSlot>.Of(
                static (ui, slot, _) => ui.Text(ui.Format($"> {slot.Text}"))
            ),
            Trailing = Slot.Of(static ui =>
            {
                using (ui.Box(width: 16, height: 16, id: "pick")) { }
            }),
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("nim");
        var field = driver.Get("field").ViewBounds;
        var pick = driver.Get("pick").ViewBounds;

        driver.GetText("> Nimbus");
        await Assert
            .That(
                pick.X >= field.X
                    && pick.Right <= field.Right
                    && pick.Y >= field.Y
                    && pick.Bottom <= field.Bottom
            )
            .IsTrue();
    }

    [Test]
    public async Task A_rows_item_slot_shows_the_value_a_fresh_answer_gives_it_under_the_same_text()
    {
        var owner = new SuggestOwner
        {
            Source = new OneName(),
            Item = Slot<SuggestionSlot>.Of(
                static (ui, slot, _) => ui.Text(slot.Value as string ?? "")
            ),
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("a");
        driver.Type("l");

        driver.GetText("alex@2");
    }

    [Test]
    public async Task Typing_offers_the_names_starting_with_the_text_then_those_holding_it_ignoring_case_once_each()
    {
        var owner = new SuggestOwner { Source = Local(Projects) };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        var shown = new List<string>();
        foreach (
            var key in (string[])["d", "r", "\b", "\b", "n", "i", "x", "\b", "\b", "\b", " ", " dr"]
        )
        {
            if (key == "\b")
                driver.Press(Key.BackSpace);
            else if (key == " dr")
            {
                driver.Press(Key.A, ModifierKeys.Control);
                driver.Type(key);
            }
            else
                driver.Type(key);
            shown.Add(string.Join("|", Suggests.Rows(driver)));
        }

        await Assert
            .That(shown)
            .IsEquivalentTo([
                "Dreamline|Dreamland|Driftwood",
                "Dreamline|Dreamland|Driftwood",
                "Dreamline|Dreamland|Driftwood",
                "",
                "Nimbus|Dreamline|Dreamland|Sunrise|Ørn Systems",
                "Nimbus",
                "",
                "Nimbus",
                "Nimbus|Dreamline|Dreamland|Sunrise|Ørn Systems",
                "",
                "",
                "Dreamline|Dreamland|Driftwood",
            ]);
    }

    [Test]
    public async Task No_rows_show_once_typed_back_to_blank_left_by_the_focus_or_given_text_while_unfocused()
    {
        var owner = new SuggestOwner { Source = Local(Projects) };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d");
        driver.Press(Key.BackSpace);
        var blanked = Suggests.Rows(driver).Count;
        driver.Type("d");
        var again = Suggests.Rows(driver).Count;
        driver.Tab(shift: true);
        var left = Suggests.Rows(driver).Count;
        owner.Text.Set("dr");
        driver.Settle();

        await Assert.That((blanked, again, left)).IsEqualTo((0, 3, 0));
        await Assert.That(Suggests.Rows(driver)).IsEmpty();
    }

    [Test]
    public async Task The_arrows_wrap_round_the_rows_the_pointer_lights_one_too_and_enter_tab_or_a_click_takes_the_lit_row()
    {
        var owner = new SuggestOwner { Source = Local(Projects) };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("dr");

        var lit = new List<string> { Suggests.Lit(driver) ?? "" };
        foreach (
            var (key, modifiers) in ((Key, ModifierKeys)[])
                [
                    (Key.Up, default),
                    (Key.Down, default),
                    (Key.Down, default),
                    (Key.Down, ModifierKeys.Control),
                ]
        )
        {
            driver.Press(key, modifiers);
            lit.Add(Suggests.Lit(driver) ?? "");
        }
        driver.Press(Key.Tab);
        var tabbed = (
            owner.Text.ToString(),
            Suggests.Rows(driver).Count,
            driver.Focused == Suggests.Text(driver),
            Suggests.Selection(driver)
        );
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("dr");
        driver.Hover(Suggests.Row(driver, 2));
        var hovered = Suggests.Lit(driver);
        driver.Press(Key.Up);
        driver.Press(Key.Enter);
        var entered = (owner.Text.ToString(), Suggests.Rows(driver).Count);
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("ni");
        driver.Click(Suggests.Row(driver, 0));

        await Assert
            .That(lit)
            .IsEquivalentTo(["Dreamline", "Driftwood", "Dreamline", "Dreamland", "Dreamland"]);
        await Assert.That(tabbed).IsEqualTo(("Dreamland", 0, true, (9, 9)));
        await Assert.That(hovered).IsEqualTo("Driftwood");
        await Assert.That(entered).IsEqualTo(("Dreamland", 0));
        await Assert.That(owner.Submits).IsEmpty();
        await Assert.That(owner.Text.ToString()).IsEqualTo("Nimbus");
        await Assert.That(driver.Focused).IsSameReferenceAs(Suggests.Text(driver));
    }

    [Test]
    public async Task Keys_a_row_cannot_take_stay_the_fields_and_shift_tab_steps_back_taking_none()
    {
        var owner = new SuggestOwner { Source = Local(["Nightfall"]), EmptyText = "No match" };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("Nightfall");
        driver.Press(Key.Enter);
        var matched = (owner.Submits.Count, Suggests.Rows(driver).Count);
        driver.Type("x");
        var empty = Suggests.IsOpen(driver);
        var up = driver.KeyDown(Key.Up);
        driver.KeyUp(Key.Up);
        driver.Press(Key.Enter);
        var closed = Suggests.IsOpen(driver);
        driver.Press(Key.BackSpace);
        driver.Tab(shift: true);

        await Assert.That(matched).IsEqualTo((1, 0));
        await Assert.That((empty, up, closed)).IsEqualTo((true, false, false));
        await Assert.That(owner.Submits).IsEquivalentTo(["Nightfall", "Nightfallx"]);
        await Assert.That(owner.Text.ToString()).IsEqualTo("Nightfall");
        await Assert.That(driver.Focused).IsSameReferenceAs(driver.Get("before"));
    }

    [Test]
    public async Task Escape_closes_only_the_rows_with_any_modifier_and_the_next_reaches_the_overlay_around_the_field()
    {
        var closes = new Counter();
        var source = Local(Projects);
        var text = new ObservableText();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Overlay(
                    open: true,
                    onOpenChange: Callback<bool>.Of(closes, static (c, _) => c.Value++)
                )
            )
                ui.SuggestionInput(text: text, source: source, width: 200, id: "field");
        });
        driver.Focus(Suggests.Text(driver));

        driver.Type("d");
        driver.Press(Key.Escape);
        var first = (Suggests.Rows(driver).Count, closes.Value);
        driver.Type("r");
        driver.Press(Key.Escape, ModifierKeys.Shift);
        var shifted = (Suggests.Rows(driver).Count, closes.Value);
        driver.Press(Key.Escape);

        await Assert.That((first, shifted)).IsEqualTo(((0, 0), (0, 0)));
        await Assert.That(closes.Value).IsEqualTo(1);
    }

    [Test]
    public async Task A_groups_caption_and_a_right_click_take_no_row_and_a_tap_takes_one_keeping_the_fields_focus_and_caret()
    {
        var owner = new SuggestOwner { Source = new GroupedNames() };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("xyz");
        driver.Press(Key.Left);
        driver.Press(Key.Down);

        var caption = driver.GetText("Towns");
        driver.Hover(caption);
        var hovered = Suggests.Lit(driver);
        driver.Click(caption);
        var clicked = (
            owner.Text.ToString(),
            Suggests.Selection(driver),
            driver.Focused == Suggests.Text(driver)
        );
        driver.Click(Suggests.Row(driver, 0), button: MouseButton.Right);
        var right = owner.Text.ToString();
        driver.Tap(Suggests.Row(driver, 1));

        await Assert.That(hovered).IsEqualTo("Brightwater");
        await Assert.That(clicked).IsEqualTo(("xyz", (2, 2), true));
        await Assert.That(right).IsEqualTo("xyz");
        await Assert.That(owner.Text.ToString()).IsEqualTo("Brightwater");
        await Assert.That(driver.Focused).IsSameReferenceAs(Suggests.Text(driver));
    }

    [Test]
    public async Task The_popup_opens_below_the_field_as_wide_as_it_counts_the_matches_past_its_rows_and_holds_its_footer()
    {
        var label = new Entry("first");
        var owner = new SuggestOwner
        {
            Source = Local(["Aaron Long Name Longer Than The Field", "Ab", "Ac", "Ad"]),
            MaxSuggestions = 3,
            Footer = Slot.Of(label, static (ui, l) => ui.Text(l.Value)),
            Width = 120f,
            MinPopupWidth = 160f,
            MaxPopupHeight = 60f,
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("a");
        var field = driver.Get("field").ViewBounds;
        var popup = Nodes.Find(driver.Get<SuggestionRows>(), NodeKind.Box).ViewBounds;
        var more = driver.GetText("+1 more · keep typing").ViewBounds;
        var cut = driver.GetText("Aaron Long Name Longer Than The Field").ViewBounds;
        label.Value = "second";
        driver.Settle();

        await Assert.That((popup.X, popup.Y)).IsEqualTo((field.X, field.Bottom));
        await Assert.That(popup.Width).IsEqualTo(160f);
        await Assert.That(popup.Height).IsEqualTo(70f);
        await Assert.That(cut.Right).IsLessThan(popup.Right);
        await Assert.That(more.Width).IsGreaterThan(0f);
        await Assert.That(driver.GetText("second").ViewBounds.Width).IsGreaterThan(0f);
    }

    [Test]
    public async Task A_remote_source_asks_once_typing_pauses_and_drops_an_answer_to_text_since_changed()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source() };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.1f);
        driver.Type("r", settle: false);
        driver.Frame(0.1f);
        var early = server.Asks.Count;
        driver.Frame(0.2f);
        driver.Frame(0f);
        driver.Type("x", settle: false);
        server.Answer(0, "Dreamland");
        driver.Frame(0f);

        await Assert.That(early).IsEqualTo(0);
        await Assert.That(server.Queries).IsEquivalentTo(["dr"]);
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    [Test]
    public async Task Rows_an_owner_fills_as_its_text_changes_ask_once_typing_pauses_and_a_taken_row_goes_to_the_owner()
    {
        var server = new FakeServer();
        var source = server.Source();
        var taken = new List<string>();
        var owner = new SuggestOwner
        {
            Rows = new SuggestionList(5),
            OnAccept = Callback<SuggestionSlot>.Of(taken, static (t, slot) => t.Add(slot.Text)),
        };
        owner.Text.Changed += () => source.Suggest(owner.Text.Span, owner.Rows);
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.1f);
        var early = server.Asks.Count;
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Answer(0, "Dreamland");
        driver.Frame(0f);
        driver.Press(Key.Enter);

        await Assert.That(early).IsEqualTo(0);
        await Assert.That(server.Queries).IsEquivalentTo(["d"]);
        await Assert.That(taken).IsEquivalentTo(["Dreamland"]);
        await Assert.That(owner.Text.ToString()).IsEqualTo("d");
    }

    [Test]
    public async Task Rows_a_field_shows_wait_for_typing_to_pause_after_other_rows_showing_them_go()
    {
        var server = new FakeServer();
        var source = server.Source();
        var owner = new SuggestOwner { Rows = new SuggestionList(5) };
        owner.Text.Changed += () => source.Suggest(owner.Text.Span, owner.Rows);
        var echoed = true;
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.SuggestionInput(text: owner.Text, rows: owner.Rows, width: 200, id: "field");
                if (echoed)
                    ui.SuggestionRows(rows: owner.Rows);
            }
        });
        echoed = false;
        driver.Rerender();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.1f);

        await Assert.That(server.Asks.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Unmounting_the_field_closes_rows_its_owner_keeps_and_tells_the_owner()
    {
        var text = new ObservableText();
        var rows = new SuggestionList(5);
        var dismissals = new List<int>();
        text.Changed += () =>
        {
            rows.BeginRows();
            rows.AddRow("Dreamland");
            rows.EndRows(final: true);
        };
        var shown = true;
        using var driver = UiDriver.Render(ui =>
        {
            if (shown)
                ui.SuggestionInput(
                    text: text,
                    rows: rows,
                    onDismiss: Callback.Of(dismissals, static d => d.Add(0)),
                    width: 200,
                    id: "field"
                );
        });
        driver.Focus(Suggests.Text(driver));
        driver.Type("d");
        var before = dismissals.Count;

        shown = false;
        driver.Rerender();

        await Assert.That(rows.IsOpen).IsFalse();
        await Assert.That(dismissals.Count - before).IsEqualTo(1);
    }

    [Test]
    public async Task Blanking_the_text_closes_rows_its_owner_keeps_and_tells_the_owner()
    {
        var text = new ObservableText();
        var rows = new SuggestionList(5);
        var dismissals = new List<int>();
        text.Changed += () =>
        {
            if (text.Span.IsEmpty)
                return;
            rows.BeginRows();
            rows.AddRow("Dreamland");
            rows.EndRows(final: true);
        };
        using var driver = UiDriver.Render(ui =>
            ui.SuggestionInput(
                text: text,
                rows: rows,
                onDismiss: Callback.Of(dismissals, static d => d.Add(0)),
                width: 200,
                id: "field"
            )
        );
        driver.Focus(Suggests.Text(driver));

        driver.Type("d");
        var shown = Suggests.Rows(driver).Count;
        var before = dismissals.Count;
        driver.Press(Key.BackSpace);

        await Assert.That(shown).IsEqualTo(1);
        await Assert.That(rows.IsOpen).IsFalse();
        await Assert.That(dismissals.Count - before).IsEqualTo(1);
    }

    [Test]
    public async Task An_answer_from_another_thread_writes_its_rows_on_the_views_and_a_failure_throws_there_only_for_the_text_still_shown()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source() };
        using var driver = owner.Render();
        var view = Environment.CurrentManagedThreadId;
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        var answering = new Thread(() => server.Answer(0, "Dreamland"));
        answering.Start();
        answering.Join();
        var before = Suggests.Rows(driver).Count;
        driver.Frame(0f);
        var written = (server.Writer, Suggests.Rows(driver).Count);
        driver.Type("r", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        driver.Type("x", settle: false);
        server.Fail(1, "dr");
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Fail(2, "drx");
        var thrown = Assert.Throws<InvalidOperationException>(() => driver.Frame(0f));

        await Assert.That(before).IsEqualTo(0);
        await Assert.That(written).IsEqualTo((view, 1));
        var failure = await Assert.That(thrown).IsNotNull();
        await Assert.That(failure.Message).IsEqualTo("drx");
    }

    [Test]
    public async Task Escape_drops_an_answer_on_its_way_and_the_ask_waiting_on_the_pause()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source() };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        driver.Press(Key.Escape, settle: false);
        server.Answer(0, "Dreamland");
        driver.Frame(0f);
        var dropped = Suggests.IsOpen(driver);
        driver.Type("r", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Answer(1, "Dreamland", "Drakkar");
        driver.Frame(0f);
        var shown = Suggests.Rows(driver).Count;
        driver.Type("a", settle: false);
        var taken = driver.KeyDown(Key.Escape, settle: false);
        driver.KeyUp(Key.Escape, settle: false);
        driver.Frame(0.5f);
        driver.Frame(0f);

        await Assert.That((dropped, shown, taken)).IsEqualTo((false, 2, true));
        await Assert.That(server.Queries).IsEquivalentTo(["d", "dr"]);
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    [Test]
    public async Task Typing_past_a_remote_answer_narrows_its_rows_in_any_case_behind_the_clients_own_keeping_a_groups_header()
    {
        var server = new FakeServer { Header = "Guilds" };
        var owner = new SuggestOwner
        {
            Source = server.Source(
                local: Handler<SuggestionQuery>.Of(
                    static (ref SuggestionQuery q) =>
                    {
                        if (
                            "Drakkar"
                                .AsSpan()
                                .StartsWith(q.Text, StringComparison.OrdinalIgnoreCase)
                        )
                            q.Rows.AddRow("Drakkar");
                    }
                )
            ),
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0f);
        var keystroke = Suggests.Rows(driver).ToList();
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Answer(0, "Dreamland", "Dragonfire", "Dragonfire Keep");
        driver.Frame(0f);
        var answered = Suggests.Rows(driver).ToList();
        driver.Type("RAGONFIRE", settle: false);
        driver.Frame(0f);
        var narrowed = Suggests.Rows(driver).ToList();
        var header = Suggests.Header(driver, 0);

        await Assert.That(keystroke).IsEquivalentTo(["Drakkar"]);
        await Assert
            .That(answered)
            .IsEquivalentTo(["Drakkar", "Dreamland", "Dragonfire", "Dragonfire Keep"]);
        await Assert.That(narrowed).IsEquivalentTo(["Dragonfire", "Dragonfire Keep"]);
        await Assert.That(header).IsEqualTo("Guilds");
        await Assert.That(server.Queries).IsEquivalentTo(["d"]);
    }

    [Test]
    public async Task Typing_past_a_remote_answer_leaves_a_header_whose_group_lost_its_rows_off_the_next_groups()
    {
        var owner = new SuggestOwner
        {
            Source = new RemoteSuggestions<string[][]>(
                Query<string, ValueTask<string[][]>>.Of(static _ => new ValueTask<string[][]>([
                    ["Dover"],
                    ["Drake"],
                ])),
                Query<SuggestionReply<string[][]>, bool>.Of(static answer =>
                {
                    var (reply, rows) = (answer.Reply, answer.Rows);
                    rows.AddGroup(reply[0], "", static (_, _) => true, Row, static _ => "Towns", 5);
                    rows.AddGroup(reply[1], "", static (_, _) => true, Row, static _ => "", 5);
                    return true;
                })
            ),
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        var answered = Suggests.Rows(driver);
        driver.Type("r", settle: false);
        driver.Frame(0f);

        await Assert.That(answered).IsEquivalentTo(["Dover", "Drake"]);
        await Assert.That(Suggests.Rows(driver)).IsEquivalentTo(["Drake"]);
        await Assert.That(Suggests.Header(driver, 0)).IsEqualTo("");
    }

    [Test]
    public async Task Rows_shown_in_no_view_take_a_failure_where_the_fetch_finishes_only_for_the_text_last_asked()
    {
        var server = new FakeServer();
        var source = server.Source();
        var rows = new SuggestionList(5);
        var posts = new Posts();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(posts);
        InvalidOperationException? thrown;
        try
        {
            source.Suggest("d", rows);
            source.Suggest("dr", rows);
            server.Fail(0, "d");
            posts.Run();
            server.Fail(1, "dr");
            thrown = Assert.Throws<InvalidOperationException>(posts.Run);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var failure = await Assert.That(thrown).IsNotNull();
        await Assert.That(failure.Message).IsEqualTo("dr");
    }

    [Test]
    public async Task A_remote_answer_whose_writer_throws_on_the_views_thread_throws_there_and_shows_none_of_its_rows()
    {
        var asks = new List<TaskCompletionSource<string[]>>();
        var owner = new SuggestOwner
        {
            Source = new RemoteSuggestions<string[]>(
                Query<string, ValueTask<string[]>>.Of(_ =>
                {
                    var reply = new TaskCompletionSource<string[]>();
                    asks.Add(reply);
                    return new ValueTask<string[]>(reply.Task);
                }),
                Query<SuggestionReply<string[]>, bool>.Of(static answer =>
                {
                    answer.Rows.AddRow(answer.Reply[0]);
                    throw new InvalidOperationException("written");
                })
            ),
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        asks[0].SetResult(["Dreamland"]);
        var thrown = Assert.Throws<InvalidOperationException>(() => driver.Frame(0f));
        driver.Frame(0f);

        var failure = await Assert.That(thrown).IsNotNull();
        await Assert.That(failure.Message).IsEqualTo("written");
        await Assert.That(Suggests.Rows(driver).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Rows_a_view_stopped_showing_take_an_answer_where_the_fetch_finishes()
    {
        var server = new FakeServer();
        var source = server.Source();
        var rows = new SuggestionList(5);
        var shown = true;
        using var driver = UiDriver.Render(ui =>
        {
            if (shown)
                ui.SuggestionRows(rows: rows);
        });
        source.Suggest("d", rows);
        driver.Frame(0.3f);
        driver.Frame(0f);
        shown = false;
        driver.Rerender();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            source.Suggest("dr", rows);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var answering = new Thread(() => server.Answer(1, "Dreamland"));
        answering.Start();
        answering.Join();

        await Assert.That(server.Queries).IsEquivalentTo(["d", "dr"]);
        await Assert.That((rows.Count, server.Writer)).IsEqualTo((1, answering.ManagedThreadId));
    }

    [Test]
    public async Task Rows_moved_to_another_view_from_one_closed_mid_pause_wait_out_the_pause_there()
    {
        var server = new FakeServer();
        var source = server.Source();
        var rows = new SuggestionList(5);
        var closed = UiDriver.Render(ui => ui.SuggestionRows(rows: rows));
        source.Suggest("d", rows);
        closed.Dispose();
        using var driver = UiDriver.Render(ui => ui.SuggestionRows(rows: rows));

        source.Suggest("dr", rows);
        driver.Frame(0.3f);
        driver.Frame(0f);

        await Assert.That(server.Queries).IsEquivalentTo(["dr"]);
    }

    [Test]
    public async Task A_fresh_answer_keeps_a_row_the_arrows_lit_a_default_pick_follows_it_and_a_refused_one_never_opens()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source(), EmptyText = "No guilds" };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));

        void Answer(int ask, params string[] names)
        {
            driver.Frame(0.3f);
            driver.Frame(0f);
            server.Answer(ask, names);
            driver.Frame(0f);
        }

        driver.Type("dr", settle: false);
        Answer(0, "Dragonfire", "Drakkar");
        driver.Type("a", settle: false);
        driver.Press(Key.Down, settle: false);
        Answer(1, "Dragonfire", "Drakkar");
        var kept = Suggests.Lit(driver);
        driver.Press(Key.BackSpace, settle: false);
        Answer(2, "Drakkar", "Dragonfire");
        var followed = Suggests.Lit(driver);
        driver.Type("x", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Refuse(3);
        driver.Frame(0f);

        await Assert.That((kept, followed)).IsEqualTo(("Drakkar", "Drakkar"));
        await Assert.That(server.Queries).IsEquivalentTo(["dr", "dra", "dr", "drx"]);
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    [Test]
    public async Task Swapping_the_source_with_an_answer_on_its_way_closes_the_rows_and_drops_it()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source() };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Answer(0, "Dreamland");
        driver.Frame(0f);
        driver.Type("r", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        var open = Suggests.IsOpen(driver);

        owner.Source = Local([]);
        driver.Rerender();
        server.Answer(1, "Dreamland");
        driver.Frame(0f);

        await Assert.That(open).IsTrue();
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    [Test]
    public async Task A_submit_drops_the_answer_on_its_way()
    {
        var server = new FakeServer();
        var owner = new SuggestOwner { Source = server.Source() };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("d", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);

        driver.Press(Key.Enter, settle: false);
        server.Answer(0, "Dreamland");
        driver.Frame(0f);

        await Assert.That(owner.Submits).IsEquivalentTo(["d"]);
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    [Test]
    public async Task The_arrows_keep_the_lit_row_in_view_past_the_popups_height()
    {
        var names = new string[20];
        for (var i = 0; i < names.Length; i++)
            names[i] = "name " + i;
        var owner = new SuggestOwner
        {
            Source = Local(names),
            MaxSuggestions = 20,
            MaxPopupHeight = 100,
        };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("n");

        for (var i = 0; i < 12; i++)
            driver.Press(Key.Down);
        var popup = Nodes.Find(driver.Get<SuggestionRows>(), NodeKind.Box).ViewBounds;
        var row = Suggests.Row(driver, 12).ViewBounds;

        await Assert.That(Suggests.Lit(driver)).IsEqualTo("name 12");
        await Assert.That(row.Bottom).IsLessThanOrEqualTo(popup.Bottom);
    }

    [Test]
    public async Task Taking_a_row_closes_rows_its_owner_fills_as_the_text_changes()
    {
        var owner = new SuggestOwner { Rows = new SuggestionList(5) };
        owner.Text.Changed += () => Local(Projects).Suggest(owner.Text.Span, owner.Rows);
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("d");

        driver.Press(Key.Enter);

        await Assert.That(owner.Text.ToString()).IsEqualTo("Dreamline");
        await Assert.That(Suggests.IsOpen(driver)).IsFalse();
    }

    static (string Text, object? Value, string Detail) Row(string name) => (name, null, "");

    sealed class OneName : ISuggestionSource
    {
        public void Suggest(ReadOnlySpan<char> query, SuggestionList rows)
        {
            rows.BeginRows();
            rows.AddRow("Alex", value: query.Length == 1 ? "alex@1" : "alex@2");
            rows.EndRows(final: true);
        }

        public void Cancel() { }
    }

    sealed class Posts : SynchronizationContext
    {
        readonly Queue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) =>
            _posts.Enqueue((d, state));

        public void Run()
        {
            while (_posts.TryDequeue(out var post))
                post.Callback(post.State);
        }
    }

    sealed class GroupedNames : ISuggestionSource
    {
        public void Suggest(ReadOnlySpan<char> query, SuggestionList rows)
        {
            rows.BeginRows();
            rows.AddRow("Ashford", "Towns");
            rows.AddRow("Brightwater");
            rows.EndRows(final: true);
        }

        public void Cancel() { }
    }
}
