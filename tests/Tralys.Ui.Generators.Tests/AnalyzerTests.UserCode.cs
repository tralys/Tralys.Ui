using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class AnalyzerTests
{
    static readonly Dictionary<string, string> Packable = new() { ["IsPackable"] = "true" };

    const string Seam = """
        using System;
        using Tralys.Ui;

        namespace Tralys.Ui
        {
            sealed class UserCodeAttribute : Attribute;

            sealed class TrustedAttribute : Attribute;

            sealed class SeamAttribute : Attribute;

            static class UserCode
            {
                public static bool Claim(Exception fault) => true;

                public static void Run<T>(T state, Action<T> fn) => fn(state);

                public static void Raise(Action? handlers) { }
            }

            struct HeldFault
            {
                public void Hold(Exception fault) { }
            }
        }

        """;

    [Test]
    public async Task In_a_packable_assembly_what_an_app_does_is_marked_and_called_only_through_the_seam()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public interface IListener
                    {
                        [Tralys.Ui.UserCode]
                        void Heard();
                    }

                    public interface IUnmarked
                    {
                        void Told();

                        int Count();
                    }

                    [Tralys.Ui.Trusted]
                    public interface IHost
                    {
                        void Show();
                    }

                    public abstract class Base
                    {
                        public virtual void Changed() { }
                    }

                    public sealed class Caller
                    {
                        Action? _done = null;

                        public void Call(IListener listener, Action now)
                        {
                            listener.Heard();
                            now();
                            _done?.Invoke();
                            try
                            {
                                listener.Heard();
                            }
                            catch (Exception fault) when (UserCode.Claim(fault)) { }
                            var held = default(HeldFault);
                            try
                            {
                                listener.Heard();
                            }
                            catch (Exception fault)
                            {
                                held.Hold(fault);
                            }
                            UserCode.Run(listener, static l => l.Heard());
                        }

                        public void Render(Ui ui, IListener listener)
                        {
                            listener.Heard();
                            Action later = () => listener.Heard();
                            void Local() => listener.Heard();
                            try
                            {
                                Action caught = () => listener.Heard();
                            }
                            catch (Exception fault) when (UserCode.Claim(fault)) { }
                            _ = Slot.Of(listener, static (ui, l) => l.Heard());
                        }
                    }
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );
        var unpacked = await Harness.Analyze(new UserCodeAnalyzer(), source);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3024", Harness.LineOf(source, "void Told()")),
                ("TRL3024", Harness.LineOf(source, "int Count();")),
                ("TRL3024", Harness.LineOf(source, "virtual void Changed()")),
                ("TRL3023", Harness.LineOf(source, "listener.Heard();")),
                ("TRL3023", Harness.LineOf(source, "Action later")),
                ("TRL3023", Harness.LineOf(source, "void Local()")),
                ("TRL3023", Harness.LineOf(source, "Action caught")),
            ]);
        await Assert.That(unpacked).IsEmpty();
    }

    [Test]
    public async Task A_delegate_a_caller_hands_over_is_only_called_compared_or_handed_on_outside_a_seam_type()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    [Tralys.Ui.Seam]
                    public readonly struct Holder
                    {
                        readonly Action _fn;

                        Holder(Action fn) => _fn = fn;

                        public static Holder Of(Action fn) => new(fn);
                    }

                    public sealed class Keeper(Action done)
                    {
                        Action? _kept;
                        readonly System.Collections.Generic.List<Action> _all = [];

                        public void Finish() => done();

                        public void Keep(Action run, Func<int> ask, Action? maybe)
                        {
                            run();
                            maybe?.Invoke();
                            if (maybe is null || maybe == run) { }
                            ArgumentNullException.ThrowIfNull(run);
                            Forward(run);
                            _ = Holder.Of(run);
                            _kept = run;
                            _all.Add(run);
                            object boxed = ask;
                            Action later = () => run();
                        }

                        [Tralys.Ui.Trusted]
                        public void Configure(Action configure) => _kept = configure;

                        static void Forward(Action run) => run();
                    }

                    sealed record Shown(string Name, Action Render);
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3028", Harness.LineOf(source, "public void Finish() => done();")),
                ("TRL3028", Harness.LineOf(source, "_kept = run;")),
                ("TRL3028", Harness.LineOf(source, "_all.Add(run);")),
                ("TRL3028", Harness.LineOf(source, "object boxed = ask;")),
                ("TRL3028", Harness.LineOf(source, "Action later = () => run();")),
                ("TRL3028", Harness.LineOf(source, "record Shown")),
            ]);
    }

    [Test]
    public async Task No_member_an_app_can_set_or_override_carries_a_raw_delegate()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public sealed class Props
                    {
                        public Action? OnDone { get; init; }

                        public Action? Field;

                        public System.Collections.Generic.List<Action> Handlers { get; } = [];

                        public Func<int>? Count { get; }

                        internal Action? Internal { get; set; }

                        [Tralys.Ui.Trusted]
                        public Action<Exception>? OnFault { get; set; }
                    }

                    public abstract class Source
                    {
                        [Tralys.Ui.UserCode]
                        public abstract Func<int> Make();
                    }
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3028", Harness.LineOf(source, "public Action? OnDone")),
                ("TRL3028", Harness.LineOf(source, "public Action? Field;")),
                ("TRL3028", Harness.LineOf(source, "Handlers { get; }")),
                ("TRL3028", Harness.LineOf(source, "public abstract Func<int> Make();")),
            ]);
    }

    [Test]
    public async Task Nothing_but_a_seam_type_turns_a_value_back_into_a_delegate()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public sealed class Unwrapping
                    {
                        object? _boxed;
                        Delegate? _any;

                        public void Run()
                        {
                            if (_boxed is Action matched)
                                matched();
                            var cast = _boxed as Action;
                            System.Runtime.CompilerServices.Unsafe.As<Action>(_boxed)();
                            _any?.DynamicInvoke();
                        }
                    }

                    [Tralys.Ui.Seam]
                    public sealed class Box
                    {
                        object? _fn;

                        public void Run() => System.Runtime.CompilerServices.Unsafe.As<Action>(_fn)();
                    }
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3029", Harness.LineOf(source, "_boxed is Action matched")),
                ("TRL3029", Harness.LineOf(source, "_boxed as Action")),
                ("TRL3029", Harness.LineOf(source, "Unsafe.As<Action>(_boxed)")),
                ("TRL3029", Harness.LineOf(source, "DynamicInvoke")),
            ]);
    }

    [Test]
    public async Task An_events_handlers_are_read_only_to_hand_them_to_the_seam()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public sealed class Ticker
                    {
                        public event Action? Ticked;

                        public void Tick()
                        {
                            Ticked?.Invoke();
                            var handlers = Ticked;
                            UserCode.Raise(Ticked);
                            if (Ticked is null) { }
                            Ticked = null;
                            Ticked += Tick;
                        }
                    }
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3030", Harness.LineOf(source, "Ticked?.Invoke();")),
                ("TRL3030", Harness.LineOf(source, "var handlers = Ticked;")),
            ]);
    }

    [Test]
    public async Task An_accessor_an_app_can_implement_or_override_is_marked_and_a_field_like_event_once_on_the_event()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public interface IListener
                    {
                        int Value { get; set; }

                        event Action Changed;

                        [Tralys.Ui.UserCode]
                        event Action Marked;

                        sealed void Settled() { }
                    }

                    public abstract class Base
                    {
                        public virtual event Action Explicit
                        {
                            add { }
                            remove { }
                        }

                        public override string ToString() => "";
                    }
                }
                """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3024", Harness.LineOf(source, "int Value { get; set; }")),
                ("TRL3024", Harness.LineOf(source, "int Value { get; set; }")),
                ("TRL3024", Harness.LineOf(source, "event Action Changed;")),
                ("TRL3024", Harness.LineOf(source, "add { }")),
                ("TRL3024", Harness.LineOf(source, "remove { }")),
            ]);
    }

    [Test]
    public async Task A_packable_library_the_seam_is_internal_to_is_reported_rather_than_skipped()
    {
        const string source = """
            namespace Sample
            {
                public sealed class Caller
                {
                    System.Action? _done = null;

                    public void Call() => _done?.Invoke();
                }
            }
            """;

        var reported = await Harness.Reported(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert.That(reported.Select(d => d.Id)).IsEquivalentTo(["TRL3031"]);
    }
}
