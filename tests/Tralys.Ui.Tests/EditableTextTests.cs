using System.Numerics;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class EditableTextTests
{
    static Callback<TextSelection> Into(List<TextSelection> log) =>
        Callback<TextSelection>.Of(log, static (l, s) => l.Add(s));

    [Test]
    public async Task On_edit_runs_once_after_each_edit_has_reached_the_text_and_never_for_a_change_from_outside()
    {
        var text = new ObservableText();
        var edits = new List<string>();
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(
                text: text,
                onEdit: Callback.Of(text, edits, static (t, e) => e.Add(t.ToString())),
                id: "field",
                width: 200
            )
        );
        var field = driver.Get("field");
        driver.Focus(field);

        driver.Type("ab");
        driver.Type("c");
        driver.Press(Key.BackSpace);
        driver.Press(Key.Z, ModifierKeys.Control);
        text.Set("xyz");
        driver.Settle();

        await Assert.That(edits).IsEquivalentTo(["ab", "abc", "ab", "abc"]);
        await Assert.That(field.Text.ToString()).IsEqualTo("xyz");
    }

    [Test]
    public async Task An_edit_the_owner_sets_back_as_it_changes_is_replaced_by_the_text()
    {
        var text = new ObservableText();
        var reports = new List<string>();
        text.Changed += () =>
        {
            if (text.IsEmpty)
                return;
            reports.Add(text.ToString());
            text.Clear();
        };
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(text: text, id: "field", width: 200)
        );
        var field = driver.Get("field");
        driver.Focus(field);

        driver.Type("ab");

        await Assert.That(reports).IsEquivalentTo(["ab"]);
        await Assert.That(field.Text.ToString()).IsEqualTo("");
    }

    [Test]
    public async Task A_change_from_outside_is_one_undo_step_and_keeps_the_caret_where_the_text_reaches()
    {
        var text = new ObservableText("hello");
        var selections = new List<TextSelection>();
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(
                text: text,
                onSelectionChange: Into(selections),
                id: "field",
                width: 200
            )
        );
        var field = driver.Get("field");
        driver.Focus(field);
        driver.Press(Key.End);

        text.Set("hi");
        driver.Settle();

        await Assert.That(field.Text.ToString()).IsEqualTo("hi");
        await Assert.That(selections[^1]).IsEqualTo(new TextSelection(2, 2));
        driver.Press(Key.Z, ModifierKeys.Control);
        await Assert.That(text.ToString()).IsEqualTo("hello");
    }

    [Test]
    public async Task A_run_of_changes_from_outside_undoes_as_one_step_and_one_ending_where_it_began_leaves_none()
    {
        var dragged = new ObservableText("10");
        var returned = new ObservableText("10");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.EditableText(text: dragged, id: "dragged", width: 200);
                ui.EditableText(text: returned, id: "returned", width: 200);
            }
        });

        driver.Focus(driver.Get("dragged"));
        driver.Press(Key.End);
        foreach (var value in (string[])["20", "30", "40"])
        {
            dragged.Set(value);
            driver.Settle();
        }
        driver.Press(Key.Z, ModifierKeys.Control);

        driver.Focus(driver.Get("returned"));
        driver.Press(Key.End);
        driver.Type("5");
        foreach (var value in (string[])["70", "105"])
        {
            returned.Set(value);
            driver.Settle();
        }
        driver.Press(Key.Z, ModifierKeys.Control);

        await Assert.That(dragged.ToString()).IsEqualTo("10");
        await Assert.That(returned.ToString()).IsEqualTo("10");
    }

    [Test]
    public async Task Code_focus_selects_all_and_a_click_puts_the_caret_where_it_lands()
    {
        var selections = new List<TextSelection>();
        var text = new ObservableText("hello world");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.EditableText(
                    text: text,
                    onSelectionChange: Into(selections),
                    id: "field",
                    width: 200
                );
                using (ui.Box(focusable: true, width: 20, height: 20, id: "other")) { }
            }
        });
        var field = driver.Get("field");

        driver.Focus(field);
        await Assert.That(selections[^1]).IsEqualTo(new TextSelection(0, 11));

        driver.Click(driver.Get("other"));
        driver.Click(field, new Vector2(1f, field.ViewBounds.Height / 2f));
        await Assert.That(selections[^1]).IsEqualTo(new TextSelection(0, 0));
    }

    [Test]
    public async Task A_key_that_types_stays_with_an_editable_field_before_any_shortcut_and_a_read_only_one_passes_it_on()
    {
        var ran = new List<string>();
        var readOnly = false;
        var text = new ObservableText();
        using var driver = UiDriver.Render(ui =>
        {
            ui.Shortcut(Chord.Of(Key.Q), Callback.Of(ran, static r => r.Add("shortcut")));
            ui.EditableText(text: text, readOnly: readOnly, id: "field", width: 200);
        });
        driver.Focus(driver.Get("field"));

        driver.KeyDown(Key.Q);
        driver.Type("q");
        driver.KeyUp(Key.Q);
        var typed = driver.Get("field").Text.ToString();
        var ranWhileEditable = ran.Count;
        readOnly = true;
        driver.Rerender();
        driver.Press(Key.Q);

        await Assert.That(typed).IsEqualTo("q");
        await Assert.That(ranWhileEditable).IsEqualTo(0);
        await Assert.That(ran).IsEquivalentTo(["shortcut"]);
    }

    [Test]
    public async Task Cut_and_paste_go_through_the_hosts_clipboard()
    {
        var text = new ObservableText("hello");
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(text: text, id: "field", width: 200)
        );
        driver.Focus(driver.Get("field"));

        driver.Press(Key.X, ModifierKeys.Control);
        await Assert.That(driver.Clipboard).IsEqualTo("hello");
        await Assert.That(text.ToString()).IsEqualTo("");

        driver.Clipboard = "XY";
        driver.Press(Key.V, ModifierKeys.Control);
        await Assert.That(text.ToString()).IsEqualTo("XY");
    }

    [Test]
    public async Task The_hosts_text_input_follows_the_caret_as_it_types_without_starting_again_and_a_touch_on_a_field_asks_for_it_by_contact()
    {
        var text = new ObservableText();
        var other = new ObservableText();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 10))
            {
                ui.EditableText(text: text, id: "field", width: 200);
                ui.EditableText(text: other, id: "other", width: 200);
            }
        });
        driver.Focus(driver.Get("field"));
        var focused = await Assert.That(driver.TextInput).IsNotNull();

        driver.Type("abc");
        var typed = await Assert.That(driver.TextInput).IsNotNull();
        driver.Tap(driver.Get("field"));
        var tapped = await Assert.That(driver.TextInput).IsNotNull();
        driver.Tap(driver.Get("other"));

        await Assert.That(typed.Area.X).IsGreaterThan(focused.Area.X);
        await Assert.That((focused.ByContact, typed.Starts)).IsEqualTo((false, 1));
        await Assert.That((tapped.ByContact, tapped.Starts)).IsEqualTo((true, 2));
        var switched = await Assert.That(driver.TextInput).IsNotNull();
        await Assert.That(switched.ByContact).IsTrue();
    }

    [Test]
    public async Task The_caret_blinks_on_frame_time_and_is_patched_rather_than_rebuilt()
    {
        var text = new ObservableText();
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(text: text, id: "field", width: 100)
        );
        var field = driver.Get("field");
        driver.Focus(field);
        var editor = await Assert.That(field.Payload as EditorPayload).IsNotNull();

        driver.Frame(0.6f);
        await Assert.That(editor.CaretOn).IsFalse();
        await Assert.That(driver.Stats.DrawListRebuilt).IsFalse();
        await Assert.That(driver.Stats.Paints).IsEqualTo(0);

        driver.Frame(0.5f);
        await Assert.That(editor.CaretOn).IsTrue();
        await Assert.That(driver.Stats.DrawListRebuilt).IsFalse();
    }

    [Test]
    public async Task Blur_commits_an_edit_once_and_so_does_leaving_the_view()
    {
        var text = new ObservableText();
        var commits = new List<string>();
        var shown = true;
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                if (shown)
                    ui.EditableText(
                        text: text,
                        onCommit: Fields.Into(commits, text),
                        id: "field",
                        width: 100
                    );
                using (ui.Box(focusable: true, width: 20, height: 20, id: "other")) { }
            }
        });
        var field = driver.Get("field");
        driver.Focus(field);
        driver.Type("ab");

        driver.Click(driver.Get("other"));
        driver.Focus(field);
        driver.Click(driver.Get("other"));
        await Assert.That(commits).IsEquivalentTo(["ab"]);

        driver.Focus(field);
        driver.Type("c");
        shown = false;
        driver.Rerender();
        await Assert.That(commits).IsEquivalentTo(["ab", "c"]);
    }

    [Test]
    public async Task Autofocus_takes_the_focus_selecting_all_but_not_under_touch_density()
    {
        var selections = new List<TextSelection>();
        var prefilled = new ObservableText("prefilled");
        using var driver = UiDriver.Render(ui =>
            ui.EditableText(
                text: prefilled,
                autoFocus: true,
                onSelectionChange: Into(selections),
                id: "field",
                width: 200
            )
        );
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("field"));
        await Assert.That(selections[^1]).IsEqualTo(new TextSelection(0, 9));

        using var touch = UiDriver.Render(
            ui => ui.EditableText(text: prefilled, autoFocus: true, id: "field", width: 200),
            density: Theming.Density.Touch
        );
        await Assert.That(touch.Focused).IsNull();
    }

    [Test]
    public async Task The_field_wants_its_texts_width_and_one_caret_width()
    {
        var text = new ObservableText("hello");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.Text("hello", id: "text");
                ui.EditableText(text: text, id: "field");
            }
        });

        await Assert
            .That(driver.Get("field").Bounds.Width)
            .IsEqualTo(driver.Get("text").Bounds.Width + 1f);
    }

    [Test]
    public async Task A_masked_field_maps_a_click_through_its_dots()
    {
        var selections = new List<TextSelection>();
        var text = new ObservableText("a\U0001F600b");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
                ui.EditableText(
                    text: text,
                    masked: true,
                    onSelectionChange: Into(selections),
                    id: "field"
                );
        });
        var field = driver.Get("field");

        driver.Click(field, new Vector2(field.ViewBounds.Width - 1f, field.ViewBounds.Height / 2f));

        await Assert.That(selections[^1]).IsEqualTo(new TextSelection(4, 4));
    }
}
