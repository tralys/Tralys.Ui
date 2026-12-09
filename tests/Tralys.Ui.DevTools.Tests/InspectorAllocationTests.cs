using System.Numerics;
using Tralys.Ui.Testing;

namespace Tralys.Ui.DevTools.Tests;

public sealed class InspectorAllocationTests
{
    [Test]
    public async Task An_inspector_beside_an_idle_target_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui => ui.Dial(gauge: gauge));
        using var host = Host.Over(app, gauge);
        host.Inspector.Selected = app.GetText("tick 0");

        var bytes = app.WorstFrameBytes(host, static (d, h) => h.Frame(d));

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task An_inspector_following_a_target_that_rerenders_remounts_and_repaints_every_frame_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui => ui.Dial(gauge: gauge));
        using var host = Host.Over(app, gauge);
        host.Inspector.Selected = app.GetText("tick 0");
        host.Inspector.Selected = app.Get<Meter>();
        host.Inspector.Model.Watch("Level");
        host.Inspector.Model.Watching = true;

        var bytes = app.WorstFrameBytes(
            host,
            static (d, h) =>
            {
                h.Gauge.Level = (h.Gauge.Level + 1f) % 40f;
                h.Gauge.Tick++;
                h.Gauge.Extra = !h.Gauge.Extra;
                h.Frame(d);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(host.Inspector.Model.WatchCount).IsGreaterThan(0);
        await Assert.That(host.Inspector.Model.Flashes.Length).IsGreaterThan(0);
    }

    [Test]
    public async Task An_inspector_following_an_optional_text_prop_that_changes_every_frame_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui => ui.Remark(text: ui.Format($"tick {gauge.Tick}")));
        using var host = Host.Over(app, gauge);
        host.Inspector.Selected = app.Get<Remark>();

        var bytes = app.WorstFrameBytes(
            host,
            static (d, h) =>
            {
                h.Gauge.Tick++;
                h.Frame(d);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task An_inspector_showing_a_selected_boxs_gaps_and_environment_as_its_items_come_and_go_every_frame_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui => ui.Dial(gauge: gauge));
        using var host = Host.Over(app, gauge);
        host.Inspector.Selected = app.Get<Dial>();
        var revision = host.Inspector.Model.GapRevision;

        var bytes = app.WorstFrameBytes(
            host,
            static (d, h) =>
            {
                h.Gauge.Extra = !h.Gauge.Extra;
                h.Frame(d);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(host.Inspector.Model.GapRevision - revision).IsGreaterThan(100);
        await Assert.That(host.Inspector.Model.SelectedEnvironment).IsNotNull();
    }

    [Test]
    public async Task Hovering_pressing_and_wheeling_across_the_panel_every_frame_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui => ui.Dial(gauge: gauge));
        using var host = Host.Over(app, gauge);
        host.Inspector.Selected = app.Get<Meter>();
        var sweep = new Sweep(host);

        var bytes = app.WorstFrameBytes(sweep, static (d, s) => s.Step(d));

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(sweep.Taken).IsGreaterThan(0);
    }

    [Test]
    public async Task Marking_a_node_a_turned_clip_cuts_as_it_repaints_every_frame_allocates_nothing()
    {
        var gauge = new Gauge();
        using var app = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, padding: new Thickness(60)))
            using (
                ui.Box(
                    width: 100,
                    height: 100,
                    overflow: Overflow.Clip,
                    transform: Transform.Rotate(45)
                )
            )
                ui.Meter(
                    level: gauge.Level,
                    position: Position.Absolute,
                    left: 80,
                    top: 50,
                    id: "meter"
                );
        });
        using var host = Host.Over(app, gauge);
        var inspector = host.Inspector;
        inspector.KeyDown(Key.C, ModifierKeys.Control | ModifierKeys.Shift, repeat: false);
        inspector.KeyUp(Key.C, ModifierKeys.Control | ModifierKeys.Shift);
        inspector.PointerMove(
            Pointer.Mouse,
            app.CentreOf(app.Get("meter")),
            MouseButtons.None,
            false,
            default,
            default
        );

        var bytes = app.WorstFrameBytes(
            host,
            static (d, h) =>
            {
                h.Gauge.Level = (h.Gauge.Level + 1f) % 40f;
                h.Frame(d);
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(inspector.Model.Flashes.Length).IsGreaterThan(0);
        await Assert
            .That(
                DrawCommandStream
                    .Of(inspector.View)
                    .Commands.Count(static c => c.Name == "clip path")
            )
            .IsGreaterThan(0);
    }

    sealed class Sweep
    {
        readonly Host _host;
        readonly Vector2[] _points;
        int _tick;

        public Sweep(Host host)
        {
            _host = host;
            var points = new List<Vector2>();
            for (var y = 10f; y < 600f; y += 30f)
            for (var x = 810f; x < 800f + Inspector.PanelWidth; x += 60f)
                points.Add(new Vector2(x, y));
            _points = [.. points];
        }

        public int Taken { get; private set; }

        public void Step(UiDriver app)
        {
            var inspector = _host.Inspector;
            var at = _points[_tick % _points.Length];
            var time = TimeSpan.FromSeconds(_tick++);
            inspector.PointerMove(Pointer.Mouse, at, MouseButtons.None, false, default, time);
            if (inspector.PointerDown(Pointer.Mouse, at, MouseButton.Left, default, time))
                Taken++;
            inspector.PointerUp(Pointer.Mouse, at, MouseButton.Left, default, time);
            inspector.Wheel(at, new Vector2(0f, _tick % 2 == 0 ? -1f : 1f), default);
            _host.Frame(app);
        }
    }

    sealed class Host : IDisposable
    {
        readonly HeadlessRecorder _recorder = new();

        Host(Inspector inspector, Gauge gauge)
        {
            Inspector = inspector;
            Gauge = gauge;
        }

        public Inspector Inspector { get; }

        public Gauge Gauge { get; }

        public static Host Over(UiDriver app, Gauge gauge)
        {
            var inspector = new Inspector(app.View, new TestHost());
            inspector.Resize(new Size(800f + Inspector.PanelWidth, 600f));
            app.Settle();
            return new Host(inspector, gauge);
        }

        public void Frame(UiDriver app)
        {
            app.Frame();
            Inspector.Update();
            _recorder.Record(Inspector);
        }

        public void Dispose() => Inspector.Dispose();
    }
}
