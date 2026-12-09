using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class AnalyzerTests
{
    [Test]
    public async Task A_ui_model_is_made_by_ui_model_and_keeps_nothing_over_itself_past_the_mount()
    {
        const string source =
            Preamble
            + """
                public sealed class Feed
                {
                    public event Action? Changed;

                    public void Subscribe(Action run) => Changed?.Invoke();
                }

                public static class Feeds
                {
                    public static readonly Feed Shared = new();
                }

                public sealed class Row : UiModel
                {
                    [ThreadStatic]
                    static System.Collections.Generic.Stack<Row>? s_spare;

                    readonly Callback _kept;
                    Callback? _lazy;
                    public int Count;

                    public Row()
                    {
                        _kept = Callback.Of(this, static r => r.Count++);
                        Feeds.Shared.Subscribe(static () => { });
                        Feeds.Shared.Changed += Bump;
                    }

                    public Callback Fresh => Callback.Of(this, static r => r.Count++);

                    public Callback Lazy => _lazy ??= Callback.Of(this, static r => r.Count++);

                    public Callback Armed { get; private set; }

                    public void Arm() => Armed = Callback.Of(this, static r => r.Count++);

                    static void Bump() { }

                    public static void Tick(Dispatcher dispatcher, Row model)
                    {
                        dispatcher.Post(model, static m => m.Count++);
                        dispatcher.Post(model.Fresh);
                    }
                }

                public sealed class Held(Callback held) : UiModel
                {
                    public int Count;

                    public Held() : this(default) { }

                    public void Arm() => held = Callback.Of(this, static h => h.Count++);
                }

                public sealed class RowView : Component<CardProps>
                {
                    protected override void Render(Ui ui, in CardProps p)
                    {
                        var made = new Row();
                        var remembered = ui.Remember(static () => new Row());
                        var model = ui.Model<Row>();
                    }
                }
                """;

        var reported = await Harness.Analyze(new PooledModelAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3018", Harness.LineOf(source, "s_spare;")),
                ("TRL3017", Harness.LineOf(source, "_kept = Callback.Of")),
                ("TRL3017", Harness.LineOf(source, "_lazy ??= Callback.Of")),
                ("TRL3017", Harness.LineOf(source, "Armed = Callback.Of")),
                ("TRL3017", Harness.LineOf(source, "held = Callback.Of")),
                ("TRL3020", Harness.LineOf(source, "Shared.Subscribe(")),
                ("TRL3020", Harness.LineOf(source, "Changed += Bump")),
                ("TRL3021", Harness.LineOf(source, "Post(model, static")),
                ("TRL3019", Harness.LineOf(source, "made = new Row()")),
                ("TRL3019", Harness.LineOf(source, "() => new Row()")),
                ("TRL3022", Harness.LineOf(source, "() => new Row()")),
            ]);
    }

    [Test]
    public async Task Outside_tralys_nothing_keeps_a_node_or_a_model_past_its_frame()
    {
        const string source =
            Preamble
            + """
                public readonly record struct TargetProps
                {
                    public Node? Target { get; init; }

                    public NodeHandle Handle { get; init; }
                }

                public sealed partial class Keeper
                {
                    public Node? Last;
                    public System.Collections.Generic.HashSet<Node> Seen = [];
                    public NodeHandle Fine;
                    public System.Func<Node, string?>? Label;
                    public Callback<Node> Picked;
                    public Handler<Node> Pressed;
                    public Slot<Node> Row;
                    public Tralys.Ui.Mvvm.Command<Node>? Run;

                    public Node? Current { get; set; }

                    public partial Node? Pinned { get; set; }

                    public partial Node? Pinned { get => field; set => field = value; }
                }

                public sealed class Follower(Node target)
                {
                    public Node Target => target;
                }

                public sealed class Target : Component<TargetProps>
                {
                    protected override void Render(Ui ui, in TargetProps p)
                    {
                        var picked = ui.State<Node?>(null);
                        ui.Effect(new Model(), p.Target, static (m, t, cx) => m.Count++);
                        var handle = ui.State(p.Handle);
                    }
                }
                """;

        var diagnostics = await Harness.Reported(new PooledModelAnalyzer(), source);
        var captured = ("TRL3022", Harness.LineOf(source, "Follower(Node target)"));

        await Assert
            .That(diagnostics.Single(d => d.Located() == captured).GetMessage())
            .Contains("'target'");
        await Assert
            .That(diagnostics.Select(d => d.Located()))
            .IsEquivalentTo([
                ("TRL3022", Harness.LineOf(source, "Node? Target")),
                ("TRL3022", Harness.LineOf(source, "Node? Last")),
                ("TRL3022", Harness.LineOf(source, "HashSet<Node> Seen")),
                ("TRL3022", Harness.LineOf(source, "Node? Current")),
                ("TRL3022", Harness.LineOf(source, "Node? Pinned { get; set; }")),
                captured,
                ("TRL3022", Harness.LineOf(source, "State<Node?>(null)")),
                ("TRL3022", Harness.LineOf(source, "ui.Effect(new Model(), p.Target")),
            ]);
    }

    [Test]
    public async Task A_custom_layout_keeps_no_instance_state()
    {
        const string source =
            Preamble
            + """
                public sealed class Remembering : LayoutAlgorithm<int>
                {
                    float _last;

                    public override Size Measure(ref LayoutContext cx, int state, AvailableSpace width, AvailableSpace height)
                    {
                        _last = state;
                        return default;
                    }

                    public override void Arrange(ref LayoutContext cx, int state, Size size) { }
                }

                public sealed class Pure : LayoutAlgorithm<int>
                {
                    static readonly Size None = default;

                    public override Size Measure(ref LayoutContext cx, int state, AvailableSpace width, AvailableSpace height) => None;

                    public override void Arrange(ref LayoutContext cx, int state, Size size) { }
                }

                public sealed class Gapped(float gap) : LayoutAlgorithm<int>
                {
                    public override Size Measure(ref LayoutContext cx, int state, AvailableSpace width, AvailableSpace height) => new(gap, gap);

                    public override void Arrange(ref LayoutContext cx, int state, Size size) { }
                }
                """;

        var reported = await Harness.Analyze(new ComponentShapeAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3025", Harness.LineOf(source, "float _last;")),
                ("TRL3025", Harness.LineOf(source, "Gapped(float gap)")),
            ]);
    }
}
