using System.Runtime.CompilerServices;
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

                public readonly record struct Ticket(Guid Id);

                [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
                public struct Overlaid
                {
                    [System.Runtime.InteropServices.FieldOffset(0)]
                    public int A;
                }

                [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 12)]
                public struct Padded
                {
                    public int A;
                }

                [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
                public struct Laid
                {
                    public int A;
                }

                [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
                public struct Packed
                {
                    public byte A;
                    public int B;
                    public short C;
                    public byte D;
                }

                [InlineArray(4)]
                public struct Four
                {
                    int _a;
                }

                public struct Box<T> where T : struct
                {
                    public T Value;
                }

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
                        _ = Handler<int>.Of(new Ticket(Guid.Empty), static (k, ref e) => { });
                        _ = Callback.Of(new Overlaid(), static o => { });
                        _ = Callback.Of(new Padded(), static o => { });
                        _ = Callback.Of(new Laid(), static o => { });
                        _ = Callback.Of(new Packed(), static o => { });
                        _ = Slot.Of(new Four(), static (ui, f) => { });
                    }

                    public static Callback Open<T>(T value) where T : unmanaged =>
                        Callback.Of((T?)value, static v => { });

                    public static Callback Boxed<T>(T value) where T : struct =>
                        Callback.Of(new Box<T> { Value = value }, static b => { });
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
                ("TRL3016", Harness.LineOf(source, "new Ticket(Guid.Empty)")),
                ("TRL3016", Harness.LineOf(source, "new Overlaid()")),
                ("TRL3016", Harness.LineOf(source, "new Padded()")),
                ("TRL3016", Harness.LineOf(source, "new Four()")),
            ]);
    }

    [Test]
    public async Task A_framework_value_is_reported_as_a_callback_state_exactly_where_the_runtime_refuses_it()
    {
        (string Name, bool Kept)[] states =
        [
            ("Guid", Kept(default(Guid))),
            ("DateTimeOffset", Kept(default(DateTimeOffset))),
            ("Int128", Kept(default(Int128))),
            ("UInt128", Kept(default(UInt128))),
            ("System.Numerics.Complex", Kept(default(System.Numerics.Complex))),
            ("decimal", Kept(default(decimal))),
            ("DateTime", Kept(default(DateTime))),
            ("TimeSpan", Kept(default(TimeSpan))),
            ("TimeOnly", Kept(default(TimeOnly))),
            ("DateOnly", Kept(default(DateOnly))),
            ("Index", Kept(default(Index))),
            ("Range", Kept(default(Range))),
            ("Half", Kept(default(Half))),
            ("System.Text.Rune", Kept(default(System.Text.Rune))),
            ("int?", Kept(default(int?))),
            ("long?", Kept(default(long?))),
            ("Half?", Kept(default(Half?))),
            ("TimeOnly?", Kept(default(TimeOnly?))),
            ("Guid?", Kept(default(Guid?))),
            (
                "System.Collections.Generic.KeyValuePair<int, int>",
                Kept(default(KeyValuePair<int, int>))
            ),
            (
                "System.Collections.Generic.KeyValuePair<int, Guid>",
                Kept(default(KeyValuePair<int, Guid>))
            ),
            ("InlineArray2<int>", Kept(default(InlineArray2<int>))),
            ("InlineArray4<int>", Kept(default(InlineArray4<int>))),
        ];
        var source =
            Preamble
            + "public static class Calls\n{\n    public static void Make()\n    {\n"
            + string.Concat(
                states.Select(state =>
                    $"        _ = Callback.Of(default({state.Name}), static _ => {{ }});\n"
                )
            )
            + "    }\n}\n";

        var reported = await Harness.Analyze(new CallbackStateAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo(
                states
                    .Where(state => !state.Kept)
                    .Select(state => ("TRL3016", Harness.LineOf(source, $"default({state.Name})")))
            );
    }

    [Test]
    public async Task A_callback_state_from_another_assembly_is_sized_by_the_layout_its_metadata_declares()
    {
        var library = Harness.Image(
            "Library",
            """
            using System.Runtime.InteropServices;

            namespace Library;

            [StructLayout(LayoutKind.Sequential, Size = 12)]
            public struct Padded
            {
                public int A;
            }

            [StructLayout(LayoutKind.Explicit)]
            public struct Overlaid
            {
                [FieldOffset(8)]
                public int A;
            }

            [StructLayout(LayoutKind.Auto)]
            public struct Loose
            {
                public int A;
            }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            public struct Packed
            {
                public byte A;
                public int B;
                public short C;
                public byte D;
            }

            public struct Plain
            {
                public int A;
            }
            """
        );
        string[] states = ["Padded", "Overlaid", "Loose", "Packed", "Plain"];
        var source =
            Preamble
            + "public static class Calls\n{\n    public static void Make()\n    {\n"
            + string.Concat(
                states.Select(state =>
                    $"        _ = Callback.Of(default(Library.{state}), static _ => {{ }});\n"
                )
            )
            + "    }\n}\n";

        var reported = await Harness.Analyze(
            new CallbackStateAnalyzer(),
            source,
            references: [library]
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3016", Harness.LineOf(source, "default(Library.Padded)")),
                ("TRL3016", Harness.LineOf(source, "default(Library.Overlaid)")),
                ("TRL3016", Harness.LineOf(source, "default(Library.Loose)")),
            ]);
    }

    static bool Kept<T>(T state)
    {
        try
        {
            _ = Callback.Of(state, static _ => { });
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
