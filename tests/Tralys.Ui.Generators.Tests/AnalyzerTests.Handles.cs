using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class AnalyzerTests
{
    [Test]
    public async Task A_ui_handle_comes_from_its_hook_never_from_new_and_is_never_nullable()
    {
        const string source =
            Preamble
            + """
                public sealed class Holder
                {
                    public NodeRef Made = new NodeRef();
                    public ScrollHandle Typed = new();
                    public State<int> Counted = new();
                    public NodeHandle Held = new();
                    public NodeRef Kept;
                    public ScrollHandle? Maybe;
                    public System.Nullable<State<int>> Spelled;
                    public NodeRef None = default;

                    public void Take(Node node) => Kept = new NodeRef[] { default }[0];
                }
                """;

        var reported = await Harness.Analyze(new IdentityAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3014", Harness.LineOf(source, "new NodeRef()")),
                ("TRL3014", Harness.LineOf(source, "Typed = new()")),
                ("TRL3014", Harness.LineOf(source, "Counted = new()")),
                ("TRL3014", Harness.LineOf(source, "Held = new()")),
                ("TRL3015", Harness.LineOf(source, "ScrollHandle? Maybe")),
                ("TRL3015", Harness.LineOf(source, "Nullable<State<int>>")),
            ]);
    }

    [Test]
    public async Task A_callback_keeps_a_class_a_handle_or_a_small_value_and_two_states_only_classes_or_handles()
    {
        const string source =
            Preamble
            + """
                public readonly record struct Wide(long A, long B);

                public readonly record struct Named(string Name);

                public readonly record struct Pair(int A, int B);

                public static class Calls
                {
                    public static void Make(Model model, NodeRef node, State<int> count, Tralys.Ui.Mvvm.Command<Wide>? command)
                    {
                        _ = Callback.Of(model, static m => m.Count++);
                        _ = Callback.Of(node, static n => n.Focus());
                        _ = Callback.Of(new Pair(1, 2), static p => _ = p.A);
                        _ = Callback.Of(new Wide(1, 2), static w => _ = w.A);
                        _ = Callback.Of(new Named("a"), static n => _ = n.Name);
                        _ = Callback<int>.Of(model, count, static (m, c, v) => c.Value = v);
                        _ = Callback.Of(model, 3, static (m, n) => m.Count = n);
                        _ = Slot.Of(new Wide(1, 2), static (ui, w) => ui.Text(""));
                        _ = command.With(new Wide(1, 2));
                    }
                }
                """;

        var reported = await Harness.Analyze(new CallbackStateAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3016", Harness.LineOf(source, "Of(new Wide(1, 2), static w")),
                ("TRL3016", Harness.LineOf(source, "new Named(\"a\")")),
                ("TRL3016", Harness.LineOf(source, "Of(model, 3,")),
                ("TRL3016", Harness.LineOf(source, "Slot.Of(new Wide")),
                ("TRL3016", Harness.LineOf(source, "command.With(")),
            ]);
    }
}
