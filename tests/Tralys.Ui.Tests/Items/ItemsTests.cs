using Tralys.Ui.Mvvm;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class ItemsTests
{
    [Test]
    public async Task AListenerSwappedForAnotherAsItIsTold_LeavesTheRestToldOnce_AndTheNewcomerFromTheNextChange()
    {
        var list = new ObservableList<string>();
        var items = ItemsSource.From(list);
        var newcomer = new Listener(null);
        var leaving = new Listener(newcomer);
        var staying = new Listener(null);
        items.AddListener(leaving);
        items.AddListener(staying);

        list.Add("first");
        list.Add("second");

        await Assert.That(leaving.Told).IsEqualTo(1);
        await Assert.That(staying.Told).IsEqualTo(2);
        await Assert.That(newcomer.Told).IsEqualTo(1);
    }

    [Test]
    public async Task ATrackedSource_HearsOfAChange_BeforeASubscriberThatThrows()
    {
        var list = new ObservableList<string>();
        using var throwing = list.Subscribe(
            Handler<ListChange<string>>.Of(static (ref _) => throw new InvalidOperationException())
        );
        var items = ItemsSource.From(list);
        var counter = new Listener(null);
        items.AddListener(counter);

        await Assert.That(() => list.Add("first")).Throws<InvalidOperationException>();
        await Assert.That(counter.Told).IsEqualTo(1);
        await Assert.That(items.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AFaultInjectedInAChange_LandsInASubscriber_NeverInAViewOfTheList()
    {
        var list = new ObservableList<string>();
        using var view = list.ToView();
        using var subscriber = list.Subscribe(
            Handler<ListChange<string>>.Of(static (ref _) => { })
        );

        var faulted = Injection.FaultsFirstCall(() => list.Add("first"));

        await Assert.That(faulted).IsTrue();
        await Assert.That(view.ShownCount).IsEqualTo(1);
    }

    sealed class Listener(Listener? successor) : IItemsSourceListener
    {
        Listener? _successor = successor;

        public int Told { get; private set; }

        public void OnItemsChanged(IItemsSource source, in ItemsChange change)
        {
            Told++;
            if (_successor is not { } next)
                return;

            _successor = null;
            source.RemoveListener(this);
            source.AddListener(next);
        }
    }

    [Test]
    public async Task An_observable_list_seen_through_a_wider_element_type_is_heard_changing()
    {
        var dogs = new ObservableList<Dog>();
        var animals = ItemsSource.From<IAnimal>(dogs);
        var heard = new Recorder();
        animals.AddListener(heard);

        dogs.Add(new Dog());

        await Assert
            .That(heard.Changes)
            .IsEquivalentTo([(ItemsChangeKind.Add, 0)], CollectionOrdering.Matching);
    }

    interface IAnimal;

    sealed class Dog : IAnimal;

    [Test]
    public async Task An_observable_list_of_values_is_heard_changing()
    {
        var values = new ObservableList<int>();
        var items = ItemsSource.FromValues(values);
        var heard = new Recorder();
        items.AddListener(heard);

        values.Add(7);

        await Assert
            .That(heard.Changes)
            .IsEquivalentTo([(ItemsChangeKind.Add, 0)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AListenerChangingItsSourceWhileToldOfAChange_Throws()
    {
        var list = new ObservableList<string>();
        var items = ItemsSource.From(list);
        items.AddListener(new Meddler(() => list.Add("meddled")));

        await Assert.That(() => list.Add("first")).Throws<InvalidOperationException>();
    }

    sealed class Meddler(Action meddle) : IItemsSourceListener
    {
        Action? _meddle = meddle;

        public void OnItemsChanged(IItemsSource source, in ItemsChange change)
        {
            var meddle = _meddle;
            _meddle = null;
            meddle?.Invoke();
        }
    }

    [Test]
    public async Task A_row_whose_match_flips_enters_and_leaves_the_matching_source_at_its_place()
    {
        var flags = new ObservableList<Flag>();
        foreach (var on in (bool[])[true, false, true, true, false, true])
            flags.Add(new Flag { On = on });
        using var rows = flags.ToView().Filter(Query<Flag, bool>.Of(static flag => flag.On));
        var shown = ItemsSource.Matching<Flag>(rows);
        var heard = new Recorder();
        shown.AddListener(heard);

        flags[1].On = true;
        flags[3].On = false;

        await Assert
            .That(Shown(shown))
            .IsEquivalentTo([flags[0], flags[1], flags[2], flags[5]], CollectionOrdering.Matching);
        await Assert
            .That(heard.Changes)
            .IsEquivalentTo(
                [(ItemsChangeKind.Add, 1), (ItemsChangeKind.Remove, 3)],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task A_disposed_view_reads_empty_to_its_matching_source_whatever_its_items_do_after()
    {
        var flags = new ObservableList<Flag>();
        foreach (var on in (bool[])[true, true])
            flags.Add(new Flag { On = on });
        var rows = flags.ToView().Filter(Query<Flag, bool>.Of(static flag => flag.On));
        var shown = ItemsSource.Matching<Flag>(rows);

        rows.Dispose();
        flags.Clear();

        await Assert.That(shown.Count).IsEqualTo(0);
    }

    [Test]
    public async Task A_filtered_view_shows_the_matching_rows_after_inserts_removes_moves_and_replaces()
    {
        var flags = new ObservableList<Flag>();
        foreach (var on in (bool[])[true, false, true, false, true])
            flags.Add(new Flag { On = on });
        using var rows = flags.ToView().Filter(Query<Flag, bool>.Of(static flag => flag.On));
        var shown = ItemsSource.Matching<Flag>(rows);
        var wrong = new List<string>();
        void Check(string step)
        {
            if (!Shown(shown).SequenceEqual(flags.Where(static flag => flag.On)))
                wrong.Add(step);
        }

        flags.Insert(1, new Flag { On = true });
        Check("insert");
        flags.InsertRange(3, [new Flag { On = false }, new Flag { On = true }]);
        Check("insert range");
        flags.RemoveAt(0);
        Check("remove");
        flags.Move(5, 1);
        Check("move a hidden row");
        flags.Move(4, 0);
        Check("move a shown row");
        flags[2] = new Flag { On = true };
        Check("replace");
        flags.RemoveRange(3, 2);
        Check("remove range");

        await Assert.That(wrong).IsEmpty();
    }

    static List<Flag> Shown(IItemsSource<Flag> source)
    {
        var shown = new List<Flag>();
        for (var i = 0; i < source.Count; i++)
            shown.Add(source.ItemAt(i));
        return shown;
    }

    sealed class Flag : IObservable
    {
        ObserverSet _observers;
        bool _on;

        ref ObserverSet IObservable.Observers => ref _observers;

        public bool On
        {
            get
            {
                Observation.Read(this, 0);
                return _on;
            }
            set
            {
                _on = value;
                _observers.Notify(this, 0);
            }
        }
    }

    [Test]
    public async Task A_listener_that_throws_leaves_the_whole_change_made_and_told_to_the_rest()
    {
        var rows = new RowList<string>();
        foreach (var row in (string[])["a", "b", "c", "d"])
            rows.Add(row);
        rows.Apply();
        rows.AddListener(new Thrower());
        foreach (var row in (string[])["new", "b", "x", "d", "y"])
            rows.Add(row);
        var flags = new ObservableList<Flag>();
        foreach (var on in (bool[])[true, false, true, false])
            flags.Add(new Flag { On = on });
        using var view = flags.ToView().Filter(Query<Flag, bool>.Of(static flag => flag.On));
        var shown = ItemsSource.Matching<Flag>(view);
        var thrower = new Thrower();
        shown.AddListener(thrower);
        var render = new Counter();
        using var watch = Observation.Watch(
            Query<int>.Of(shown, static s => s.Count),
            Callback<int>.Of(render, static (r, count) => r.Value = count)
        );

        await Assert.That(() => rows.Apply()).Throws<InvalidOperationException>();
        await Assert
            .That(() => view.Filter(Query<Flag, bool>.Of(static _ => true)))
            .Throws<InvalidOperationException>();
        shown.RemoveListener(thrower);

        await Assert
            .That(rows)
            .IsEquivalentTo(["new", "b", "x", "d", "y"], CollectionOrdering.Matching);
        await Assert.That(Shown(shown)).IsEquivalentTo(flags, CollectionOrdering.Matching);
        await Assert.That(render.Value).IsEqualTo(4);
    }

    sealed class Thrower : IItemsSourceListener
    {
        public void OnItemsChanged(IItemsSource source, in ItemsChange change) =>
            throw new InvalidOperationException("told");
    }

    sealed class Recorder : IItemsSourceListener
    {
        public List<(ItemsChangeKind, int)> Changes { get; } = [];

        public void OnItemsChanged(IItemsSource source, in ItemsChange change) =>
            Changes.Add(
                (
                    change.Kind,
                    change.Kind == ItemsChangeKind.Remove ? change.OldIndex : change.NewIndex
                )
            );
    }
}
