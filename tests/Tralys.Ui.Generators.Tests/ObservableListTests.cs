using Tralys.Ui.Mvvm;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class ObservableListTests
{
    [Test]
    public async Task Syncing_into_a_new_order_moves_only_the_rows_out_of_place()
    {
        var list = new ObservableList<string> { "a", "b", "c", "d", "e", "f" };
        var kinds = new List<ListChangeKind>();
        using var subscription = list.Subscribe(
            Handler<ListChange<string>>.Of((ref change) => kinds.Add(change.Kind))
        );

        list.Sync(["b", "a", "c", "e", "d", "f"], static s => s);

        await Assert
            .That(list)
            .IsEquivalentTo(["b", "a", "c", "e", "d", "f"], CollectionOrdering.Matching);
        await Assert.That(kinds).IsEquivalentTo([ListChangeKind.Move, ListChangeKind.Move]);
    }

    [Test]
    public async Task Syncing_with_removals_insertions_and_moves_at_once_lands_on_the_desired_order()
    {
        var list = new ObservableList<string> { "a", "b", "c", "d", "e" };
        var kinds = new List<ListChangeKind>();
        using var subscription = list.Subscribe(
            Handler<ListChange<string>>.Of((ref change) => kinds.Add(change.Kind))
        );

        list.Sync(["x", "c", "a", "e", "y"], static s => s);

        await Assert
            .That(list)
            .IsEquivalentTo(["x", "c", "a", "e", "y"], CollectionOrdering.Matching);
        await Assert.That(kinds).DoesNotContain(ListChangeKind.Reset);
    }

    [Test]
    public async Task Syncing_into_a_reversed_order_keeps_and_updates_the_original_items()
    {
        Box a = new("a", 0),
            b = new("b", 0),
            c = new("c", 0),
            d = new("d", 0);
        var list = new ObservableList<Box> { a, b, c, d };
        var intact = true;

        list.Sync(
            [new("d", 4), new("c", 3), new("b", 2), new("a", 1)],
            static box => box.Key,
            (kept, desired) =>
            {
                intact &= list.All(static box => box is not null);
                kept.Value = desired.Value;
            }
        );

        await Assert
            .That(list)
            .IsEquivalentTo([d, c, b, a], CollectionOrdering.Matching)
            .Using(EqualityComparer<Box>.Default);
        await Assert
            .That(list.Select(static box => box.Value))
            .IsEquivalentTo([4, 3, 2, 1], CollectionOrdering.Matching);
        await Assert.That(intact).IsTrue();
    }

    [Test]
    public async Task A_row_rechecked_alone_keeps_the_filter_hearing_what_other_rows_read()
    {
        var gate = new Gate { OwnedOnly = true };
        var a = new Flag { On = true };
        var b = new Flag { On = true };
        var flags = new ObservableList<Flag> { a, b };
        using var rows = flags
            .ToView()
            .Filter(
                Query<Flag, bool>.Of(flag =>
                    !(gate.OwnedOnly && !flag.On) && gate.Query.Length == 0
                )
            );

        b.On = false;
        gate.Query = "zzz";

        await Assert.That(rows.IsShown(a)).IsFalse();
    }

    [Test]
    public async Task A_row_whose_filter_read_another_item_is_checked_again_as_that_item_changes()
    {
        var parent = new Flag();
        var child = new Flag { On = true };
        var flags = new ObservableList<Flag> { parent, child };
        using var rows = flags
            .ToView()
            .Filter(
                Query<Flag, bool>.Of(flag =>
                    ReferenceEquals(flag, parent) || (parent.On && flag.On)
                )
            );

        parent.On = true;
        var expanded = rows.IsShown(child);
        child.On = false;
        child.On = true;
        parent.On = false;

        await Assert.That((expanded, rows.IsShown(child))).IsEqualTo((true, false));
    }

    [Test]
    public async Task A_filter_reading_its_own_list_follows_an_insert()
    {
        var first = new Flag();
        var flags = new ObservableList<Flag> { first };
        using var rows = flags
            .ToView()
            .Filter(Query<Flag, bool>.Of(flag => flags.IndexOf(flag) % 2 == 0));

        var added = new Flag();
        flags.Insert(0, added);

        await Assert.That((rows.IsShown(added), rows.IsShown(first))).IsEqualTo((true, false));
    }

    [Test]
    public async Task A_handler_throwing_with_no_sink_at_an_insert_leaves_a_filter_reading_its_list_rechecked()
    {
        var first = new Flag();
        var flags = new ObservableList<Flag> { first };
        var rows = flags
            .ToView()
            .Filter(Query<Flag, bool>.Of(flag => flags.IndexOf(flag) % 2 == 0));
        rows.Changed += static (_, in _) => throw new InvalidOperationException();

        await Assert.That(() => flags.Insert(0, new Flag())).Throws<InvalidOperationException>();
        await Assert.That(rows.IsShown(first)).IsFalse();
    }

    [Test]
    public async Task A_filter_throwing_partway_with_no_sink_shows_and_hides_no_row()
    {
        var gate = new Gate();
        var first = new Flag();
        var second = new Flag();
        var flags = new ObservableList<Flag> { first, second };
        using var rows = flags
            .ToView()
            .Filter(
                Query<Flag, bool>.Of(flag =>
                    gate.Query.Length == 0
                    || (
                        ReferenceEquals(flag, second)
                            ? throw new InvalidOperationException()
                            : false
                    )
                )
            );

        await Assert.That(() => gate.Query = "zzz").Throws<InvalidOperationException>();
        await Assert.That(rows.IsShown(first)).IsTrue();
    }

    [Test]
    public async Task A_filter_throwing_with_no_sink_at_an_insert_hides_that_row_and_keeps_every_row()
    {
        var items = new ObservableList<string> { "a" };
        using var view = items
            .ToView(Query<string, Row>.Of(static item => new Row(item)))
            .Filter(
                Query<string, bool>.Of(static item =>
                    item == "x" ? throw new InvalidOperationException() : true
                )
            );

        await Assert
            .That(() => items.InsertRange(0, ["x", "y"]))
            .Throws<InvalidOperationException>();
        await Assert
            .That((view.Rows.Count, view.ShownCount, view.IsShown(0), view.IsShown(1)))
            .IsEqualTo((3, 2, false, true));
    }

    [Test]
    public async Task A_filter_set_that_throws_with_no_sink_leaves_the_last_one_filtering()
    {
        var items = new ObservableList<string> { "a", "b" };
        using var view = items.ToView().Filter(Query<string, bool>.Of(static item => item == "a"));

        await Assert
            .That(() =>
                view.Filter(
                    Query<string, bool>.Of(static _ => throw new InvalidOperationException())
                )
            )
            .Throws<InvalidOperationException>();
        items.Add("a");

        await Assert.That((view.IsShown(1), view.IsShown(2))).IsEqualTo((false, true));
    }

    [Test]
    public async Task An_observer_of_the_rows_throwing_with_no_sink_leaves_them_in_step_and_disposed()
    {
        var items = new ObservableList<string> { "a", "b" };
        using var view = items.ToView(Query<string, Row>.Of(static item => new Row(item)));
        var (a, b) = (view.Rows[0], view.Rows[1]);
        var heard = 0;
        view.Changed += (_, in _) => heard++;
        using (Observation.Track(new ThrowingObserver()))
            _ = view.Rows.Count;

        await Assert.That(() => items.RemoveAt(0)).Throws<InvalidOperationException>();
        await Assert.That(() => items.ReplaceAll(["c"])).Throws<InvalidOperationException>();

        await Assert.That((a.Disposed, b.Disposed, heard)).IsEqualTo((true, true, 2));
        await Assert
            .That(view.Rows.Select(static row => row.Item))
            .IsEquivalentTo(["c"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Disposing_a_view_whose_handler_and_first_row_throw_with_no_sink_disposes_every_row()
    {
        var items = new ObservableList<string> { "!", "b" };
        var view = items.ToView(Query<string, Row>.Of(static item => new Row(item)));
        var b = view.Rows[1];
        view.Changed += static (_, in _) => throw new InvalidOperationException();

        await Assert.That(view.Dispose).Throws<InvalidOperationException>();
        await Assert.That(b.Disposed).IsTrue();
    }

    [Test]
    public async Task A_disposed_subscription_hears_no_later_change_and_the_others_still_do()
    {
        var list = new ObservableList<string>();
        var heard = new List<string>();
        var first = list.Subscribe(
            Handler<ListChange<string>>.Of(heard, static (h, ref _) => h.Add("first"))
        );
        using var second = list.Subscribe(
            Handler<ListChange<string>>.Of(heard, static (h, ref _) => h.Add("second"))
        );

        first.Dispose();
        list.Add("a");

        await Assert.That(heard).IsEquivalentTo(["second"]);
    }

    [Test]
    public async Task Replacing_every_item_raises_one_reset_carrying_the_old_and_the_new()
    {
        var list = new ObservableList<string> { "a", "b" };
        var heard = new List<(ListChangeKind Kind, string Old, string New)>();
        using var subscription = list.Subscribe(
            Handler<ListChange<string>>.Of(
                (ref change) =>
                    heard.Add(
                        (
                            change.Kind,
                            string.Join(",", change.OldItems.ToArray()),
                            string.Join(",", change.NewItems.ToArray())
                        )
                    )
            )
        );

        list.ReplaceAll(["c", "d", "e"]);

        await Assert.That(heard).IsEquivalentTo([(ListChangeKind.Reset, "a,b", "c,d,e")]);
    }

    [Test]
    public async Task Replacing_every_item_keeps_the_rows_of_the_items_that_stay()
    {
        var items = new ObservableList<string> { "a", "b" };
        using var view = items.ToView(Query<string, Row>.Of(static item => new Row(item)));
        var (a, b) = (view.Rows[0], view.Rows[1]);

        items.ReplaceAll(["c", "a"]);

        await Assert
            .That(view.Rows.Select(static row => row.Item))
            .IsEquivalentTo(["c", "a"], CollectionOrdering.Matching);
        await Assert
            .That((ReferenceEquals(view.Rows[1], a), a.Disposed, b.Disposed))
            .IsEqualTo((true, false, true));
    }

    [Test]
    public async Task Replacing_every_item_keeps_a_row_for_each_repeat_of_an_item_that_stays()
    {
        var items = new ObservableList<string> { "a", "a" };
        using var view = items.ToView(Query<string, Row>.Of(static item => new Row(item)));
        var (first, second) = (view.Rows[0], view.Rows[1]);

        items.ReplaceAll(["a", "a", "a"]);

        await Assert
            .That((ReferenceEquals(view.Rows[0], first), ReferenceEquals(view.Rows[1], second)))
            .IsEqualTo((true, true));
    }

    [Test]
    public async Task An_observer_changing_a_list_while_it_raises_throws()
    {
        var list = new ObservableList<string>();
        var meddler = new Meddling(list);
        using (Observation.Track(meddler))
            _ = list.Count;

        await Assert.That(() => list.Add("first")).Throws<InvalidOperationException>();
    }

    sealed partial class Flag : ObservableObject
    {
        [ObservableProperty]
        public partial bool On { get; set; }
    }

    sealed class Row(string item) : IDisposable
    {
        public string Item => item;

        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
            if (item == "!")
                throw new InvalidOperationException();
        }
    }

    sealed class Box(string key, int value)
    {
        public string Key => key;

        public int Value { get; set; } = value;
    }

    sealed partial class Gate : ObservableObject
    {
        [ObservableProperty]
        public partial bool OwnedOnly { get; set; }

        [ObservableProperty]
        public partial string Query { get; set; } = "";
    }

    sealed class Meddling(ObservableList<string> list) : IChangeObserver
    {
        Dependencies _dependencies;

        public ref Dependencies Dependencies => ref _dependencies;

        public void OnChanged(object source, int property) => list.Clear();
    }
}
