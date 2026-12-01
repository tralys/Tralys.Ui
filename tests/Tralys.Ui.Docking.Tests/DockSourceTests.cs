namespace Tralys.Ui.Docking.Tests;

public sealed class DockSourceTests
{
    [Test]
    public async Task ASourcesElementHiddenAndShown_ReportsItsVisibilityEachTime()
    {
        var m = new DockManager();
        var panel = new RecordingSource("panel");
        var element = m.Add(panel, DockPosition.Left);
        var seen = new List<bool>();
        panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DockSource.IsVisible))
                seen.Add(panel.IsVisible);
        };

        m.Hide(element);
        m.Show(element);

        await Assert.That(seen).IsEquivalentTo([false, true]);
    }

    [Test]
    public async Task AnUnregisteredSource_LetsGoOfItsElement_AndPushesItNothingMore()
    {
        var m = new DockManager();
        var panel = new RecordingSource("panel");
        var element = m.Add(panel, DockPosition.Left);

        m.Unregister(element);
        panel.Edit("Renamed");

        await Assert.That(panel.DockElement).IsNull();
        await Assert.That(element.Title).IsEqualTo("panel");
    }

    [Test]
    public async Task ASourceWhoseIdIsTaken_ThrowsOnRegistering_AndHoldsNoElement()
    {
        var m = new DockManager();
        m.Add(new RecordingSource("panel"));
        var second = new RecordingSource("panel");

        await Assert.That(() => m.Register(second)).Throws<InvalidOperationException>();
        await Assert.That(second.DockElement).IsNull();
    }

    [Test]
    public async Task A_closed_source_reopens_once_whichever_path_brings_it_back()
    {
        var manager = new DockManager();
        var source = new RecordingSource("s", DockPosition.Left);
        var element = manager.Add(source, DockPosition.Left);

        manager.Close(element);
        manager.Float(element);
        manager.Close(element);
        manager.Show(element);
        manager.Hide(element);
        manager.Show(element);

        await Assert.That(source.Reopened).IsEqualTo(2);
    }

    [Test]
    public async Task A_document_closed_twice_closes_once()
    {
        var manager = new DockManager();
        var source = new RecordingSource("doc");
        var element = manager.Add(source, DockPosition.Center, DockType.Document);

        var closes = (manager.Close(element), manager.Close(element));

        await Assert.That(closes).IsEqualTo((true, false));
        await Assert.That(source.ClosedCalls).IsEqualTo(1);
    }

    [Test]
    public async Task A_sources_visibility_follows_its_element_and_setting_it_shows_or_hides_without_closing()
    {
        var manager = new DockManager();
        var source = new RecordingSource("s", DockPosition.Left);
        var unregistered = new RecordingSource("u", DockPosition.Left);
        var element = manager.Add(source);

        source.IsVisible = true;
        var shown = (element.State, manager.ActiveElement, source.IsVisible);
        source.IsVisible = false;
        unregistered.IsVisible = true;

        await Assert.That(shown).IsEqualTo((DockState.Docked, (DockElement?)element, true));
        await Assert.That(element.State).IsEqualTo(DockState.Hidden);
        await Assert.That(source.IsVisible).IsFalse();
        await Assert.That(source.Reopened).IsEqualTo(0);
        await Assert.That(unregistered.IsVisible).IsFalse();
    }
}
