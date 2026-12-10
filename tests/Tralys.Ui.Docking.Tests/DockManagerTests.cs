using Tralys.Ui.Mvvm;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Docking.Tests;

public sealed class DockManagerTests
{
    [Test]
    public async Task Dock_PlacesElement_SetsStateAndPosition()
    {
        var m = new DockManager();
        var e = m.Add("a", DockPosition.Left);

        await Assert.That(e.State).IsEqualTo(DockState.Docked);
        await Assert.That(e.Position).IsEqualTo(DockPosition.Left);
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task Unregister_RemovesFromGroupAndRegistry()
    {
        var m = new DockManager();
        var e = m.Add("a", DockPosition.Right);

        var removed = m.Unregister(e);

        await Assert.That(removed).IsTrue();
        await Assert.That(m.Elements.Count).IsEqualTo(0);
        await Assert.That(m.Shape(DockPosition.Right)).IsEqualTo("-");
        await Assert.That(e.State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task DockRelativeTo_Center_TabsIntoSameGroup()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);
        var b = m.Add("b");

        m.DockRelativeTo(b, a, DockDirection.Center);

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a b*]");
    }

    [Test]
    public async Task Float_MovesElementIntoFloatingWindow()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);

        var fw = m.Float(a, 10, 20, 300, 200);

        await Assert.That(m.FloatingWindows.Count).IsEqualTo(1);
        await Assert.That(a.State).IsEqualTo(DockState.Floating);
        await Assert.That(a.Position).IsEqualTo(DockPosition.Floating);
        await Assert.That(m.WindowOf(a)).IsSameReferenceAs(fw);
        await Assert.That(fw.Shape()).IsEqualTo("[a*]");
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("-");
    }

    [Test]
    public async Task ClosingLeafInThreeLevelNestedSplit_CollapsesAllRedundantWrappers()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Center);
        var b = m.Add("b");
        var c = m.Add("c");
        var d = m.Add("d");
        m.DockRelativeTo(b, a, DockDirection.Right); // [a | b]
        m.DockRelativeTo(c, b, DockDirection.Bottom); // [a | (b / c)]
        m.DockRelativeTo(d, c, DockDirection.Right); // [a | (b / (c | d))]

        m.Close(d);
        var afterD = m.Shape(DockPosition.Center);
        m.Close(c);

        await Assert.That(afterD).IsEqualTo("H([a*] V([b*] [c*]))");
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a*] [b*])");
    }

    [Test]
    public async Task Showing_a_hidden_element_docks_it_where_it_last_sat_else_its_sources_region_else_by_its_type()
    {
        var manager = new DockManager();
        var tool = manager.Add("tool");
        var document = manager.Add("doc", type: DockType.Document);
        var moved = manager.Add("moved");
        var sourced = manager.Add(new RecordingSource("src", DockPosition.Bottom));
        manager.Dock(moved, DockPosition.Top);
        manager.Hide(moved);
        manager.Activate(tool);

        manager.Show(tool);
        manager.Show(document);
        manager.Show(sourced);
        manager.Show(moved);

        await Assert.That(tool.Position).IsEqualTo(DockPosition.Right);
        await Assert.That(document.Position).IsEqualTo(DockPosition.Center);
        await Assert.That(sourced.Position).IsEqualTo(DockPosition.Bottom);
        await Assert.That(moved.Position).IsEqualTo(DockPosition.Top);
        await Assert.That(manager.ActiveElement).IsSameReferenceAs(moved);
    }

    [Test]
    public async Task Moving_a_tab_past_either_end_clamps_and_moving_it_onto_its_own_slot_reports_nothing()
    {
        var manager = DockView.Docked(
            ("a", DockPosition.Left),
            ("b", DockPosition.Left),
            ("c", DockPosition.Left)
        );
        var a = manager.Element("a");
        var changes = 0;
        manager.LayoutChanged += (_, _) => changes++;

        manager.MoveTab(a, 99);
        var last = manager.ElementsAt(DockPosition.Left)[^1];
        manager.MoveTab(a, 2);
        var unchanged = changes;
        manager.MoveTab(a, -5);

        await Assert.That(last).IsSameReferenceAs(a);
        await Assert.That(unchanged).IsEqualTo(1);
        await Assert.That(manager.ElementsAt(DockPosition.Left)[0]).IsSameReferenceAs(a);
        await Assert.That(changes).IsEqualTo(2);
    }

    [Test]
    public async Task ResetLayout_EmptiesRegions_KeepsElementsRegistered()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);

        m.ResetLayout();

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("-");
        await Assert.That(a.State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.Elements.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ResetLayout_DocksTheOpenDocumentsBackInTheCentre_StillActive_LeavingAClosedOneClosed()
    {
        var m = new DockManager();
        var docked = m.Add("docked", DockPosition.Right, DockType.Document);
        var floating = m.Add("floating", type: DockType.Document);
        var closed = m.Add("closed", DockPosition.Center, DockType.Document);
        m.Float(floating);
        m.Close(closed);
        m.Activate(docked);

        m.ResetLayout();

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("[docked* floating]");
        await Assert.That(m.ActiveElement).IsSameReferenceAs(docked);
        await Assert.That(closed.State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task RegisteringAndUnregistering_ReportEachChangeOnElements_WhileTheElementIsRegistered()
    {
        var m = new DockManager();
        var a = new DockElement("a", "a");
        var changes = new List<(ListChangeKind Kind, string Id, bool Known)>();
        using var subscription = m.Elements.Subscribe(
            Handler<ListChange<DockElement>>.Of(
                changes,
                m,
                static (changes, m, ref e) =>
                {
                    var id = (e.NewItems.IsEmpty ? e.OldItems : e.NewItems)[0].Id;
                    changes.Add((e.Kind, id, m.GetElement(id) is not null));
                }
            )
        );

        m.Register(a);
        m.Unregister(a);

        await Assert
            .That(changes)
            .IsEquivalentTo([(ListChangeKind.Add, "a", true), (ListChangeKind.Remove, "a", true)]);
    }

    [Test]
    public async Task RegisteringAndUnregistering_ReportTheElementsManagerEachTime()
    {
        var m = new DockManager();
        var a = new DockElement("a", "a");
        var managers = new List<DockManager?>();
        a.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DockElement.Manager))
                managers.Add(a.Manager);
        };

        m.Register(a);
        m.Unregister(a);

        await Assert.That(managers).IsEquivalentTo([m, null], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Dock_RootIsSplit_RoutesToActiveLeaf()
    {
        var m = new DockManager();
        var a = m.Add("a");
        var b = m.Add("b");
        var c = m.Add("c");

        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(b, a, DockDirection.Right); // splits Center: [a | b]

        m.Activate(b);

        m.Dock(c, DockPosition.Center);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a*] [b c*])");
    }

    [Test]
    public async Task DockingIntoASplitRoot_LandsInALeaf()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Center);
        var b = m.Add("b");
        var c = m.Add("c");
        var d = m.Add("d");
        m.DockRelativeTo(b, a, DockDirection.Right);

        m.Dock(c, DockPosition.Center);
        m.DockRelativeTo(d, c, DockDirection.Bottom);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H(V([a c*] [d*]) [b*])");
    }

    [Test]
    public async Task SplittingATabOutOfItsGroup_LeavesTheTabThatTookItsPlaceShowing()
    {
        var m = DockView.Docked(
            ("a", DockPosition.Center),
            ("b", DockPosition.Center),
            ("c", DockPosition.Center),
            ("d", DockPosition.Center)
        );
        var b = m.Element("b");
        var c = m.Element("c");
        m.Activate(b);

        m.DockRelativeTo(b, c, DockDirection.Right);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a c* d] [b*])");
    }

    [Test]
    public async Task AWindowClosedAgain_LeavesATabDockedSinceWhereItIs()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);
        var window = m.Float(a);
        window.RequestClose();
        m.Dock(a, DockPosition.Right);

        window.RequestClose();

        await Assert.That(m.Shape(DockPosition.Right)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task MovingAnElement_NeverReportsItHidden()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);
        var states = new List<DockState>();
        a.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DockElement.State))
                states.Add(a.State);
        };

        m.Dock(a, DockPosition.Right);
        m.Float(a);
        m.Dock(a, DockPosition.Left);

        await Assert.That(states).DoesNotContain(DockState.Hidden);
    }

    [Test]
    public async Task A_tab_docked_into_a_floating_window_reads_floating()
    {
        var m = new DockManager();
        var a = m.Add("a", DockPosition.Left);
        var b = m.Add("b");
        var window = m.Float(a);
        var changes = 0;
        b.PropertyChanged += (_, e) =>
            changes += e.PropertyName == nameof(DockElement.State) ? 1 : 0;

        m.DockInto(b, window);

        await Assert.That(b.State).IsEqualTo(DockState.Floating);
        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task Activating_another_tab_raises_one_layout_change_and_activating_the_shown_one_none()
    {
        var m = DockView.Docked(("a", DockPosition.Left), ("b", DockPosition.Left));
        var a = m.Element("a");
        m.Activate(m.Element("b"));
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        m.Activate(a);
        m.Activate(a);

        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task With_no_sink_a_throwing_handler_leaves_the_operations_later_events_raised_then_throws()
    {
        var m = new DockManager();
        var a = m.Add("a");
        a.PropertyChanged += (_, _) => throw new InvalidOperationException("The handler failed.");
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        await Assert.That(() => m.Dock(a, DockPosition.Left)).Throws<InvalidOperationException>();
        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task With_no_sink_an_observer_throwing_mid_operation_leaves_the_dock_whole_then_throws()
    {
        var m = new DockManager();
        var a = m.Add("a");
        using (Observation.Track(new ThrowingObserver()))
            _ = m.Layout;

        await Assert.That(() => m.Dock(a, DockPosition.Left)).Throws<InvalidOperationException>();
        await Assert.That(a.State).IsEqualTo(DockState.Docked);
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task With_no_sink_an_elements_subscriber_throwing_leaves_each_registration_whole_then_throws()
    {
        var m = new DockManager();
        var a = m.Add("a");
        using var failing = m.Elements.Subscribe(
            Handler<ListChange<DockElement>>.Of(
                static (ref _) => throw new InvalidOperationException("The subscriber failed.")
            )
        );

        await Assert.That(() => m.Unregister(a)).Throws<InvalidOperationException>();
        var unregistered = (a.Manager, a.Lifecycle);
        await Assert.That(() => m.Register(a)).Throws<InvalidOperationException>();

        await Assert.That(unregistered).IsEqualTo((null, DockLifecycle.Unregistered));
        await Assert.That(a.Manager).IsSameReferenceAs(m);
        await Assert.That(m.Elements).IsEquivalentTo([a]);
    }

    [Test]
    public async Task An_elements_subscriber_registering_is_refused_and_registers_nothing()
    {
        var m = new DockManager();
        var late = new DockElement("late", "late");
        using var registering = m.Elements.Subscribe(
            Handler<ListChange<DockElement>>.Of(
                m,
                late,
                static (m, late, ref _) => m.Register(late)
            )
        );

        await Assert.That(() => m.Add("a")).Throws<InvalidOperationException>();

        await Assert.That(late.Manager).IsNull();
        await Assert.That(m.GetElement("late")).IsNull();
        await Assert.That(m.Elements.Select(e => e.Id)).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task An_elements_subscriber_unregistering_is_refused_and_unregisters_nothing()
    {
        var m = new DockManager();
        var kept = m.Add("kept", DockPosition.Left);
        using var unregistering = m.Elements.Subscribe(
            Handler<ListChange<DockElement>>.Of(
                m,
                kept,
                static (m, kept, ref _) => m.Unregister(kept)
            )
        );

        await Assert.That(() => m.Add("a")).Throws<InvalidOperationException>();

        await Assert.That(m.GetElement("kept")).IsSameReferenceAs(kept);
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[kept*]");
        await Assert.That(m.Elements.Select(e => e.Id)).IsEquivalentTo(["kept", "a"]);
    }
}
