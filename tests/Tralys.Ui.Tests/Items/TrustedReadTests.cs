using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class TrustedReadTests
{
    static readonly string[] Names =
    [
        "alpha",
        "bravo",
        "charlie",
        "delta",
        "echo",
        "foxtrot",
        "golf",
    ];

    [Test]
    public async Task Lists_and_a_table_stay_whole_when_their_items_source_throws_at_any_read()
    {
        var words = new ThrowingItems<string>(Names);
        var members = new ThrowingItems<Member>(Team.Five());
        using var driver = UiDriver.Render(
            ui =>
            {
                ui.ListBox(
                    items: words,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    width: 200,
                    height: 80
                );
                ui.MultiSelect(
                    items: words,
                    itemKey: Words.ByText,
                    itemText: Words.Text,
                    width: 200
                );
                ui.Table(items: members, itemKey: Team.ByName, columns: Team.Columns(), width: 380);
            },
            new Size(400, 400)
        );

        await Assert.That(words.Reads).IsGreaterThan(0);
        await Assert.That(members.Reads).IsGreaterThan(0);
    }
}

/// <summary>A source whose every read is a call of user code the fault sweep can throw in place of, as an app's own
/// source may throw: the framework trusts these reads, so the throw goes unclaimed.</summary>
internal sealed class ThrowingItems<T>(T[] items) : IItemsSource<T>
    where T : class
{
    public int Reads;

    public int Count => Read(items.Length);

    public object? this[int index] => Read(items[index]);

    public int IndexOf(object? item) => Read(Array.IndexOf(items, item));

    public T ItemAt(int index) => Read(items[index]);

    public void AddListener(IItemsSourceListener listener) { }

    public void RemoveListener(IItemsSourceListener listener) { }

    TValue Read<TValue>(TValue value)
    {
        Reads++;
        UserCode.Count();
        return value;
    }
}
