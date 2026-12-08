using System.Numerics;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Docking.Tests;

public sealed class DockAllocationTests
{
    sealed class Wiggle(HeldPointer pointer, float by, UiDriver? other = null)
    {
        public HeldPointer Pointer { get; } = pointer;

        public float By { get; set; } = by;

        public UiDriver? Other { get; } = other;
    }

    static readonly Action<UiDriver, Wiggle> Move = static (d, w) =>
    {
        w.By = -w.By;
        w.Pointer.MoveBy(new Vector2(w.By, 0f), settle: false);
        w.Other?.Frame();
        d.Frame();
    };

    static DockView Docked() =>
        new(
            ("a", DockPosition.Left),
            ("b", DockPosition.Left),
            ("c", DockPosition.Center),
            ("d", DockPosition.Center),
            ("e", DockPosition.Right)
        );

    [Test]
    public async Task A_tab_dragged_over_a_root_indicator_allocates_nothing_per_move_and_docks_along_that_edge()
    {
        var dock = Docked();
        var mouse = dock.Drag(dock.Tab("a"), new Vector2(960f, 350f));

        var bytes = dock.Ui.WorstFrameBytes(new Wiggle(mouse, 2f), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(dock.Manager.ElementsAt(DockPosition.Right)).Contains(dock["a"]);
    }

    [Test]
    public async Task A_tab_dragged_over_a_floats_centre_arrow_allocates_nothing_per_move_and_joins_the_float()
    {
        var dock = Docked();
        var window = dock.Manager.Float(dock["e"], 300f, 200f, 400f, 300f);
        dock.Ui.Settle();
        var mouse = dock.Drag(dock.Tab("a"), DockView.CentreOf(dock.Strip(dock["e"])));

        var bytes = dock.Ui.WorstFrameBytes(new Wiggle(mouse, 2f), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(dock.Manager.WindowOf(dock["a"])).IsSameReferenceAs(window);
    }

    [Test]
    public async Task A_tab_dragged_over_another_strip_allocates_nothing_per_move_and_joins_that_strip()
    {
        var dock = Docked();
        var mouse = dock.Drag(dock.Tab("a"), DockView.CentreOf(dock.Tab("c")));

        var bytes = dock.Ui.WorstFrameBytes(new Wiggle(mouse, 2f), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert
            .That(dock.Manager.Tabs(dock["a"]).Id)
            .IsEqualTo(dock.Manager.Tabs(dock["c"]).Id);
    }

    [Test]
    public async Task A_float_dragged_by_its_title_over_a_strip_allocates_nothing_per_move_and_joins_that_strip()
    {
        var dock = Docked();
        dock.Manager.Float(dock["e"], 300f, 200f, 400f, 300f);
        dock.Ui.Settle();
        var mouse = dock.Drag(dock.Title(), DockView.CentreOf(dock.Tab("c")));

        var bytes = dock.Ui.WorstFrameBytes(new Wiggle(mouse, 2f), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert
            .That(dock.Manager.Tabs(dock["e"]).Id)
            .IsEqualTo(dock.Manager.Tabs(dock["c"]).Id);
    }

    [Test]
    public async Task A_torn_out_window_on_a_denser_screen_dragged_by_its_title_allocates_nothing_per_move()
    {
        var (dock, desktop) = DockTearOutTests.TornOut(windowDensity: 2f);
        var window = desktop.Opened[0];
        desktop.CursorPosition = new Vector2(1800f, 600f);
        var mouse = window.Ui.Hold(DockView.Title(window.Ui.Root));
        var pressed = mouse.Position;
        mouse.MoveBy(new Vector2(10f, 0f));

        var bytes = window.Ui.WorstFrameBytes(new Wiggle(mouse, 1f, dock.Ui), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(window.Position).IsEqualTo(new Vector2(1800f, 600f) - pressed);
    }

    [Test]
    public async Task A_tab_of_a_torn_out_window_dragged_over_a_root_indicator_allocates_nothing_per_move()
    {
        var (dock, desktop) = DockTearOutTests.TornOut();
        dock.Manager.DockInto(dock["c"], dock.Manager.Tabs(dock["a"]));
        var window = desktop.Opened[0];
        window.Ui.Settle();
        desktop.CursorPosition = new Vector2(1060f, 400f);
        var mouse = window.Ui.Hold(DockView.Tab(window.Ui.Root, "a"));
        mouse.MoveBy(new Vector2(10f, 0f));
        mouse.MoveBy(new Vector2(0f, 60f));

        var bytes = window.Ui.WorstFrameBytes(new Wiggle(mouse, 1f, dock.Ui), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(dock.Manager.ElementsAt(DockPosition.Right)).Contains(dock["a"]);
    }

    [Test]
    public async Task A_splitter_dragged_between_two_groups_allocates_nothing_per_move_and_commits_its_share()
    {
        var dock = DockView.SideBySide(
            DockDirection.Right,
            ("a", DockPosition.Left),
            ("b", DockPosition.Left),
            ("e", DockPosition.Right)
        );
        var split = await Assert
            .That(dock.Manager.Region(DockPosition.Center) as DockSplit)
            .IsNotNull();
        var mouse = dock.Ui.Hold(dock.Handles(nested: true)[0]);
        mouse.MoveBy(new Vector2(30f, 0f));

        var bytes = dock.Ui.WorstFrameBytes(new Wiggle(mouse, 2f), Move);
        mouse.Release();

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(dock.Manager.ShareOf(split)).IsGreaterThan(0.5f);
    }

    [Test]
    public async Task A_dock_resized_every_frame_allocates_nothing_keeping_its_floats_inside()
    {
        var dock = Docked();
        var window = dock.Manager.Float(dock["e"], 800f, 500f, 400f, 300f);
        dock.Ui.Settle();

        var bytes = dock.Ui.WorstFrameBytes(static d =>
        {
            d.View.Size = new Size(d.View.Size.Width == 900f ? 1000f : 900f, 700f);
            d.Frame();
        });

        await Assert.That(bytes).IsEqualTo(0);
        await Assert.That(window.X).IsLessThanOrEqualTo(600f);
    }
}
