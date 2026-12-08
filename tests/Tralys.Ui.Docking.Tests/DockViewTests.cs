using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Docking.Tests;

public sealed class DockViewTests
{
    static string LayoutWithLeftWidth(float width)
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("b", DockPosition.Center));
        manager.ResizePanels(new DockPanelSizes { LeftWidth = width });
        return manager.SaveLayout();
    }

    [Test]
    public async Task A_loaded_layout_sizes_the_edge_regions()
    {
        var reference = new DockView(("a", DockPosition.Left), ("b", DockPosition.Center));
        var manager = DockView.Docked(("a", DockPosition.Left), ("b", DockPosition.Center));
        manager.LoadLayout(LayoutWithLeftWidth(412f));

        var loaded = new DockView(manager);

        await Assert.That(loaded.WidthOf(loaded["a"])).IsEqualTo(412f);
        await Assert.That(reference.WidthOf(reference["a"])).IsEqualTo(300f);
    }

    [Test]
    public async Task A_layout_without_an_edge_size_puts_a_dragged_edge_back_at_its_default()
    {
        var dock = new DockView(("a", DockPosition.Left), ("b", DockPosition.Center));
        var layout = dock.Manager.SaveLayout();
        var mouse = dock.Ui.Hold(dock.Handles(nested: false)[0]);
        mouse.MoveBy(new Vector2(88f, 0f));
        mouse.Release();
        var dragged = dock.WidthOf(dock["a"]);

        dock.Manager.LoadLayout(layout);
        dock.Ui.Settle();

        await Assert.That(dragged).IsEqualTo(388f);
        await Assert.That(dock.WidthOf(dock["a"])).IsEqualTo(300f);
    }

    [Test]
    public async Task A_dock_change_mid_drag_keeps_the_edge_its_handle_is_resizing()
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("b", DockPosition.Center));
        manager.LoadLayout(LayoutWithLeftWidth(412f));
        var dock = new DockView(manager);
        manager.Register(new DockElement("c", "c"));
        var mouse = dock.Ui.Hold(dock.Handles(nested: false)[0]);
        mouse.MoveBy(new Vector2(88f, 0f));

        manager.Dock(manager.Element("c"), DockPosition.Center);
        dock.Ui.Settle();

        await Assert.That(dock.WidthOf(dock["a"])).IsEqualTo(500f);
    }

    [Test]
    public async Task A_click_then_an_arrow_key_on_an_edge_handle_reports_one_resize_and_records_it()
    {
        var dock = new DockView(("a", DockPosition.Left), ("b", DockPosition.Center));

        dock.Ui.Click(dock.Handles(nested: false)[0]);
        dock.Ui.Press(Key.Right);

        await Assert.That(dock.Resizes).IsEqualTo(1);
        await Assert.That(dock.Manager.PanelSizes.LeftWidth).IsEqualTo(310f);
        await Assert.That(dock.WidthOf(dock["a"])).IsEqualTo(310f);
    }

    [Test]
    public async Task Tab_walks_the_regions_and_their_handles_in_order_and_an_empty_edge_takes_no_stop()
    {
        var dock = new DockView(
            ("t", DockPosition.Top),
            ("l", DockPosition.Left),
            ("c", DockPosition.Center)
        );
        var stops = new List<Node?>();
        for (var i = 0; i < 5; i++)
        {
            dock.Ui.Tab();
            stops.Add(dock.Ui.Focused);
        }
        var handles = dock.Handles(nested: false);

        await Assert
            .That(stops)
            .IsEquivalentTo(
                new Node?[] { dock.Tab("t"), handles[0], dock.Tab("l"), handles[1], dock.Tab("c") },
                ReferenceEqualityComparer.Instance,
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Clearing_the_manager_empties_the_regions_and_collapses_the_edges()
    {
        var dock = new DockView(("a", DockPosition.Left), ("c", DockPosition.Center));

        dock.Shown = null;
        dock.Ui.Rerender();

        await Assert
            .That(DockView.Any(dock.Ui.Root, node => node.Component == typeof(Tabs.Tab)))
            .IsFalse();
        await Assert.That(dock.Handles(nested: false).Count).IsEqualTo(0);
    }

    [Test]
    public async Task A_host_docking_and_hiding_an_element_keeps_the_dock_in_step()
    {
        var dock = new DockView(("c", DockPosition.Center));
        var x = new DockElement("x", "x");
        dock.Manager.Register(x);

        dock.Manager.Dock(x, DockPosition.Left);
        dock.Ui.Settle();
        var shown = dock.WidthOf(x);
        dock.Manager.Activate(x);
        dock.Manager.Hide(x);
        dock.Ui.Settle();

        await Assert.That(shown).IsEqualTo(300f);
        await Assert.That(dock.Manager.ActiveElement).IsNull();
        await Assert.That(dock.WidthOf(x)).IsEqualTo(0f);
        await Assert.That(dock.Handles(nested: false).Count).IsEqualTo(0);
    }

    [Test]
    public async Task An_emptied_edge_opens_again_at_the_size_it_last_had()
    {
        var dock = new DockView(("a", DockPosition.Left), ("c", DockPosition.Center));
        dock.Ui.Click(dock.Handles(nested: false)[0]);
        dock.Ui.Press(Key.Right);

        dock.Manager.Hide(dock["a"]);
        dock.Ui.Settle();
        dock.Manager.Show(dock["a"]);
        dock.Ui.Settle();

        await Assert.That(dock.WidthOf(dock["a"])).IsEqualTo(310f);
    }

    [Test]
    public async Task The_empty_centre_shows_its_content_until_a_panel_docks_there()
    {
        var manager = DockView.Docked(("a", DockPosition.Left));
        manager.Register(new DockElement("c", "c"));
        using var ui = UiDriver.Render(
            ui =>
                ui.Dock(
                    manager: manager,
                    emptyCenter: Slot.Of(static ui => ui.Text("Nothing open"))
                ),
            size: new Size(1000f, 700f)
        );
        var empty = DockView.Shows(ui.Root, "Nothing open");

        manager.Dock(manager.Element("c"), DockPosition.Center);
        ui.Settle();

        await Assert.That(empty).IsTrue();
        await Assert.That(DockView.Shows(ui.Root, "Nothing open")).IsFalse();
    }

    [Test]
    public async Task A_dock_mounted_again_shows_what_changed_while_it_was_out()
    {
        var dock = new DockView(
            ("a", DockPosition.Left),
            ("b", DockPosition.Left),
            ("c", DockPosition.Center)
        );
        dock.Mounted = false;
        dock.Ui.Rerender();

        dock.Manager.Dock(dock["b"], DockPosition.Right);
        dock.Manager.Float(dock["a"]);
        dock.Mounted = true;
        dock.Ui.Rerender();

        await Assert.That(dock.WidthOf(dock["b"])).IsEqualTo(300f);
        await Assert.That(dock.Title("a")).IsNotNull();
    }

    [Test]
    public async Task An_unmounted_dock_leaves_nothing_of_it_on_its_manager()
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("c", DockPosition.Center));
        var window = manager.Float(manager.Element("a"));
        var dock = new DockView(manager);

        dock.Mounted = false;
        dock.Ui.Rerender();
        IObservable[] sources = [manager, window, manager.Element("a"), manager.Element("c")];

        await Assert.That(sources.Sum(source => source.Observers.Count)).IsEqualTo(0);
    }

    [Test]
    public async Task Saving_loading_and_changing_the_dock_under_a_tracking_scope_read_nothing_it_tracks()
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("c", DockPosition.Center));
        var window = manager.Float(manager.Element("a"));

        using (Observation.Track(new Reader()))
        {
            manager.LoadLayout(manager.SaveLayout());
            manager.Add("b", DockPosition.Right);
            manager.Unregister(manager.Element("b"));
        }
        IObservable[] sources = [manager, (IObservable)manager.Elements, window];

        await Assert.That(sources.Sum(source => source.Observers.Count)).IsEqualTo(0);
    }

    sealed class Reader : IChangeObserver
    {
        Dependencies _dependencies = new(null);

        public ref Dependencies Dependencies => ref _dependencies;

        public void OnChanged(object source, int property) { }
    }

    [Test]
    public async Task An_element_holds_none_of_a_reader_that_stopped_reading_it()
    {
        var element = new DockElement("a", "a");

        var reader = StoppedReading(element);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await Assert.That(reader.IsAlive).IsFalse();
        GC.KeepAlive(element);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference StoppedReading(DockElement element)
    {
        var reader = new Reader();
        using (Observation.Track(reader))
            _ = element.Title;
        using (Observation.Track(reader)) { }
        return new WeakReference(reader);
    }

    [Test]
    public async Task A_float_made_before_the_docks_first_layout_shows()
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("c", DockPosition.Center));
        manager.Float(manager.Element("a"), 100f, 100f, 300f, 200f);

        var dock = new DockView(manager);

        await Assert.That(dock.Title("a").ViewBounds).IsEqualTo(new Rect(101f, 101f, 298f, 28f));
    }

    [Test]
    public async Task A_loaded_layout_that_moves_a_float_past_the_docks_edge_keeps_it_inside()
    {
        var manager = DockView.Docked(("a", DockPosition.Left), ("c", DockPosition.Center));
        manager.Float(manager.Element("a"), 100f, 100f, 300f, 200f);
        var dock = new DockView(manager);
        var saved = DockView.Docked(("a", DockPosition.Left), ("c", DockPosition.Center));
        saved.Float(saved.Element("a"), 5000f, 100f, 300f, 200f);

        manager.LoadLayout(saved.SaveLayout());
        dock.Ui.Settle();

        await Assert.That(manager.WindowOf(manager.Element("a"))?.X).IsEqualTo(700f);
    }

    [Test]
    public async Task Setting_a_splits_share_resizes_its_halves_in_the_dock()
    {
        var dock = DockView.SideBySide();
        var split = await Assert
            .That(dock.Manager.Region(DockPosition.Center) as DockSplit)
            .IsNotNull();

        dock.Manager.Resize(split, 0.8f);
        dock.Ui.Settle();

        await Assert.That(dock.WidthOf(dock["c"])).IsGreaterThan(3f * dock.WidthOf(dock["d"]));
    }

    [Test]
    public async Task A_group_split_to_the_bottom_stacks_its_halves_and_its_handle_trades_their_shares()
    {
        var dock = DockView.SideBySide(DockDirection.Bottom);
        var split = await Assert
            .That(dock.Manager.Region(DockPosition.Center) as DockSplit)
            .IsNotNull();
        var c = dock.Tab("c").ViewBounds;
        var d = dock.Tab("d").ViewBounds;
        var changes = 0;
        dock.Manager.LayoutChanged += (_, _) => changes++;

        var mouse = dock.Ui.Hold(dock.Handles(nested: true)[0]);
        mouse.MoveBy(new Vector2(0f, 60f));
        var mid = dock.Manager.ShareOf(split);
        mouse.Release();

        await Assert.That(d.X).IsEqualTo(c.X);
        await Assert.That(d.Y).IsGreaterThan(c.Y);
        await Assert.That(mid).IsEqualTo(0.5f);
        await Assert.That(dock.Manager.ShareOf(split)).IsGreaterThan(0.5f);
        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(dock.Resizes).IsEqualTo(1);
    }

    [Test]
    public async Task A_hovered_splits_handle_lights_muted_where_an_edges_lights_in_the_border_colour()
    {
        var dock = DockView.SideBySide(DockDirection.Right, ("a", DockPosition.Left));
        static string Fill(DockView dock, bool nested) =>
            dock
                .Ui.Draw()
                .Lines.Single(line =>
                    line.Contains("/ResizeHandle[", StringComparison.Ordinal)
                    && line.Contains(": box", StringComparison.Ordinal)
                    && line.Contains(nameof(DockSplitView), StringComparison.Ordinal) == nested
                    && !line.Contains("fill #00", StringComparison.Ordinal)
                    && !line.Contains("fill none", StringComparison.Ordinal)
                )
                .Split(" fill ")[1];

        dock.Ui.Hover(dock.Handles(nested: true)[0]);
        var nested = Fill(dock, nested: true);
        dock.Ui.Hover(dock.Handles(nested: false)[0]);
        var edge = Fill(dock, nested: false);

        await Assert.That(nested).IsNotEqualTo(edge);
    }

    [Test]
    public async Task An_arrow_key_on_a_splits_handle_trades_its_groups_shares()
    {
        var dock = DockView.SideBySide();
        var split = await Assert
            .That(dock.Manager.Region(DockPosition.Center) as DockSplit)
            .IsNotNull();

        dock.Ui.Click(dock.Handles(nested: true)[0]);
        dock.Ui.Press(Key.Right);

        await Assert.That(dock.Manager.ShareOf(split)).IsGreaterThan(0.5f);
    }

    [Test]
    public async Task A_split_drag_cancelled_by_escape_leaves_the_split_to_shares_set_after_it()
    {
        var dock = DockView.SideBySide();
        var split = await Assert
            .That(dock.Manager.Region(DockPosition.Center) as DockSplit)
            .IsNotNull();
        var mouse = dock.Ui.Hold(dock.Handles(nested: true)[0]);
        mouse.MoveBy(new Vector2(60f, 0f));
        dock.Ui.Press(Key.Escape);
        mouse.Release();

        dock.Manager.Resize(split, 0.8f);
        dock.Ui.Settle();

        await Assert.That(dock.WidthOf(dock["c"])).IsGreaterThan(3f * dock.WidthOf(dock["d"]));
    }

    [Test]
    public async Task A_tab_leaving_or_joining_another_group_leaves_the_active_element_alone()
    {
        var dock = new DockView(
            ("r", DockPosition.Right),
            ("s", DockPosition.Right),
            ("c", DockPosition.Center)
        );
        dock.Manager.Activate(dock["c"]);
        dock.Ui.Settle();

        dock.Manager.Hide(dock["s"]);
        dock.Manager.Hide(dock["r"]);
        dock.Manager.Dock(dock["r"], DockPosition.Right);
        dock.Ui.Settle();

        await Assert.That(dock.Manager.ActiveElement).IsSameReferenceAs(dock["c"]);
    }

    [Test]
    public async Task Changing_a_docked_elements_content_shows_the_new_content()
    {
        var dock = new DockView(("a", DockPosition.Center));

        dock["a"].Content = "Shown";
        dock.Ui.Settle();

        await Assert.That(dock.Ui.GetText("Shown")).IsNotNull();
    }

    [Test]
    public async Task A_tools_panel_is_inset_8_and_a_documents_is_not()
    {
        var manager = new DockManager();
        var tool = manager.Add("t", DockPosition.Left);
        var document = manager.Add("d", DockPosition.Center, DockType.Document);
        tool.Content = "Tool";
        document.Content = "Document";

        var dock = new DockView(manager);
        var frame = dock.Ui.GetText("Document").ViewBounds.X - dock.Strip(document).ViewBounds.X;

        await Assert
            .That(dock.Ui.GetText("Tool").ViewBounds.X - dock.Strip(tool).ViewBounds.X - frame)
            .IsEqualTo(8f);
        await Assert.That(frame).IsEqualTo(1f);
    }

    [Test]
    public async Task A_source_renamed_and_edited_after_registering_shows_both_on_its_tab()
    {
        var manager = new DockManager();
        var source = new RecordingSource("s", title: "Before");
        manager.Add(source, DockPosition.Center);
        var dock = new DockView(manager);

        source.Edit("Renamed");
        dock.Ui.Settle();
        var tab = dock.Tab("Renamed");

        await Assert
            .That(
                DockView.Any(
                    tab,
                    node => node.ViewBounds.Width == 6f && node.ViewBounds.Height == 6f
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A_hovered_closeable_tab_shows_its_close_button_which_closes_it_until_it_can_no_longer_close()
    {
        var dock = new DockView(("a", DockPosition.Center), ("b", DockPosition.Center));
        static Node? Close(DockView dock, string tab) =>
            DockView.All(dock.Tab(tab), node => node.Component == typeof(IconButton))
                is [var button]
                ? DockView.Laid(button)
                : null;
        var unhovered = Close(dock, "a");

        dock.Ui.Hover(dock.Tab("a"));
        var hovered = Close(dock, "a");
        dock["a"].CanClose = false;
        dock.Ui.Settle();
        var refused = Close(dock, "a");
        dock.Ui.Hover(dock.Tab("b"));
        var closeB = await Assert.That(Close(dock, "b")).IsNotNull();
        dock.Ui.Click(closeB);

        await Assert.That(unhovered).IsNull();
        await Assert.That(hovered).IsNotNull();
        await Assert.That(refused).IsNull();
        await Assert.That(dock["b"].State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task A_floats_title_follows_its_active_tab_and_its_close_button_closes_the_window()
    {
        var dock = new DockView(
            ("a", DockPosition.Left),
            ("b", DockPosition.Left),
            ("c", DockPosition.Center)
        );
        var window = dock.Manager.Float(dock["a"], 200f, 200f, 300f, 200f);
        dock.Manager.DockInto(dock["b"], window);
        dock.Ui.Settle();
        var titled = DockView.Shows(dock.Title(), "b");

        dock.Manager.Activate(dock["a"]);
        dock["a"].Title = "Renamed";
        dock.Ui.Settle();
        var renamed = DockView.Shows(dock.Title(), "Renamed");
        dock.Ui.Click(
            DockView.Laid(
                DockView.All(dock.Title(), node => node.Component == typeof(IconButton))[0]
            )
        );

        await Assert.That(titled).IsTrue();
        await Assert.That(renamed).IsTrue();
        await Assert.That(dock.Manager.FloatingWindows.Count).IsEqualTo(0);
        await Assert.That(dock["a"].State).IsEqualTo(DockState.Hidden);
    }

    [Test]
    public async Task A_floats_bottom_right_corner_resizes_it_and_reports_the_resize()
    {
        var dock = new DockView(("a", DockPosition.Left), ("c", DockPosition.Center));
        var window = dock.Manager.Float(dock["a"], 200f, 200f, 300f, 200f);
        dock.Ui.Settle();
        var corner = await Assert
            .That(
                DockView
                    .All(
                        dock.Ui.Root,
                        node =>
                            node.ViewBounds is { Right: 500f, Bottom: 400f, Width: > 0f and < 30f }
                            && node.ViewBounds.Height < 30f
                    )
                    .MinBy(node => node.ViewBounds.Width)
            )
            .IsNotNull();

        var mouse = dock.Ui.Hold(corner);
        mouse.MoveBy(new Vector2(40f, 30f));
        mouse.Release();

        await Assert
            .That(new Vector2(window.Width, window.Height))
            .IsEqualTo(new Vector2(340f, 230f));
        await Assert.That(dock.Resizes).IsGreaterThan(0);
    }
}
