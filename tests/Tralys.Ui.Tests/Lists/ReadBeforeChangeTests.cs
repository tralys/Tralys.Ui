using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using static Tralys.Ui.Tests.Rows;

namespace Tralys.Ui.Tests;

public sealed class ReadBeforeChangeTests
{
    static readonly IItemsSource<string> Letters = ItemsSource.From(new[] { "a", "b", "c", "d" });

    [Test]
    public async Task A_key_that_throws_partway_through_selecting_all_or_a_range_leaves_the_selection_as_it_was()
    {
        var set = new SelectionSet();
        set.Apply(new SelectionChange(SelectionAction.Replace, "b", "b"), Letters, Words.ByText);
        var version = set.Version;

        await Assert
            .That(() =>
                set.Apply(
                    new SelectionChange(SelectionAction.All, default, default),
                    Letters,
                    ThrowingAt(3)
                )
            )
            .Throws<InvalidOperationException>();
        await Assert
            .That(() =>
                set.Apply(
                    new SelectionChange(SelectionAction.Range, "c", "a"),
                    Letters,
                    ThrowingAt(5)
                )
            )
            .Throws<InvalidOperationException>();

        await Assert.That(set.Single).IsEqualTo((UiKey)"b");
        await Assert.That(set.Version).IsEqualTo(version);
    }

    [Test]
    public async Task An_item_key_that_throws_as_a_group_changes_leaves_its_rows_as_they_were()
    {
        var faults = new List<Exception>();
        var people = new ObservableList<string> { "a1", "a2" };
        var groups = ItemsSource.From(new[] { new Crew("one", people), new Crew("two", "b1") });
        var keys = KeyOf<string>.Of(static word =>
            word == "boom" ? throw new InvalidOperationException("key") : word
        );
        using var driver = UiDriver.Render(
            ui =>
                ui.GroupedList(
                    groups: groups,
                    groupKey: Crew.ByName,
                    groupItems: Crew.Members,
                    groupText: Crew.Named,
                    itemKey: keys,
                    itemText: Words.Text,
                    width: 200
                ),
            new Size(400, 400),
            onFault: faults.Add
        );

        await Assert.That(() => people.Add("boom")).Throws<InvalidOperationException>();
        driver.View.Size = new Size(400, 380);
        driver.Settle();
        var kept = string.Join(" ", Shown(driver));
        people.Remove("boom");
        driver.Settle();

        await Assert.That(faults).IsNotEmpty();
        await Assert.That(kept).IsEqualTo("one a1 a2 two b1");
        await Assert.That(string.Join(" ", Shown(driver))).IsEqualTo("one a1 a2 two b1");
    }

    static KeyOf<string> ThrowingAt(int read)
    {
        var reads = 0;
        return KeyOf<string>.Of(word =>
            ++reads == read ? throw new InvalidOperationException("key") : word
        );
    }
}
