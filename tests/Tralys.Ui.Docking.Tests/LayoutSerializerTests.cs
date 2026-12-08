namespace Tralys.Ui.Docking.Tests;

public sealed class LayoutSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesTabbedGroupAndActiveElement()
    {
        var m = DockView.NewManager("a", "b");
        var a = m.Element("a");
        var b = m.Element("b");
        m.Dock(a, DockPosition.Left);
        m.DockRelativeTo(b, a, DockDirection.Center); // tab b alongside a
        m.Activate(a);

        var json = m.SaveLayout();
        var m2 = DockView.NewManager("a", "b");
        m2.LoadLayout(json);

        await Assert.That(m2.Shape(DockPosition.Left)).IsEqualTo("[a* b]");
        await Assert.That(m2.ActiveElement?.Id).IsEqualTo("a");
    }

    [Test]
    public async Task RestoreFloatingWindow_MissingFirstElement_KeepsSurvivingTab()
    {
        var m = DockView.NewManager("a", "b");
        var a = m.Element("a");
        var b = m.Element("b");
        m.Dock(a, DockPosition.Left);
        var fw = m.Float(a, 10, 10, 300, 200);
        m.DockInto(b, fw);

        var json = m.SaveLayout();
        var m2 = DockView.NewManager("b"); // "a" removed since the layout was saved
        m2.LoadLayout(json);

        await Assert.That(m2.FloatingWindows.Count).IsEqualTo(1);
        await Assert.That(m2.FloatingWindows[0].Shape()).IsEqualTo("[b*]");
        await Assert.That(m2.Element("b").State).IsEqualTo(DockState.Floating);
    }

    [Test]
    public async Task Load_PrunesASplitSideWhoseIdsAreGone()
    {
        var m = DockView.NewManager("a", "b", "c");
        var a = m.Element("a");
        var b = m.Element("b");
        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(b, a, DockDirection.Right);
        m.DockRelativeTo(m.Element("c"), b, DockDirection.Bottom);
        var json = m.SaveLayout();

        var m2 = DockView.NewManager("a", "c");
        m2.LoadLayout(json);

        await Assert.That(m2.Shape(DockPosition.Center)).IsEqualTo("H([a*] [c*])");
    }

    [Test]
    public async Task Load_DropsEverySplitSideWhenNoIdResolves()
    {
        var m = DockView.NewManager("a", "b");
        var a = m.Element("a");
        m.Dock(a, DockPosition.Left);
        m.DockRelativeTo(m.Element("b"), a, DockDirection.Bottom);
        var json = m.SaveLayout();

        var m2 = DockView.NewManager();
        m2.LoadLayout(json);

        await Assert.That(m2.Shape(DockPosition.Left)).IsEqualTo("-");
    }

    [Test]
    public async Task Load_ReadsAGroupAsASplitOrALeafNeverBoth()
    {
        const string layout = """
            {
              "version": "2",
              "center": {
                "elements": ["c"],
                "children": [{ "elements": ["a"] }, { "elements": ["b"] }]
              }
            }
            """;
        var m = DockView.NewManager("a", "b", "c");

        m.LoadLayout(layout);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("H([a*] [b*])");
        await Assert.That(m.Element("c").State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task Load_SplitsEvenlyASplitWhoseSavedShareIsNoShare()
    {
        const string layout = """
            {
              "version": "2",
              "center": {
                "children": [
                  { "sizeProportion": 0, "elements": ["a"] },
                  { "sizeProportion": 1, "elements": ["b"] }
                ]
              }
            }
            """;
        var m = DockView.NewManager("a", "b");

        m.LoadLayout(layout);

        var split = await Assert.That(m.Layout.Center as DockSplit).IsNotNull();
        await Assert.That(m.ShareOf(split)).IsEqualTo(0.5f);
    }

    [Test]
    public async Task RoundTrip_KeepsASplitResizedPastItsEnd_ASliver()
    {
        var m = DockView.NewManager("a", "b");
        var a = m.Element("a");
        m.Dock(a, DockPosition.Center);
        m.DockRelativeTo(m.Element("b"), a, DockDirection.Right);
        m.Resize(await Assert.That(m.Layout.Center as DockSplit).IsNotNull(), -1f);

        var m2 = DockView.NewManager("a", "b");
        m2.LoadLayout(m.SaveLayout());

        var split = await Assert.That(m2.Layout.Center as DockSplit).IsNotNull();
        await Assert.That(m2.ShareOf(split)).IsLessThan(0.01f);
    }

    [Test]
    public async Task Load_DocksAnOpenDocumentTheLayoutLeavesOut_BackInTheCentre()
    {
        var layout = DockView.Docked(("tool", DockPosition.Left)).SaveLayout();
        var m = DockView.Docked(("tool", DockPosition.Right));
        var scene = new DockElement("scene", "scene", DockType.Document);
        m.Register(scene);
        m.Dock(scene, DockPosition.Center);

        m.LoadLayout(layout);

        await Assert.That(m.Shape(DockPosition.Center)).IsEqualTo("[scene*]");
    }

    [Test]
    public async Task PanelsRegisteredAfterALoad_TakeTheirSavedPlaces_EvenThroughASaveMadeBeforeThey()
    {
        var saved = DockView.NewManager("a", "b", "f", "h");
        saved.Dock(saved.Element("a"), DockPosition.Left);
        saved.Dock(saved.Element("b"), DockPosition.Left);
        saved.Float(saved.Element("f"), 10f, 20f, 300f, 200f);
        saved.Dock(saved.Element("h"), DockPosition.Right);
        saved.Hide(saved.Element("h"));
        var early = DockView.NewManager("a");
        early.LoadLayout(saved.SaveLayout());
        var m = DockView.NewManager("a");
        m.LoadLayout(early.SaveLayout());

        m.Register(new DockElement("h", "h"));
        m.Register(new DockElement("f", "f"));
        m.Register(new DockElement("b", "b"));

        await Assert.That(m.Shape(DockPosition.Left)).IsEqualTo("[a b*]");
        await Assert.That(m.Element("f").State).IsEqualTo(DockState.Floating);
        await Assert.That(m.FloatingWindows.Single().Width).IsEqualTo(300f);
        await Assert.That(m.Element("h").State).IsEqualTo(DockState.Hidden);
        await Assert.That(m.Element("h").Position).IsEqualTo(DockPosition.Right);
    }

    [Test]
    [Arguments(
        """
            {
              "version": "2", "activeElementId": "f",
              "left": { "children": [{ "children": [{ "elements": ["e"] }, { "elements": ["f"] }] }, { "elements": ["x"] }] }
            }
            """,
        "e f",
        "x",
        ""
    )]
    [Arguments(
        """
            {
              "version": "2",
              "left": {
                "orientation": 1,
                "children": [
                  {
                    "sizeProportion": 0.6,
                    "children": [
                      { "sizeProportion": 0.3, "elements": ["a"] },
                      { "sizeProportion": 0.7, "elements": ["b", "c"], "activeElementId": "c" }
                    ]
                  },
                  { "sizeProportion": 0.4, "elements": ["d"] }
                ]
              }
            }
            """,
        "",
        "a b c d",
        ""
    )]
    [Arguments(
        """
            {
              "version": "2",
              "center": {
                "children": [
                  { "sizeProportion": 0.2, "elements": ["x"] },
                  { "sizeProportion": 0.3, "elements": ["y"] },
                  { "sizeProportion": 0.5, "elements": ["z"] }
                ]
              }
            }
            """,
        "",
        "x y z",
        ""
    )]
    [Arguments(
        """
            {
              "version": "2",
              "center": {
                "children": [
                  { "sizeProportion": 0.2, "elements": ["x"] },
                  { "sizeProportion": 0.3, "elements": ["y"] },
                  { "sizeProportion": 0.5, "elements": ["z"] }
                ]
              }
            }
            """,
        "x z",
        "y",
        ""
    )]
    [Arguments(
        """{ "version": "2", "center": { "children": [{ "elements": ["x"] }, { "elements": ["y"] }] } }""",
        "",
        "x y",
        "doc"
    )]
    [Arguments("""{ "version": "2", "left": { "elements": ["x", "y"] } }""", "", "x y", "")]
    public async Task LateElements_TakeTheLayoutTheyWouldHaveLoadedIn_InAnyOrder_EvenThroughASaveMadeBeforeThey(
        string layout,
        string registered,
        string late,
        string documents
    )
    {
        var ids = late.Split(' ');
        var loaded = Settle(layout, $"{registered} {late}", documents, [], resave: false);
        var settled = new HashSet<string>();
        foreach (var order in Orders(ids))
        {
            settled.Add(Settle(layout, registered, documents, order, resave: false));
            settled.Add(Settle(layout, registered, documents, order, resave: true));
        }

        await Assert.That(settled).IsEquivalentTo([loaded]).Because(string.Join("\n", settled));
    }

    static string Settle(
        string layout,
        string registered,
        string documents,
        string[] order,
        bool resave
    )
    {
        DockManager Loaded(string json)
        {
            var m = DockView.NewManager(
                registered.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            );
            foreach (var id in documents.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                m.Add(id, DockPosition.Center, DockType.Document);
            m.LoadLayout(json);
            return m;
        }
        var m = Loaded(layout);
        if (resave)
            m = Loaded(m.SaveLayout());
        foreach (var id in order)
            m.Register(new DockElement(id, id));
        return string.Join(
                " ",
                DockPositionExtensions.RootRegions.Select(p => WithShares(m, m.Region(p)))
            ) + $" active {m.ActiveElement?.Id}";
    }

    static string WithShares(DockManager m, DockNode? node) =>
        node is DockSplit split
            ? $"{(split.Orientation == SplitOrientation.Horizontal ? "H" : "V")}{m.ShareOf(split):0.###}({WithShares(m, split.First)} {WithShares(m, split.Second)})"
            : m.Shape(node);

    static IEnumerable<string[]> Orders(string[] ids) =>
        ids.Length <= 1
            ? [ids]
            : ids.SelectMany(first =>
                Orders([.. ids.Where(id => id != first)]).Select(rest => (string[])[first, .. rest])
            );

    [Test]
    public async Task Load_NamingAHiddenElementActive_LeavesNothingActive()
    {
        const string layout = """
            { "version": "2", "activeElementId": "hidden", "center": { "elements": ["a"] } }
            """;
        var m = DockView.NewManager("a", "hidden");

        m.LoadLayout(layout);

        await Assert.That(m.ActiveElement).IsNull();
    }

    [Test]
    [Arguments(
        """{ "version": "1.0", "groups": [], "floatingWindows": [], "hiddenElements": [] }"""
    )]
    [Arguments("""{ "groups": [] }""")]
    [Arguments("""{ "version": "2", "left": { "elements": [{ "id": "a" }] } }""")]
    [Arguments("null")]
    [Arguments("""{ "version": "2", "left": null }""")]
    [Arguments("""{ "version": "2", "center": { "elements": [null] } }""")]
    public async Task Load_RefusesALayoutOfAnotherFormat_LeavingTheDockAsItWas(string layout)
    {
        var m = DockView.NewManager("a");
        m.Dock(m.Element("a"), DockPosition.Right);
        var changes = 0;
        m.LayoutChanged += (_, _) => changes++;

        await Assert.That(() => m.LoadLayout(layout)).Throws<InvalidDataException>();

        await Assert.That(m.Element("a").Position).IsEqualTo(DockPosition.Right);
        await Assert.That(m.Shape(DockPosition.Right)).IsEqualTo("[a*]");
        await Assert.That(changes).IsEqualTo(0);
    }
}
