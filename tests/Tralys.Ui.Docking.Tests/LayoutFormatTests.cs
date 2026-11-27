namespace Tralys.Ui.Docking.Tests;

/// <summary>Saved layouts outlive builds: the bytes an arrangement saves to are pinned, and a pinned file
/// saves back to the same bytes after a load.</summary>
public sealed class LayoutFormatTests
{
    static string Pinned(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Layouts", name + ".json"))
            .ReplaceLineEndings("\n")
            .TrimEnd();

    static string Saved(DockManager manager) => manager.SaveLayout().ReplaceLineEndings("\n");

    static DockManager NestedSplits()
    {
        var m = DockView.NewManager("a", "b", "c", "d");
        var a = m.Element("a");
        var b = m.Element("b");
        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(b, a, DockDirection.Right);
        m.DockRelativeTo(m.Element("c"), b, DockDirection.Bottom);
        m.DockRelativeTo(m.Element("d"), a, DockDirection.Top);
        var centre = (DockSplit?)m.Layout.Center ?? throw new InvalidOperationException();
        m.Resize(centre, 0.3f);
        m.Resize((DockSplit)centre.Second, 0.123456f);
        m.ResizePanels(
            new DockPanelSizes
            {
                LeftWidth = 412,
                RightWidth = 280,
                BottomHeight = 175,
            }
        );
        return m;
    }

    static DockManager Floats()
    {
        var m = DockView.NewManager("a", "b", "c", "d");
        var a = m.Element("a");
        m.Dock(a, DockPosition.Left);
        var window = m.Float(a, 50, 60, 320, 240);
        m.DockInto(m.Element("b"), window);
        m.DockInto(m.Element("c"), window, 0);
        m.Float(m.Element("d"), 1.5f, 2.25f, 333.3f, 99.9f);
        m.FloatingWindows[1].X = 77;
        return m;
    }

    static DockManager Hidden()
    {
        var m = DockView.NewManager("a", "b", "c", "d");
        m.Dock(m.Element("a"), DockPosition.Left);
        m.Dock(m.Element("b"), DockPosition.Right);
        m.Hide(m.Element("b"));
        m.Dock(m.Element("c"), DockPosition.Bottom);
        m.Close(m.Element("c"));
        return m;
    }

    [Test]
    public async Task Nested_splits_save_to_the_pinned_bytes() =>
        await Assert.That(Saved(NestedSplits())).IsEqualTo(Pinned("nested-splits"));

    [Test]
    public async Task Floating_windows_save_to_the_pinned_bytes() =>
        await Assert.That(Saved(Floats())).IsEqualTo(Pinned("floats"));

    [Test]
    public async Task Hidden_panels_save_to_the_pinned_bytes() =>
        await Assert.That(Saved(Hidden())).IsEqualTo(Pinned("hidden"));

    [Test]
    [Arguments("nested-splits")]
    [Arguments("hidden")]
    [Arguments("floats")]
    public async Task A_pinned_layout_saves_back_to_its_own_bytes(string name)
    {
        var manager = DockView.NewManager("a", "b", "c", "d");

        manager.LoadLayout(Pinned(name));

        await Assert.That(Saved(manager)).IsEqualTo(Pinned(name));
    }
}
