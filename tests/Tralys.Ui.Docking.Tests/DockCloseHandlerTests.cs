using TUnit.Assertions.Enums;

namespace Tralys.Ui.Docking.Tests;

public sealed class DockCloseHandlerTests
{
    [Test]
    public async Task Close_AnElementTheHandlerHandles_GoesToItAndStaysOpen()
    {
        var (m, owner) = WithOwner();
        var scene = Docked(m, "scene", DockType.Document);

        var closed = m.Close(scene.Element);

        await Assert.That(closed).IsFalse();
        await Assert.That(owner.Requests).IsEquivalentTo(["scene"]);
        await Assert.That(scene.Element.State).IsEqualTo(DockState.Docked);
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("[scene*]");
        await Assert.That(scene.ClosedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task Close_AnElementTheHandlerLeaves_ClosesHereOnce()
    {
        var (m, owner) = WithOwner();
        var tool = Docked(m, "tool", DockType.Tool, DockPosition.Left);

        var closed = m.Close(tool.Element);

        await Assert.That(closed).IsTrue();
        await Assert.That(owner.Requests.Count).IsEqualTo(0);
        await Assert.That(tool.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.TabsOf(tool.Element)).IsNull();
        await Assert.That(tool.ClosedCalls).IsEqualTo(1);
    }

    [Test]
    public async Task Close_ANonCloseableElement_IsNotHandedOver()
    {
        var (m, owner) = WithOwner();
        var scene = Docked(m, "scene", DockType.Document);
        scene.Element.CanClose = false;

        var closed = m.Close(scene.Element);

        await Assert.That(closed).IsFalse();
        await Assert.That(owner.Requests.Count).IsEqualTo(0);
        await Assert.That(scene.Element.State).IsEqualTo(DockState.Docked);
    }

    [Test]
    public async Task CloseAll_HandsTheHandledTabsOverInOneRequest_AndClosesTheRestHere()
    {
        var (m, owner) = WithOwner();
        var first = Docked(m, "scene-1", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool);
        var second = Docked(m, "scene-2", DockType.Document);

        var closedHere = m.Close(m.ElementsAt(DockPosition.Center));

        await Assert.That(closedHere).IsTrue();
        await Assert
            .That(owner.Requests)
            .IsEquivalentTo(["scene-1,scene-2"])
            .Because("one request in tab order, so the owner can stop at the first cancel.");
        await Assert.That(tool.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(tool.ClosedCalls).IsEqualTo(1);
        await Assert
            .That(Ids(m.ElementsAt(DockPosition.Center)))
            .IsEquivalentTo(["scene-1", "scene-2"], CollectionOrdering.Matching);
        await Assert.That(first.ClosedCalls + second.ClosedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task CloseAll_WithNothingClosedHere_ReportsSo()
    {
        var (m, owner) = WithOwner();
        Docked(m, "scene-1", DockType.Document);
        Docked(m, "scene-2", DockType.Document);

        var closedHere = m.Close(m.ElementsAt(DockPosition.Center));

        await Assert.That(closedHere).IsFalse();
        await Assert.That(owner.Requests).IsEquivalentTo(["scene-1,scene-2"]);
        await Assert.That(m.ElementsAt(DockPosition.Center).Length).IsEqualTo(2);
    }

    [Test]
    public async Task Close_NamingEachElementTwice_HandsOverOrClosesEachOnce()
    {
        var (m, owner) = WithOwner();
        var scene = Docked(m, "scene", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool);

        m.Close([scene.Element, tool.Element, scene.Element, tool.Element]);

        await Assert.That(owner.Requests).IsEquivalentTo(["scene"]);
        await Assert.That(tool.ClosedCalls).IsEqualTo(1);
    }

    [Test]
    public async Task Close_WithoutAHandler_ClosesEveryElementHere()
    {
        var m = new DockManager();
        var scene = Docked(m, "scene", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool);

        var closedHere = m.Close(m.ElementsAt(DockPosition.Center));

        await Assert.That(closedHere).IsTrue();
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("-");
        await Assert.That(scene.ClosedCalls).IsEqualTo(1);
        await Assert.That(tool.ClosedCalls).IsEqualTo(1);
    }

    [Test]
    public async Task FloatingWindowClose_HandsItsHandledTabsOver_HidesTheRest_AndStaysOpen()
    {
        var (m, owner) = WithOwner();
        var scene = Docked(m, "scene", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool, DockPosition.Left);
        var window = m.Float(scene.Element);
        m.DockInto(tool.Element, window);

        window.RequestClose();

        await Assert.That(owner.Requests).IsEquivalentTo(["scene"]);
        await Assert.That(tool.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.TabsOf(tool.Element)).IsNull();
        await Assert.That(tool.ClosedCalls).IsEqualTo(0).Because("a window close hides panels.");
        await Assert.That(m.FloatingWindows.Contains(window)).IsTrue();
        await Assert.That(window.Shape()).IsEqualTo("[scene*]");
        await Assert.That(scene.ClosedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task FloatingWindowClose_ClosesOnceTheOwnerRemovesItsLastTab()
    {
        var (m, _) = WithOwner();
        var scene = Docked(m, "scene", DockType.Document);
        var window = m.Float(scene.Element);
        var removed = 0;
        m.FloatingWindowRemoved += (_, e) => removed += ReferenceEquals(e.Window, window) ? 1 : 0;

        window.RequestClose();
        await Assert.That(removed).IsEqualTo(0);

        m.Unregister(scene.Element);

        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(m.FloatingWindows.Count).IsEqualTo(0);
    }

    [Test]
    public async Task FloatingWindowClose_WithNothingHandled_HidesEveryTabAndCloses()
    {
        var (m, owner) = WithOwner();
        var tool = Docked(m, "tool", DockType.Tool, DockPosition.Left);
        var window = m.Float(tool.Element);

        window.RequestClose();

        await Assert.That(owner.Requests.Count).IsEqualTo(0);
        await Assert.That(m.FloatingWindows.Count).IsEqualTo(0);
        await Assert.That(tool.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.TabsOf(tool.Element)).IsNull();
        await Assert.That(tool.ClosedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task FloatingWindowClose_ClosesItsDocuments_DocksBackWhatCannotClose_AndHidesItsTools()
    {
        var m = new DockManager();
        var scene = Docked(m, "scene", DockType.Document);
        var pinned = Docked(m, "pinned", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool, DockPosition.Left);
        pinned.Element.CanClose = false;
        var window = m.Float(scene.Element);
        m.DockInto(pinned.Element, window);
        m.DockInto(tool.Element, window);

        window.RequestClose();

        await Assert.That(m.FloatingWindows.Count).IsEqualTo(0);
        await Assert.That(scene.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(scene.ClosedCalls).IsEqualTo(1);
        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("[pinned*]");
        await Assert.That(tool.Element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(tool.ClosedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task FloatingWindowClose_RaisesLayoutChangedOnce()
    {
        var m = new DockManager();
        var window = m.Float(Docked(m, "tool", DockType.Tool).Element);
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        window.RequestClose();

        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task Close_TheActiveTab_ActivatesItsNeighbour_ThenNothingOnceTheGroupEmpties()
    {
        var m = new DockManager();
        var first = Docked(m, "first", DockType.Tool).Element;
        var second = Docked(m, "second", DockType.Tool).Element;
        m.Activate(first);

        m.Close(first);
        await Assert.That(m.ActiveElement).IsSameReferenceAs(second);

        m.Close(second);
        await Assert.That(m.ActiveElement).IsNull();
    }

    [Test]
    public async Task Unregister_ADockedElement_RaisesLayoutChanged()
    {
        var m = new DockManager();
        var docked = Docked(m, "docked", DockType.Document);
        var hidden = Docked(m, "hidden", DockType.Tool, DockPosition.Left);
        var unplaced = m.Add("unplaced");
        m.Hide(hidden.Element);
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        m.Unregister(unplaced);
        await Assert.That(changes).IsEqualTo(0).Because("no saved layout records it.");

        m.Unregister(hidden.Element);
        await Assert
            .That(changes)
            .IsEqualTo(1)
            .Because("a saved layout records where it last sat.");

        m.Unregister(docked.Element);
        await Assert
            .That(changes)
            .IsEqualTo(2)
            .Because("a control must rebuild a region the removal emptied or collapsed.");
    }

    [Test]
    public async Task Close_KeepsWhatTheHandlerChangedWhileAnswering()
    {
        var m = new DockManager();
        var scene = Docked(m, "scene", DockType.Document);
        var tool = Docked(m, "tool", DockType.Tool, DockPosition.Left);
        m.CloseHandler = new Moving(m, tool.Element);

        var closed = m.Close(scene.Element);

        await Assert.That(closed).IsTrue();
        await Assert.That(tool.Element.Position).IsEqualTo(DockPosition.Right);
        await Assert.That(scene.ClosedCalls).IsEqualTo(1);
    }

    private static string[] Ids(IEnumerable<DockElement> elements) =>
        [.. elements.Select(e => e.Id)];

    private static (DockManager, RecordingOwner) WithOwner()
    {
        var owner = new RecordingOwner();
        return (new DockManager { CloseHandler = owner }, owner);
    }

    private static Panel Docked(
        DockManager m,
        string id,
        DockType type,
        DockPosition position = DockPosition.Center
    )
    {
        var source = new RecordingSource(id);
        return new Panel(source, m.Add(source, position, type));
    }

    private sealed record Panel(RecordingSource Source, DockElement Element)
    {
        public int ClosedCalls => Source.ClosedCalls;
    }

    private sealed class Moving(DockManager manager, DockElement moved) : IDockCloseHandler
    {
        public bool Handles(DockElement element)
        {
            manager.Dock(moved, DockPosition.Right);
            return false;
        }

        public void RequestClose(IReadOnlyList<DockElement> elements) { }
    }

    private sealed class RecordingOwner : IDockCloseHandler
    {
        public List<string> Requests { get; } = [];

        public bool Handles(DockElement element) => element.DockType == DockType.Document;

        public void RequestClose(IReadOnlyList<DockElement> elements) =>
            Requests.Add(string.Join(',', Ids(elements)));
    }
}
