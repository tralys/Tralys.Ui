using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class AllocationTests
{
    static readonly TestTexture Art = new(48, 24);

    [Test]
    public async Task A_rerender_laid_out_and_drawn_allocates_nothing()
    {
        var models = new Model[20];
        for (var i = 0; i < models.Length; i++)
            models[i] = new Model { Name = "row" };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, gap: 2))
            {
                for (var i = 0; i < models.Length; i++)
                {
                    using (ui.Box(gap: 4, key: i))
                    {
                        ui.Label(model: models[i]);
                        ui.CountLabel(model: models[i]);
                    }
                }
            }
        });

        var bytes = driver.WorstFrameBytes(
            models,
            static (d, m) =>
            {
                m[0].Count++;
                m[1].Count += 1000;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task An_effect_hanging_on_formatted_text_that_changes_each_frame_allocates_nothing()
    {
        var model = new Model();
        var runs = new Model();
        using var driver = UiDriver.Render(ui =>
            ui.Effect(runs, ui.Format($"n{model.Count}"), static (r, _, _) => r.Count++)
        );

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Mounting_a_component_that_takes_its_host_again_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            if ((model.Count & 1) == 0)
                ui.Flip(value: true);
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Hiding_and_showing_a_component_that_reads_whether_it_shows_allocates_nothing()
    {
        var model = new Model();
        var shown = new Seen<bool>();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(hidden: (model.Count & 1) == 1))
                ui.ShownProbe(seen: shown);
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Focus_moving_between_nodes_inside_a_component_that_reads_it_allocates_nothing()
    {
        var focused = new Seen<string?>();
        using var driver = UiDriver.Render(ui => ui.FocusedProbe(seen: focused));

        var bytes = driver.WorstFrameBytes(
            driver,
            static (d, _) =>
            {
                d.Tab();
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_custom_layout_hiding_and_placing_its_children_in_turn_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            using (
                ui.Layout(
                    algorithm: CustomLayoutTests.FirstThatFits.Instance,
                    state: 0,
                    width: (model.Count & 1) == 0 ? 300 : 100
                )
            )
            {
                using (ui.Box(width: 200, height: 20, focusable: true)) { }
                using (ui.Box(width: 50, height: 20, focusable: true)) { }
            }
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Fading_a_layer_and_a_fade_over_a_fade_over_a_single_primitive_patches_the_frame_and_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var opacity = 0.2f + model.Count % 7 * 0.1f;
            using (ui.Box(gap: 4))
            {
                using (ui.Box(opacity: opacity, background: Color.FromRgb(90, 90, 90)))
                    ui.Text("layered");
                using (ui.Box(width: 20, height: 20, opacity: opacity))
                using (ui.Box(width: 15, height: 15, opacity: 0.7f))
                using (ui.Box(width: 10, height: 10, background: Color.FromRgb(90, 90, 90))) { }
            }
        });
        var rebuilt = new Counter();

        var bytes = driver.WorstFrameBytes(
            (model, rebuilt),
            static (d, f) =>
            {
                f.model.Count++;
                d.Frame();
                f.rebuilt.Value += d.Stats.DrawListRebuilt ? 1 : 0;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(rebuilt.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_clipping_box_and_a_gradient_box_resized_every_frame_at_a_fractional_scale_allocate_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(
            ui =>
            {
                var n = model.Count;
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    using (
                        ui.Box(
                            width: 120 + n % 16,
                            height: 40,
                            radius: 8,
                            overflow: Overflow.Clip,
                            background: Color.FromRgb(40, 40, 40)
                        )
                    )
                    using (ui.Box(width: 200, height: 40, background: Color.FromRgb(90, 90, 90)))
                    { }
                    using (
                        ui.Box(
                            background: Ramp,
                            border: new Border(2, Color.FromRgb(200, 200, 200)),
                            radius: 6,
                            padding: 3,
                            shadow: new BoxShadow(0, 2, 6, 0, Color.FromArgb(128, 0, 0, 0)),
                            id: "framed"
                        )
                    )
                    using (
                        ui.Box(
                            width: 220 + n % 40,
                            height: 12,
                            background: Color.FromRgb(60, 160, 90)
                        )
                    ) { }
                }
            },
            scale: 1.25f
        );

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert
            .That(driver.Get("framed").Bounds.Width)
            .IsEqualTo(230f + model.Count % 40)
            .Within(0.5f);
    }

    static readonly Paint Ramp = Paint.Linear(
        new GradientStops([
            new ColorStop(0f, Color.FromRgb(30, 60, 160)),
            new ColorStop(1f, Color.FromRgb(160, 60, 30)),
        ]),
        new Vector2(0f, 0.5f),
        new Vector2(1f, 0.5f)
    );

    [Test]
    public async Task Posts_from_a_worker_and_the_ui_thread_every_frame_run_on_the_ui_thread_in_the_next_update_and_allocate_nothing()
    {
        using var driver = UiDriver.Render(static ui => ui.Text("posts"));
        using var posts = new Posts(driver.View.Context.Dispatcher);
        var worker = new Thread(posts.Work) { IsBackground = true };
        worker.Start();

        long bytes;
        try
        {
            bytes = driver.WorstFrameBytes(posts, static (d, p) => p.Frame(d));
        }
        finally
        {
            posts.Stop();
            worker.Join();
        }

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(posts.Misplaced).IsEqualTo(0);
        await Assert.That(posts.WorkerRuns).IsEqualTo(posts.Frames);
        await Assert.That(posts.UiRuns).IsEqualTo(posts.Frames);
    }

    [Test]
    public async Task A_tick_posted_for_later_waits_without_work_runs_once_when_due_and_allocates_nothing()
    {
        using var driver = UiDriver.Render(static ui => ui.Text("later"));
        var ticks = new Ticks();

        var bytes = driver.WorstFrameBytes(
            ticks,
            static (d, t) =>
            {
                var context = d.View.Context;
                var ran = t.Ran;
                context.Dispatcher.PostAt(
                    context.Now + TimeSpan.FromSeconds(0.025),
                    Callback.Of(t, static t => t.Ran++)
                );
                d.Frame();
                t.Wrong += t.Ran == ran && !d.View.HasWork ? 0 : 1;
                d.Frame();
                d.Frame();
                t.Wrong += t.Ran == ran + 1 ? 0 : 1;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(ticks.Wrong).IsEqualTo(0);
    }

    [Test]
    public async Task Handles_read_written_and_called_back_through_allocate_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var count = ui.State(0);
            var box = ui.Ref();
            var scroll = ui.ScrollHandle();
            using (ui.Box(direction: Direction.Column, gap: 4))
            {
                using (
                    ui.Box(
                        width: 40,
                        height: 20,
                        onClick: Callback.Of(model, count, static (m, c) => c.Value = m.Count),
                        id: "box"
                    )
                ) { }
                using (ui.Box(overflow: Overflow.ScrollY, height: 30, scroll: scroll))
                using (ui.Box(height: 40 + count.Value % 3, nodeRef: box)) { }
                ui.Text(ui.Format($"{box.Bounds.Height}{scroll.Offset.Y}{count.Peek}"));
            }
        });
        var target = driver.Get("box");

        var bytes = driver.WorstFrameBytes(
            (Model: model, Target: target),
            static (d, s) =>
            {
                s.Model.Count++;
                d.Click(s.Target, settle: false);
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_new_node_allocates_only_itself()
    {
        _ = new Node(NodeKind.Image);
        _ = RuntimeHelpers.GetUninitializedObject(typeof(Node));

        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = RuntimeHelpers.GetUninitializedObject(typeof(Node));
        var shell = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        _ = new Node(NodeKind.Box);
        var box = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        _ = new Node(NodeKind.Image);
        var image = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That((box, image)).IsEqualTo((shell, shell));
    }

    [Test]
    public async Task A_box_turned_a_quarter_further_every_frame_relays_out_what_follows_and_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Row, align: Align.Start))
            {
                using (
                    ui.Box(
                        width: 60,
                        height: 20,
                        quarterTurns: model.Count % 4,
                        background: Color.FromRgb(200, 60, 40)
                    )
                ) { }
                using (
                    ui.Box(
                        width: 20,
                        height: 20,
                        background: Color.FromRgb(60, 60, 200),
                        id: "after"
                    )
                ) { }
            }
        });
        var wrong = new Counter();

        var bytes = driver.WorstFrameBytes(
            (model, after: driver.Get("after"), wrong),
            static (d, t) =>
            {
                t.model.Count++;
                d.Frame();
                if (t.after.ViewBounds.X != (t.model.Count % 2 == 0 ? 60 : 20))
                    t.wrong.Value++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(wrong.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_bar_redrawn_every_frame_from_a_gradient_row_another_bar_holds_is_patched_in_place_and_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, gap: 4))
            {
                ui.Canvas(
                    state: new Bar(model, Toggles: false),
                    draw: Bar.Draw,
                    width: 100,
                    height: 10
                );
                ui.Canvas(
                    state: new Bar(model, Toggles: true),
                    draw: Bar.Draw,
                    width: 100,
                    height: 10
                );
            }
        });
        var wrong = new Counter();

        var bytes = driver.WorstFrameBytes(
            (model, wrong),
            static (d, f) =>
            {
                f.model.Count++;
                d.Frame();
                if (d.Stats.DrawListRebuilt || d.Stats.Paints != 1)
                    f.wrong.Value++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(wrong.Value).IsEqualTo(0);
    }

    [Test]
    public async Task Changing_nullable_style_and_placement_values_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui => ui.Drift(model: model));

        var bytes = driver.WorstFrameBytes(
            model,
            static (d, m) =>
            {
                m.Count = (m.Count + 1) % 4;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_z_index_flipped_every_frame_lifts_the_earlier_box_over_the_overlap_while_raised_and_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(width: 200, height: 200))
            {
                using (
                    ui.Box(
                        position: Position.Absolute,
                        left: 0,
                        top: 0,
                        width: 100,
                        height: 100,
                        zIndex: model.Count % 2,
                        background: Color.FromRgb(200, 60, 60),
                        id: "earlier"
                    )
                ) { }
                using (
                    ui.Box(
                        position: Position.Absolute,
                        left: 50,
                        top: 50,
                        width: 100,
                        height: 100,
                        background: Color.FromRgb(60, 60, 200),
                        id: "later"
                    )
                ) { }
            }
        });
        var wrong = new Counter();

        var bytes = driver.WorstFrameBytes(
            (model, earlier: driver.Get("earlier"), later: driver.Get("later"), wrong),
            static (d, h) =>
            {
                h.model.Count++;
                d.Frame();
                var raised = h.model.Count % 2 == 1;
                if (d.View.HitTest(new Vector2(75, 75)) != (raised ? h.earlier : h.later))
                    h.wrong.Value++;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(wrong.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_clock_reader_rendering_again_as_each_second_turns_allocates_nothing()
    {
        var clock = new ManualClock(
            new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.FromHours(-5)),
            ManualClock.Eastern
        );
        var probe = new ClockProbe();
        using var driver = UiDriver.Render(
            ui => ui.ClockFace(granularity: TimeSpan.FromSeconds(1), probe: probe),
            context: c => c.Time = clock
        );
        var renders = probe.Renders;

        var bytes = driver.WorstFrameBytes(
            clock,
            static (d, c) =>
            {
                c.Advance(TimeSpan.FromMilliseconds(250));
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(probe.Renders).IsGreaterThan(renders);
    }

    [Test]
    public async Task A_canvas_stroking_dashing_clipping_shadowing_and_painting_images_every_frame_allocates_nothing()
    {
        var model = new Model();
        var sketch = new Sketch(model);
        using var driver = UiDriver.Render(ui =>
            ui.Canvas(state: sketch, draw: Sketch.Draw, width: 300, height: 200)
        );

        var bytes = driver.WorstFrameBytes(
            model,
            static (d, m) =>
            {
                m.Count = (m.Count + 1) % 40;
                d.Frame();
            }
        );
        var list = new DrawList(new GradientRampAtlas());
        driver.View.Render(list);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(list.Layers.Length).IsEqualTo(3);
    }

    static readonly Vector2[] OverSketch = [new(12, 82), new(40, 100), new(15, 40), new(115, 25)];

    [Test]
    public async Task A_pointer_moving_over_a_canvas_its_paths_and_clips_every_frame_allocates_nothing()
    {
        var sketch = new Sketch(new Model());
        using var driver = UiDriver.Render(ui =>
            ui.Canvas(state: sketch, draw: Sketch.Draw, width: 300, height: 200)
        );

        var bytes = driver.WorstFrameBytes(
            new Counter(),
            static (d, moves) =>
            {
                d.Hover(OverSketch[moves.Value++ % OverSketch.Length], settle: false);
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_size_class_flipping_every_frame_renders_its_reader_and_tells_its_listener_each_time_and_allocates_nothing()
    {
        using var driver = SizeClassTests.Mount(null, 1000, 560);
        var missed = new Counter();
        var told = new Counter();
        driver.View.SizeClassChanged += (_, _) => told.Value++;

        var bytes = driver.WorstFrameBytes(
            (Missed: missed, Told: told),
            static (d, s) =>
            {
                var before = s.Told.Value;
                d.View.Size = new Size(1000, d.View.Size.Height == 400f ? 560 : 400);
                d.Frame();
                s.Missed.Value +=
                    d.Stats.RendersOf<ClassReader>() == 1 && s.Told.Value == before + 1 ? 0 : 1;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(missed.Value).IsEqualTo(0);
    }

    [Test]
    public async Task An_image_moving_to_another_array_layer_every_frame_rebuilds_the_frame_and_allocates_nothing()
    {
        var texture = new MovingLayer(new TestTextureArray(24, 24, layers: 2));
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
                ui.Image(texture);
        });
        var missed = new Counter();

        var bytes = driver.WorstFrameBytes(
            (Texture: texture, Missed: missed),
            static (d, s) =>
            {
                s.Texture.Layer ^= 1;
                d.Frame();
                s.Missed.Value += d.Stats.DrawListRebuilt ? 0 : 1;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(missed.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_custom_layout_rescaling_and_spreading_its_children_over_a_new_height_every_frame_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var count = model.Count;
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            using (
                ui.Layout(
                    algorithm: CustomLayoutTests.Spread.Instance,
                    state: 1f + count % 3 * 0.5f,
                    height: 150 + count % 50
                )
            )
            {
                using (ui.Box(width: 20, height: 10)) { }
                using (ui.Box(width: 30, height: 20, id: "last")) { }
            }
        });
        var stayed = new Counter();

        var bytes = driver.WorstFrameBytes(
            (model, last: driver.Get("last"), stayed),
            static (d, m) =>
            {
                var at = m.last.ViewBounds.Y;
                m.model.Count++;
                d.Frame();
                m.stayed.Value += m.last.ViewBounds.Y == at ? 1 : 0;
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(stayed.Value).IsEqualTo(0);
    }

    [Test]
    public async Task A_centred_box_aligned_by_its_texts_baseline_and_resized_every_frame_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Baseline))
            {
                ui.Text("plain");
                using (ui.Box(height: 30 + model.Count % 20, align: Align.Center))
                    ui.Text("centred");
            }
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_depth_provided_anew_every_frame_through_nested_readers_that_provide_it_again_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            ui.Provide(Nest.Depth, model.Count % 4);
            using (ui.Nest())
            using (ui.Nest())
                ui.Text(ui.Format($"{ui.Use(Nest.Depth)}"));
        });

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task Images_changing_source_and_a_skin_swapped_every_frame_allocate_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(gap: 4))
                {
                    ui.Image(
                        model.Count % 2 == 0 ? "icon" : "missing",
                        fit: ObjectFit.Contain,
                        width: 40,
                        height: 40
                    );
                    ui.Image(
                        (model.Count % 3) switch
                        {
                            0 => "layer 0",
                            1 => "layer 1",
                            _ => "icon",
                        }
                    );
                    ui.Image(Art, slice: new NineSlice(new Thickness(8)), width: 60, height: 30);
                    ui.Switch(value: true);
                }
            },
            textures: new CountingTextures()
        );
        var swap = new SkinSwap(
            model,
            new Skin([new(SkinPart.ToggleTrackOn, new SkinPartImage(Art, new Thickness(8)))])
        );

        var bytes = driver.WorstFrameBytes(
            swap,
            static (d, s) =>
            {
                d.View.Context.Skin = d.View.Context.Skin is null ? s.Skin : null;
                s.Model.Count++;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    [Test]
    public async Task A_sliced_image_resized_and_a_sprite_stepping_its_frames_every_frame_allocate_nothing()
    {
        var model = new Model();
        var textures = new Sheets();
        using var driver = UiDriver.Render(
            ui =>
            {
                var n = model.Count;
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 4))
                {
                    ui.Image(
                        "panel",
                        slice: new NineSlice(new Thickness(48), 0.5f, SliceFill.Tile, 0.5f),
                        width: 200 + n % 40,
                        height: 120 + n % 24,
                        id: "panel"
                    );
                    ui.Image(
                        "sheet",
                        fit: ObjectFit.Fill,
                        sourceRect: new Rect(n % 8 * 64, 0, 64, 64),
                        width: 96,
                        height: 96
                    );
                }
            },
            scale: 1.25f,
            textures: textures
        );
        var asked = textures.Asked;

        var bytes = driver.WorstFrameBytes(model, Frames.Bump);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(textures.Asked).IsEqualTo(asked);
        var panel = driver.Get("panel").Bounds;
        await Assert.That(panel.Width).IsEqualTo(200f + model.Count % 40).Within(0.5f);
        await Assert.That(panel.Height).IsEqualTo(120f + model.Count % 24).Within(0.5f);
    }

    [Test]
    public async Task A_faulted_component_under_a_theme_swapped_every_10_frames_allocates_nothing()
    {
        var model = new Model();
        using var driver = UiDriver.Render(
            ui => ui.Thrower(model: model),
            onFault: static _ => { }
        );
        model.Count = 1;
        driver.Settle();

        var bytes = driver.WorstFrameBytes(
            new Counter(),
            static (d, frames) =>
            {
                if (++frames.Value % 10 == 0)
                    d.View.Context.Theme =
                        d.View.Context.Theme == Themes.Dark ? Themes.Light : Themes.Dark;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
    }

    sealed class Ticks
    {
        public int Ran;
        public int Wrong;
    }

    sealed record SkinSwap(Model Model, Skin Skin);

    sealed class Sheets : ITextureProvider
    {
        static readonly TestTexture Panel = new(128, 128);
        static readonly TestTexture Sheet = new(512, 320);

        public int Asked;

        public RenderTexture? Resolve(string source)
        {
            Asked++;
            return source == "sheet" ? Sheet : Panel;
        }
    }

    sealed class Posts(Dispatcher dispatcher) : IDisposable
    {
        readonly SemaphoreSlim _go = new(0);
        readonly SemaphoreSlim _posted = new(0);
        readonly int _uiThread = Environment.CurrentManagedThreadId;
        volatile bool _stopping;

        public int Frames;
        public int WorkerRuns;
        public int UiRuns;
        public int Misplaced;

        public void Frame(UiDriver driver)
        {
            _go.Release();
            _posted.Wait();
            dispatcher.Post((this, Frames), static s => s.Item1.RanFromUi(s.Item2));
            if (WorkerRuns != Frames || UiRuns != Frames)
                Misplaced++;
            Frames++;
            driver.Frame();
            if (WorkerRuns != Frames || UiRuns != Frames)
                Misplaced++;
        }

        public void Work()
        {
            while (true)
            {
                _go.Wait();
                if (_stopping)
                    return;
                dispatcher.Post(this, static p => p.RanFromWorker());
                _posted.Release();
            }
        }

        public void Stop()
        {
            _stopping = true;
            _go.Release();
        }

        void RanFromWorker()
        {
            if (Environment.CurrentManagedThreadId != _uiThread)
                Misplaced++;
            WorkerRuns++;
        }

        void RanFromUi(int frame)
        {
            if (Environment.CurrentManagedThreadId != _uiThread || frame != UiRuns)
                Misplaced++;
            UiRuns++;
        }

        public void Dispose()
        {
            _go.Dispose();
            _posted.Dispose();
        }
    }
}

internal sealed class Sketch(Model model)
{
    static readonly Color Ink = Color.FromRgb(230, 230, 230);
    static readonly Color Fill = Color.FromRgb(200, 80, 40);
    static readonly Color Shade = Color.FromArgb(140, 0, 0, 0);
    static readonly DashArray Dashes = new(3f, 2f);
    static readonly TestTexture Art = new(48, 24);
    static readonly Paint Glow = Paint.Radial(
        new GradientStops([
            new ColorStop(0f, Color.FromRgb(240, 200, 60)),
            new ColorStop(1f, Color.FromRgb(40, 60, 200)),
        ]),
        new Vector2(0.5f, 0.5f),
        new Vector2(0.5f, 0.5f)
    );
    static readonly Paint Pattern = Paint.FromImage(new PaintImage(Art));

    readonly PathBuilder _ring = new();
    readonly PathBuilder _route = new();
    readonly PathBuilder _oval = new();
    readonly PathBuilder _notched = new();

    Model Model => model;

    public static readonly CanvasDraw<Sketch> Draw = static (dc, s, info) =>
    {
        var n = s.Model.Count;
        var k = n % 8;

        var ring = s._ring;
        ring.Clear();
        ring.AddEllipse(new Rect(10, 10, 60 + k, 60));
        ring.AddRectangle(new Rect(30, 30, 20, 20));
        dc.DrawPath(ring, Fill, new Pen(Ink, 1 + n % 4, PenLineJoin.Round));

        var route = s._route;
        route.Clear();
        route.MoveTo(new Vector2(90, 10));
        route.LineTo(new Vector2(140, 40 + k));
        route.LineTo(new Vector2(190, 10));
        route.LineTo(new Vector2(240, 40));
        dc.DrawPath(
            route,
            default,
            new Pen(Ink, 2, PenLineJoin.Round, PenLineCap.Round, PenLineCap.Round)
            {
                DashArray = Dashes,
                DashOffset = n % 5,
                DashCap = PenLineCap.Round,
            }
        );

        var oval = s._oval;
        oval.Clear();
        oval.AddEllipse(new Rect(10, 80, 60, 40));
        dc.PushClip(oval);
        dc.DrawRectangle(Fill, new Rect(10, 80, 20 + k * 5, 40));
        dc.Pop();

        var notched = s._notched;
        notched.Clear();
        notched.MoveTo(new Vector2(80, 80));
        notched.LineTo(new Vector2(140, 80));
        notched.LineTo(new Vector2(140, 90));
        notched.ArcTo(new Vector2(140, 110), new Vector2(10, 10), 0, false, false);
        notched.LineTo(new Vector2(140, 120));
        notched.LineTo(new Vector2(80, 120));
        notched.Close();
        dc.PushClip(notched);
        dc.DrawRectangle(Glow, new Rect(80, 80, 20 + k * 5, 40));
        dc.Pop();

        dc.PushClip(new Rect(150, 80, 60, 40), new CornerRadius(8));
        dc.DrawRectangle(Fill, new Rect(150, 80, 20 + k * 5, 40));
        dc.Pop();

        var box = new Rect(220, 80, 60, 40);
        var radius = new CornerRadius(2 + k);
        dc.DrawBoxShadow(box, radius, new BoxShadow(2, 3, 6, 1, Shade));
        dc.DrawBox(box, radius, new Thickness(1), Fill, Ink);
        dc.DrawBoxShadow(box, radius, new BoxShadow(0, 1, 4, 0, Shade, IsInset: true));

        dc.DrawImage(
            Art,
            new Rect(10, 130, 60 + k * 4, 50),
            new Rect(0, 0, 48, 24),
            new NineSlice(new Thickness(8), 1f, SliceFill.Tile)
        );
        dc.DrawRectangle(Glow, new Rect(150, 130, 40 + k * 4, 50));
        dc.DrawRectangle(Pattern, new Rect(220, 130, 40 + k * 4, 50));
    };
}

public readonly record struct DriftProps
{
    public required Model Model { get; init; }
}

public sealed class Drift : Component<DriftProps>
{
    protected override void Render(Ui ui, in DriftProps p)
    {
        var step = p.Model.Count + 1;
        using (ui.Box(letterSpacing: step))
        using (
            ui.Box(
                shrink: step,
                opacity: 1f / step,
                transformOrigin: new System.Numerics.Vector2(step, 0)
            )
        )
            ui.Text("drift", underline: step % 2 == 0);
    }
}

/// <summary>A bar filled from a gradient it shares with every other bar, as long as its value: half full, or, when it
/// toggles, a quarter or three quarters by its model's count.</summary>
internal readonly record struct Bar(Model Model, bool Toggles)
{
    static readonly Paint Fill = Paint.Linear(
        new GradientStops([
            new ColorStop(0f, Color.FromRgb(240, 200, 60)),
            new ColorStop(1f, Color.FromRgb(200, 60, 40)),
        ]),
        new Vector2(0f, 0.5f),
        new Vector2(1f, 0.5f)
    );

    public static readonly CanvasDraw<Bar> Draw = static (dc, bar, info) =>
    {
        var value =
            !bar.Toggles ? 0.5f
            : bar.Model.Count % 2 == 0 ? 0.25f
            : 0.75f;
        dc.DrawRectangle(Fill, new Rect(0, 0, info.Size.Width * value, info.Size.Height));
    };
}
