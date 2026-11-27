namespace Tralys.Ui.Docking.Tests;

public sealed class DockManagerTests
{
    private static DockElement Element(string id) => new(id, id);

    private static (DockManager m, DockElement e) DockedManager(
        string id,
        DockPosition pos = DockPosition.Left
    )
    {
        var m = DockView.NewManager(id);
        var e = m.Element(id);
        m.Dock(e, pos);
        return (m, e);
    }

    [Test]
    public async Task NewManager_HasFiveEmptyRootRegions()
    {
        var m = new DockManager();

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("-");
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("-");
        await Assert.That(m.Elements.Count).IsEqualTo(0);
        await Assert.That(m.FloatingWindows.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Dock_PlacesElement_SetsStateAndPosition()
    {
        var (m, e) = DockedManager("a", DockPosition.Left);

        await Assert.That(e.State).IsEqualTo(DockState.Docked);
        await Assert.That(e.Position).IsEqualTo(DockPosition.Left);
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task Register_DuplicateId_Throws()
    {
        var m = new DockManager();
        m.Register(Element("dup"));

        await Assert.That(() => m.Register(Element("dup"))).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ReorderingATab_RaisesLayoutChanged()
    {
        var m = DockView.Docked(("a", DockPosition.Left), ("b", DockPosition.Left));
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        m.MoveTab(m.Element("b"), 0);

        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task Unregister_RemovesFromGroupAndRegistry()
    {
        var (m, e) = DockedManager("a", DockPosition.Right);

        var removed = m.Unregister(e);

        await Assert.That(removed).IsTrue();
        await Assert.That(m.Elements.Count).IsEqualTo(0);
        await Assert.That(m.Shape(DockPosition.Right)).IsEqualTo("-");
        await Assert.That(e.State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task DockRelativeTo_Center_TabsIntoSameGroup()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);
        var b = Element("b");
        m.Register(b);

        m.DockRelativeTo(b, a, DockDirection.Center);

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a b*]");
    }

    [Test]
    public async Task DockRelativeTo_Right_CreatesHorizontalSplit_ExistingFirst_NewSecond()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);
        var b = Element("b");
        m.Register(b);

        m.DockRelativeTo(b, a, DockDirection.Right);

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("H([a*] [b*])");
    }

    [Test]
    public async Task DockRelativeTo_Bottom_CreatesVerticalSplit()
    {
        var (m, a) = DockedManager("a", DockPosition.Center);
        var b = Element("b");
        m.Register(b);

        m.DockRelativeTo(b, a, DockDirection.Bottom);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("V([a*] [b*])");
    }

    [Test]
    public async Task Float_MovesElementIntoFloatingWindow()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);

        var fw = m.Float(a, 10, 20, 300, 200);

        await Assert.That(m.FloatingWindows.Count).IsEqualTo(1);
        await Assert.That(a.State).IsEqualTo(DockState.Floating);
        await Assert.That(a.Position).IsEqualTo(DockPosition.Floating);
        await Assert.That(m.WindowOf(a)).IsSameReferenceAs(fw);
        await Assert.That(fw.Shape()).IsEqualTo("[a*]");
        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("-");
    }

    [Test]
    public async Task FloatingWindow_BoundsChanged_FiresOnlyOnRealChanges()
    {
        var (m, a) = DockedManager("a");
        var window = m.Float(a, x: 10, y: 20, width: 300, height: 200);
        var changes = 0;
        window.BoundsChanged += (_, _) => changes++;

        window.X = 10;
        window.Y = 20;
        window.Width = 300;
        window.Height = 200;

        await Assert.That(changes).IsEqualTo(0);

        window.X = 11;
        window.Y = 21;
        window.Width = 301;
        window.Height = 201;

        await Assert.That(changes).IsEqualTo(4);
    }

    [Test]
    public async Task ClosingOneSideOfSplit_CollapsesSynchronously()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);
        var b = Element("b");
        m.Register(b);
        m.DockRelativeTo(b, a, DockDirection.Right); // LeftGroup → [a | b]

        m.Hide(b);

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task ClosingDeepestPaneInNestedSplit_CollapsesOnlyThatLevel()
    {
        var (m, a) = DockedManager("a", DockPosition.Center);
        var b = Element("b");
        var c = Element("c");
        m.Register(b);
        m.Register(c);
        m.DockRelativeTo(b, a, DockDirection.Right); // [a | b]
        m.DockRelativeTo(c, b, DockDirection.Bottom); // [a | (b / c)]

        m.Close(c);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a*] [b*])");
    }

    [Test]
    public async Task ClosingLeafInThreeLevelNestedSplit_CollapsesAllRedundantWrappers()
    {
        var (m, a) = DockedManager("a", DockPosition.Center);
        var b = Element("b");
        var c = Element("c");
        var d = Element("d");
        m.Register(b);
        m.Register(c);
        m.Register(d);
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
    public async Task ResetLayout_EmptiesRegions_KeepsElementsRegistered()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);

        m.ResetLayout();

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("-");
        await Assert.That(a.State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.Elements.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ResetLayout_DocksTheOpenDocumentsBackInTheCentre_StillActive_LeavingAClosedOneClosed()
    {
        var m = new DockManager();
        var docked = new DockElement("docked", "docked", DockType.Document);
        var floating = new DockElement("floating", "floating", DockType.Document);
        var closed = new DockElement("closed", "closed", DockType.Document);
        m.Register(docked);
        m.Register(floating);
        m.Register(closed);
        m.Dock(docked, DockPosition.Right);
        m.Float(floating);
        m.Dock(closed, DockPosition.Center);
        m.Close(closed);
        m.Activate(docked);

        m.ResetLayout();

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("[docked* floating]");
        await Assert.That(m.ActiveElement).IsSameReferenceAs(docked);
        await Assert.That(closed.State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task RegisteringAndUnregistering_ReportEachChangeOnElements()
    {
        var m = new DockManager();
        var a = Element("a");
        var changes = new List<string>();
        using var subscription = m.Elements.Subscribe(
            (_, in e) =>
                changes.Add($"{e.Kind} {(e.NewItems.IsEmpty ? e.OldItems : e.NewItems)[0].Id}")
        );

        m.Register(a);
        m.Unregister(a);

        await Assert.That(changes).IsEquivalentTo(["Add a", "Remove a"]);
    }

    [Test]
    public async Task Dock_RootIsSplit_RoutesToActiveLeaf()
    {
        var m = new DockManager();
        var a = Element("a");
        var b = Element("b");
        var c = Element("c");
        m.Register(a);
        m.Register(b);
        m.Register(c);

        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(b, a, DockDirection.Right); // splits Center: [a | b]

        m.Activate(b);

        m.Dock(c, DockPosition.Center);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a*] [b c*])");
    }

    [Test]
    public async Task Dock_RootIsSplit_NoActiveElement_RoutesToFirstLeaf()
    {
        var m = new DockManager();
        var a = Element("a");
        var b = Element("b");
        var c = Element("c");
        m.Register(a);
        m.Register(b);
        m.Register(c);

        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(b, a, DockDirection.Right);

        m.Dock(c, DockPosition.Center);

        await Assert.That(m.ActiveElement).IsNull();
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a c*] [b*])");
    }

    [Test]
    public async Task DockingIntoASplitRoot_LandsInALeaf()
    {
        var (m, a) = DockedManager("a", DockPosition.Center);
        var b = Element("b");
        var c = Element("c");
        var d = Element("d");
        m.Register(b);
        m.Register(c);
        m.Register(d);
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
        var (m, a) = DockedManager("a");
        var window = m.Float(a);
        window.RequestClose();
        m.Dock(a, DockPosition.Right);

        window.RequestClose();

        await Assert.That(m.Shape(DockPosition.Right)).IsEqualTo("[a*]");
    }

    [Test]
    public async Task MovingAnElement_NeverReportsItHidden()
    {
        var (m, a) = DockedManager("a");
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
    public async Task UnregisteringTheActiveElement_ActivatesItsNeighbour()
    {
        var m = DockView.Docked(("a", DockPosition.Center), ("b", DockPosition.Center));
        var a = m.Element("a");
        m.Activate(a);

        m.Unregister(a);

        await Assert.That(m.ActiveElement).IsSameReferenceAs(m.GetElement("b"));
    }

    [Test]
    public async Task A_tab_docked_into_a_floating_window_reads_floating()
    {
        var (m, a) = DockedManager("a", DockPosition.Left);
        var b = Element("b");
        m.Register(b);
        var window = m.Float(a);
        var changes = 0;
        b.PropertyChanged += (_, e) =>
            changes += e.PropertyName == nameof(DockElement.State) ? 1 : 0;

        m.DockInto(b, window);

        await Assert.That(b.State).IsEqualTo(DockState.Floating);
        await Assert.That(changes).IsEqualTo(1);
    }
}
