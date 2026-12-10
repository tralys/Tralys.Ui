using Tralys.Ui.Analyzers;
using Tralys.Ui.Mvvm.Generators;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class AnalyzerTests
{
    [Test]
    public async Task A_disposable_observable_keeps_its_subscriptions_and_unsubscribes_what_it_does_not_own()
    {
        const string source =
            "using Tralys.Ui.Mvvm;\n"
            + Preamble
            + """
                public sealed class Feed
                {
                    public event Action? Ticked;

                    public event Action? Kept;

                    public ObservableText Query { get; } = new();

                    public IDisposable Subscribe(Action onNext) => throw new NotSupportedException();
                }

                public sealed class Probe : ObservableObject, IDisposable
                {
                    readonly Feed _feed;
                    readonly IDisposable _held;

                    public event Action? Own;

                    public ObservableText Search { get; } = new();

                    public Probe(Feed feed)
                    {
                        _feed = feed;
                        feed.Subscribe(static () => { });
                        _held = feed.Subscribe(static () => { });
                        Observation.Watch(
                            Query<int>.Of(static () => 0),
                            Callback<int>.Of(static _ => { })
                        );
                        feed.Ticked += Tick;
                        feed.Kept += Tick;
                        feed.Query.Changed += Tick;
                        Search.Changed += Tick;
                        Own += Tick;
                        PropertyChanged += static (_, _) => { };
                    }

                    void Tick() { }

                    public void Dispose()
                    {
                        _feed.Kept -= Tick;
                        _held.Dispose();
                    }
                }

                public sealed class Unowned : ObservableObject
                {
                    public Unowned(Feed feed)
                    {
                        feed.Subscribe(static () => { });
                        feed.Ticked += static () => { };
                    }
                }
                """;

        var reported = await Harness.Analyze(new SubscriptionLifetimeAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3301", Harness.LineOf(source, "feed.Subscribe(static () => { });")),
                ("TRL3301", Harness.LineOf(source, "Observation.Watch(")),
                ("TRL3302", Harness.LineOf(source, "feed.Ticked += Tick")),
                ("TRL3302", Harness.LineOf(source, "feed.Query.Changed += Tick")),
            ]);
    }

    [Test]
    public async Task Render_code_reads_only_what_re_renders_it()
    {
        const string source =
            "using Tralys.Ui.Mvvm;\n"
            + Preamble
            + """
                public sealed partial class Counter : ObservableObject
                {
                    public int Hand
                    {
                        get => field;
                        set => SetProperty(ref field, value);
                    }

                    [ObservableProperty]
                    public partial int Shown { get; set; }

                    public partial int Shown
                    {
                        get => field;
                        set => field = value;
                    }

                    public int Doubled => Shown * 2;

                    public required string Title { get; init; }
                }

                [ObservedByHand(1)]
                public sealed class Reported : ObservableObject
                {
                    public int Hand { get; set; }
                }

                public readonly record struct CounterProps
                {
                    public Counter? Model { get; init; }

                    public Reported? Other { get; init; }
                }

                public sealed class CounterView : Component<CounterProps>
                {
                    protected override void Render(Ui ui, in CounterProps p)
                    {
                        var vm = p.Model!;
                        Show(vm.Hand);
                        Show(vm.Shown + vm.Doubled + vm.Title.Length + p.Other!.Hand);
                        vm.Hand = 1;
                        OnPress(vm, static model => model.Hand++);
                    }

                    static void Show(int value) { }

                    static void OnPress(Counter vm, Action<Counter> press) { }
                }

                public static class CounterParts
                {
                    public static void Badge(Ui ui, Counter vm) => Console.Write(vm.Hand);

                    public static int Plain(Counter vm) => vm.Hand;

                    extension(Ui ui)
                    {
                        public void Tally(Counter vm) => Console.Write(vm.Hand + 1);
                    }
                }
                """;

        var reported = await Harness.Analyze(new UntrackedReadAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3027", Harness.LineOf(source, "Show(vm.Hand)")),
                ("TRL3027", Harness.LineOf(source, "Console.Write(vm.Hand)")),
                ("TRL3027", Harness.LineOf(source, "vm.Hand + 1")),
            ]);
    }
}
