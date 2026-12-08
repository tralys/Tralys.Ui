using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class CompositionTests
{
    [Test]
    public async Task A_callback_kept_past_its_components_unmount_cannot_reach_the_next_one_on_its_host()
    {
        var model = new Model();
        var log = new List<string>();
        var first = new Keeper();
        var second = new Keeper();
        using var driver = UiDriver.Render(ui =>
        {
            if (model.Count == 0)
                ui.Giver(name: "first", log: log, keeper: first);
            else if (model.Count == 2)
                ui.Giver(name: "second", log: log, keeper: second);
        });
        model.Count = 1;
        driver.Settle();
        model.Count = 2;
        driver.Settle();

        first.Callback.Invoke();
        second.Callback.Invoke();

        await Assert.That(log).IsEquivalentTo(["second"]);
    }

    [Test]
    public async Task A_component_its_caller_places_anew_moves_without_rendering_again()
    {
        var model = new Model { Name = "placed" };
        var place = new Model();
        using var driver = UiDriver.Render(ui =>
            ui.Label(model: model, margin: new Thickness(place.Count, 0, 0, 0))
        );

        place.Count = 12;
        driver.Settle();

        await Assert.That(driver.Stats.RendersOf<Label>()).IsEqualTo(0);
        await Assert.That(driver.GetText("placed").ViewBounds.X).IsEqualTo(12f);
    }

    [Test]
    public async Task Children_show_when_the_outlet_opens_and_unmount_when_it_closes()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Foldout(id: "panel"))
                ui.Text("inside");
        });
        await Assert.That(Texts(driver.Root, "inside")).IsEqualTo(0);

        driver.Click(driver.Get("panel"));
        await Assert.That(Texts(driver.Root, "inside")).IsEqualTo(1);

        driver.Click(driver.Get("panel"));
        await Assert.That(Texts(driver.Root, "inside")).IsEqualTo(0);
    }

    [Test]
    public async Task A_provided_value_rerenders_its_readers_and_withdrawing_it_falls_back()
    {
        var model = new Model { Count = 1 };
        using var driver = UiDriver.Render(ui => ui.Provider(model: model));
        await Assert.That(Nodes.Texts(driver.Get("reader"))).IsEquivalentTo(["1"]);

        model.Count = 2;
        driver.Frame();
        await Assert.That(driver.Stats.RendersOf<Reader>()).IsEqualTo(1);
        await Assert.That(Nodes.Texts(driver.Get("reader"))).IsEquivalentTo(["2"]);

        model.Count = -1;
        driver.Settle();
        await Assert.That(Nodes.Texts(driver.Get("reader"))).IsEquivalentTo(["-7"]);
    }

    [Test]
    public async Task Effects_run_after_layout_children_first_and_unmount_disposes_what_was_remembered()
    {
        var log = EffectParent.NewLog();
        var shown = new Model { On = true };
        using var driver = UiDriver.Render(ui =>
        {
            if (shown.On)
                ui.EffectParent(log: log);
        });

        await Assert.That(string.Join(", ", log.Lines)).IsEqualTo("child 10x10, parent 30x20");

        shown.On = false;
        driver.Settle();

        await Assert
            .That(string.Join(", ", log.Lines.Skip(2)))
            .IsEqualTo("child disposed, parent disposed");
    }

    [Test]
    public async Task An_effect_and_a_remembered_value_hanging_on_formatted_text_follow_each_change_of_it()
    {
        var model = new Model();
        var effects = new List<string>();
        var remembered = new List<string>();
        using var driver = UiDriver.Render(ui =>
        {
            var text = ui.Format($"n{model.Count}");
            ui.Effect(effects, text, static (log, dep, _) => log.Add(dep.ToString()));
            remembered.Add(ui.Remember(text, static dep => dep.ToString()));
        });

        model.Count = 1;
        driver.Settle();
        model.Count = 2;
        driver.Settle();

        await Assert.That(string.Join(" ", effects)).IsEqualTo("n0 n1 n2");
        await Assert.That(string.Join(" ", remembered)).IsEqualTo("n0 n1 n2");
    }

    [Test]
    public async Task Values_of_two_types_remembered_on_one_line_each_keep_their_own_type()
    {
        var counter = true;
        object? remembered = null;
        using var driver = UiDriver.Render(ui =>
        {
            remembered = counter ? Kept<Counter>(ui) : Kept<Log>(ui);
        });

        counter = false;
        driver.Rerender();

        await Assert.That(remembered).IsTypeOf<Log>();
    }

    [FramePath]
    static T Kept<T>(
        Ui ui,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
        where T : class, new() => ui.Remember(static () => new T(), file: file, line: line);

    [Test]
    public async Task Formatted_text_kept_in_state_or_provided_reads_as_written_in_later_renders()
    {
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var shown = ui.Format($"x{model.Count}");
            var kept = ui.State<TextValue>(ui.Format($"kept"));
            ui.Provide(TextReader.Key, ui.Format($"n{model.Count}"));
            using (ui.Box(direction: Direction.Column))
            {
                ui.Text(shown);
                ui.Text(kept.Value, id: "kept");
                ui.TextReader(id: "reader");
            }
        });

        model.Count = 12345;
        driver.Settle();

        await Assert.That(Nodes.Texts(driver.Get("kept"))).IsEquivalentTo(["kept"]);
        await Assert.That(Nodes.Texts(driver.Get("reader"))).IsEquivalentTo(["n12345"]);
    }

    [Test]
    public async Task A_key_of_a_nullable_reference_reads_its_null_fallback_until_a_provider_gives_it_a_value()
    {
        string? name = null;
        using var driver = UiDriver.Render(ui =>
        {
            if (name is not null)
                ui.Provide(NameReader.Key, name);
            ui.NameReader(id: "reader");
        });
        var unprovided = Nodes.Texts(driver.Get("reader"));

        name = "Ada";
        driver.Rerender();

        await Assert.That(unprovided).IsEquivalentTo(["none"]);
        await Assert.That(Nodes.Texts(driver.Get("reader"))).IsEquivalentTo(["Ada"]);
    }

    [Test]
    public async Task A_component_reading_the_key_it_provides_reads_the_one_above_before_providing_and_its_own_after()
    {
        var tag = 0;
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Nest(tag: tag))
                ui.Text(ui.Format($"inner {ui.Use(Nest.Depth)}"), id: "inner");
        });

        tag = 1;
        driver.Rerender();

        await Assert.That(driver.Get("level").Text.ToString()).IsEqualTo("level 0");
        await Assert.That(driver.Get("own").Text.ToString()).IsEqualTo("own 1");
        await Assert.That(driver.Get("inner").Text.ToString()).IsEqualTo("inner 1");
    }

    [Test]
    public async Task A_component_placing_children_that_faults_then_recovers_on_its_own_shows_its_callers_children_as_they_are_now()
    {
        var model = new Model();
        var child = "before";
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Shell(model: model))
                    ui.Text(child, id: "child");
            },
            onFault: static _ => { }
        );

        model.Count = Shell.Fails;
        driver.Settle();
        child = "after";
        driver.Rerender();
        model.Count = 0;
        driver.Settle();

        await Assert.That(driver.Get("child").Text.ToString()).IsEqualTo("after");
    }

    [Test]
    public async Task A_component_whose_faulted_render_dropped_its_outlet_places_none_of_its_callers_children_in_a_node_mounted_since()
    {
        var model = new Model();
        var child = "before";
        var extra = false;
        using var driver = UiDriver.Render(
            ui =>
            {
                if (extra)
                    using (ui.Box(id: "extra")) { }
                using (ui.Shell(model: model, dropsOutlet: true))
                    ui.Text(child, id: "child");
            },
            onFault: static _ => { }
        );

        model.Count = Shell.Fails;
        driver.Settle();
        extra = true;
        child = "after";
        driver.Rerender();
        var strays = Nodes.Texts(driver.Get("extra"));
        model.Count = 0;
        driver.Settle();

        await Assert.That(strays).IsEmpty();
        await Assert.That(driver.Get("child").Text.ToString()).IsEqualTo("after");
    }

    [Test]
    public async Task A_component_placing_its_callers_children_at_its_top_level_passes_the_callers_placement_to_whichever_comes_first()
    {
        var model = new Model { On = true };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start))
                ui.Pair(model: model, margin: new Thickness(10, 0, 0, 0), id: "first");
        });

        model.On = false;
        driver.Settle();

        var first = driver.Get("first");
        await Assert.That(first.Text.ToString()).IsEqualTo("B");
        await Assert.That(first.ViewBounds.X).IsEqualTo(10f);
    }

    [Test]
    public async Task An_effect_queued_by_a_component_its_owner_drops_in_the_same_update_does_not_run()
    {
        var model = new Model();
        var runs = new List<int>();
        var drop = false;
        using var driver = UiDriver.Render(ui =>
        {
            if (!drop)
                ui.RootFlipper(model: model, runs: runs);
        });

        drop = true;
        model.Count = 1;
        driver.Settle();

        await Assert.That(runs).IsEquivalentTo([0]);
    }

    [Test]
    public async Task A_size_read_through_a_ref_renders_its_reader_in_the_next_update_once_for_each_new_size()
    {
        var model = new Model { Count = 10 };
        var sizes = new List<Size>();
        using var driver = UiDriver.Render(ui =>
        {
            var box = ui.Ref();
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                using (ui.Box(width: model.Count, height: 10, nodeRef: box)) { }
                ui.Text(model.Name);
            }
            ui.SizeWatcher(target: box, sizes: sizes);
        });

        model.Name = "longer";
        driver.Settle();
        model.Count = 20;
        driver.Settle();

        await Assert
            .That(string.Join(" ", sizes.Select(static s => $"{s.Width}x{s.Height}")))
            .IsEqualTo("0x0 10x10 20x10");
    }

    static int Texts(Node node, string text)
    {
        var count = node.Kind == NodeKind.Text && node.Text.SequenceEqual(text) ? 1 : 0;
        foreach (var child in node.Children)
            count += Texts(child, text);
        return count;
    }
}

public readonly record struct FoldoutProps
{
    public int Tag { get; init; }
}

/// <summary>Shows its caller's children only while its own state says it's open.</summary>
[Children]
public sealed class Foldout : Component<FoldoutProps>
{
    protected override void Render(Ui ui, in FoldoutProps p)
    {
        var open = ui.State(false);
        using (ui.Box(direction: Direction.Column, width: 100, height: 40, onClick: open.Toggle()))
        {
            if (open.Value)
            {
                using (ui.Box())
                    ui.Children();
            }
        }
    }
}

public readonly record struct NestProps
{
    public int Tag { get; init; }
}

/// <summary>Shows the depth provided above it and provides one deeper to its caller's children.</summary>
[Children]
public sealed class Nest : Component<NestProps>
{
    public static readonly ContextKey<int> Depth = new("Depth", 0);

    protected override void Render(Ui ui, in NestProps p)
    {
        var depth = ui.Use(Depth);
        ui.Provide(Depth, depth + 1);
        using (ui.Box(direction: Direction.Column))
        {
            ui.Text(ui.Format($"level {depth}"), id: "level");
            ui.Text(ui.Format($"own {ui.Use(Depth)}"), id: "own");
            using (ui.Box())
                ui.Children();
        }
    }
}

public readonly record struct ShellProps
{
    public required Model Model { get; init; }

    public bool DropsOutlet { get; init; }
}

/// <summary>Places its caller's children in a box, and throws while its model's count is <see cref="Fails"/>: before
/// placing them, or once the box that held them is dropped.</summary>
[Children]
public sealed class Shell : Component<ShellProps>
{
    public const int Fails = 1;

    protected override void Render(Ui ui, in ShellProps p)
    {
        var fails = p.Model.Count == Fails;
        if (fails && !p.DropsOutlet)
            throw new InvalidOperationException("The shell failed.");
        using (ui.Box())
        {
            if (!fails)
                using (ui.Box())
                    ui.Children();
        }
        if (fails)
            throw new InvalidOperationException("The shell failed.");
    }
}

public readonly record struct PassthroughProps
{
    public int Tag { get; init; }
}

/// <summary>Places its caller's children at its own top level, in no node of its own.</summary>
[Children]
public sealed class Passthrough : Component<PassthroughProps>
{
    protected override void Render(Ui ui, in PassthroughProps p) => ui.Children();
}

public readonly record struct PairProps
{
    public required Model Model { get; init; }
}

/// <summary>Passes a Passthrough two texts, the first only while its model is on.</summary>
public sealed class Pair : Component<PairProps>
{
    protected override void Render(Ui ui, in PairProps p)
    {
        using (ui.Passthrough())
        {
            if (p.Model.On)
                ui.Text("A");
            ui.Text("B");
        }
    }
}

public readonly record struct ProviderProps
{
    public required Model Model { get; init; }
}

/// <summary>Provides its model's count while it is not negative, to a reader and a bystander.</summary>
public sealed class Provider : Component<ProviderProps>
{
    public static readonly ContextKey<int> Count = new("Count", -7);

    protected override void Render(Ui ui, in ProviderProps p)
    {
        var count = p.Model.Count;
        if (count >= 0)
            ui.Provide(Count, count);
        using (ui.Box())
        {
            ui.Reader(id: "reader");
            ui.Ticker(id: "bystander");
        }
    }
}

public readonly record struct ReaderProps
{
    public int Tag { get; init; }
}

public sealed class Reader : Component<ReaderProps>
{
    protected override void Render(Ui ui, in ReaderProps p)
    {
        using (ui.Box())
            ui.Text(ui.Format($"{ui.Use(Provider.Count)}"));
    }
}

public readonly record struct EffectParentProps
{
    public required ValueLog<(string Who, Size? Laid)> Log { get; init; }
}

/// <summary>Logs, from an effect, its box's size as laid out; its child does the same, and each one's remembered value
/// logs its disposal.</summary>
public sealed class EffectParent : Component<EffectParentProps>
{
    protected override void Render(Ui ui, in EffectParentProps p)
    {
        var log = p.Log;
        var box = ui.Ref();
        ui.Remember(log, static log => new Logged(log, "parent"));
        ui.Effect(log, box, static (log, box, cx) => log.Add(("parent", cx.BoundsOf(box).Size)));
        using (ui.Box(width: 30, height: 20, nodeRef: box))
            ui.EffectChild(log: log);
    }

    internal static ValueLog<(string Who, Size? Laid)> NewLog() =>
        new(static seen =>
            seen.Laid is { } size
                ? $"{seen.Who} {size.Width}x{size.Height}"
                : $"{seen.Who} disposed"
        );

    internal sealed class Logged(ValueLog<(string Who, Size? Laid)> log, string who) : IDisposable
    {
        public void Dispose() => log.Add((who, null));
    }
}

public sealed class EffectChild : Component<EffectParentProps>
{
    protected override void Render(Ui ui, in EffectParentProps p)
    {
        var box = ui.Ref();
        ui.Remember(p.Log, static log => new EffectParent.Logged(log, "child"));
        ui.Effect(p.Log, box, static (log, box, cx) => log.Add(("child", cx.BoundsOf(box).Size)));
        using (ui.Box(width: 10, height: 10, nodeRef: box)) { }
    }
}

public readonly record struct TextReaderProps
{
    public int Tag { get; init; }
}

/// <summary>Shows the text provided under its key.</summary>
public sealed class TextReader : Component<TextReaderProps>
{
    public static readonly ContextKey<TextValue> Key = new("ProvidedText", "");

    protected override void Render(Ui ui, in TextReaderProps p) => ui.Text(ui.Use(Key));
}

public readonly record struct NameReaderProps
{
    public int Tag { get; init; }
}

public sealed class NameReader : Component<NameReaderProps>
{
    public static readonly ContextKey<string?> Key = new("Name", null);

    protected override void Render(Ui ui, in NameReaderProps p) => ui.Text(ui.Use(Key) ?? "none");
}

public readonly record struct RootFlipperProps
{
    public required Model Model { get; init; }

    public required List<int> Runs { get; init; }
}

/// <summary>Logs each count it renders from an effect, and swaps its root node as the count leaves 0.</summary>
public sealed class RootFlipper : Component<RootFlipperProps>
{
    protected override void Render(Ui ui, in RootFlipperProps p)
    {
        var count = p.Model.Count;
        ui.Effect(p.Runs, count, static (runs, count, _) => runs.Add(count));
        if (count == 0)
            using (ui.Box(width: 10, height: 10)) { }
        else
            ui.Text("flipped");
    }
}

public readonly record struct SizeWatcherProps
{
    public required NodeRef Target { get; init; }

    public required List<Size> Sizes { get; init; }
}

/// <summary>Records each size it reads from its target's ref.</summary>
public sealed class SizeWatcher : Component<SizeWatcherProps>
{
    protected override void Render(Ui ui, in SizeWatcherProps p) => p.Sizes.Add(p.Target.Size);
}
