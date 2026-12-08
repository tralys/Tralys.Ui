using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class SearchInputTests
{
    [Test]
    public async Task A_small_touch_field_keeps_its_height_while_its_clear_button_shows()
    {
        var entry = new Entry();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(align: Align.Start))
                    ui.SearchInput(
                        text: entry.Text,
                        size: ComponentSize.Sm,
                        width: 200,
                        id: "search"
                    );
            },
            density: Density.Touch,
            context: TestIcons.Use
        );
        var empty = driver.Get("search").ViewBounds.Height;

        entry.Value = "abc";
        driver.Rerender();

        await Assert.That(driver.All<InputClear>().Count).IsEqualTo(1);
        await Assert.That(driver.Get("search").ViewBounds.Height).IsEqualTo(empty);
    }

    [Test]
    public async Task Its_clear_button_empties_it_at_once_searches_for_everything_and_keeps_the_focus_where_a_trailing_button_does_neither()
    {
        var entry = new Entry("abc");
        var log = new List<(string, string)>();
        var go = new Counter();
        using var driver = UiDriver.Render(
            ui =>
                ui.SearchInput(
                    text: entry.Text,
                    onSubmit: Fields.Into(log, "search", entry.Text),
                    onCommit: Fields.Into(log, "commit", entry.Text),
                    width: 240,
                    trailing: Slot.Of(
                        go,
                        static (ui, go) =>
                        {
                            using (
                                ui.Box(
                                    width: 24,
                                    height: 24,
                                    focusable: false,
                                    onClick: Callback.Of(go, static g => g.Value++),
                                    id: "go"
                                )
                            ) { }
                        }
                    )
                ),
            context: TestIcons.Use
        );
        driver.CaretAt(1);

        driver.Click(driver.Get("go"));
        var after = (entry.Value, log.Count, go.Value);
        driver.Click(driver.Get<InputClear>());

        await Assert.That(after).IsEqualTo(("abc", 0, 1));
        await Assert.That(entry.Reports).IsEquivalentTo([""]);
        await Assert.That(log).IsEquivalentTo([("search", ""), ("commit", "")]);
        await Assert.That(driver.Focused).IsSameReferenceAs(driver.TextOf());
    }
}
