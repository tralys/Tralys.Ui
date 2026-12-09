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

            static class UserCode
            {
                public static bool Claim(Exception fault) => true;

                public static void Run<T>(T state, Action<T> fn) => fn(state);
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

                    [System.Runtime.CompilerServices.InlineArray(2)]
                    public struct Pair
                    {
                        Action _first;
                    }

                    public sealed class Caller
                    {
                        Action? _done = null;
                        Func<int>? _count = null;
                        Action[] _handlers = [];
                        Pair _pair;
                        object? _boxed = null;

                        public void Call(IListener listener, Action now)
                        {
                            listener.Heard();
                            now();
                            _done?.Invoke();
                            _ = _count?.Invoke();
                            try
                            {
                                listener.Heard();
                            }
                            catch (Exception fault) when (UserCode.Claim(fault)) { }
                            var held = default(HeldFault);
                            try
                            {
                                _done?.Invoke();
                            }
                            catch (Exception fault)
                            {
                                held.Hold(fault);
                            }
                            UserCode.Run(listener, static l => l.Heard());
                            _handlers[0]();
                            _pair[0]();
                            System.Runtime.CompilerServices.Unsafe.As<Action>(_boxed)();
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

                    public sealed class Keeper(Action done)
                    {
                        public void Finish() => done();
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
                ("TRL3024", Harness.LineOf(source, "virtual void Changed()")),
                ("TRL3023", Harness.LineOf(source, "listener.Heard();")),
                ("TRL3023", Harness.LineOf(source, "_done?.Invoke();")),
                ("TRL3023", Harness.LineOf(source, "Action later")),
                ("TRL3023", Harness.LineOf(source, "void Local()")),
                ("TRL3023", Harness.LineOf(source, "Action caught")),
                ("TRL3023", Harness.LineOf(source, "_handlers[0]();")),
                ("TRL3023", Harness.LineOf(source, "_pair[0]();")),
                ("TRL3023", Harness.LineOf(source, "Finish() => done();")),
                ("TRL3023", Harness.LineOf(source, "Unsafe.As<Action>(_boxed)();")),
            ]);
        await Assert.That(unpacked).IsEmpty();
    }

    [Test]
    public async Task A_held_delegate_handed_to_a_method_that_calls_it_outside_the_seam_is_reported_where_it_is_handed()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public sealed class Starter
                    {
                        public Starter(Action start) => start();
                    }

                    public sealed class Handing
                    {
                        Action _done = static () => { };

                        static void Call(Action run) => run();

                        static void Relay(Action run) => Call(run);

                        static void Second(Action kept, Action run) => run();

                        static void Outer(Action run)
                        {
                            void Inner() => run();
                            Inner();
                        }

                        static void Claimed(Action run)
                        {
                            try
                            {
                                run();
                            }
                            catch (Exception fault) when (UserCode.Claim(fault)) { }
                        }

                        public void Hand()
                        {
                            Call(_done);
                            Relay(_done);
                            Outer(_done);
                            _ = new Starter(_done);
                            Second(_done, static () => { });
                            Claimed(_done);
                            UserCode.Run(this, static h => Relay(h._done));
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
                ("TRL3023", Harness.LineOf(source, "Call(_done);")),
                ("TRL3023", Harness.LineOf(source, "Relay(_done);")),
                ("TRL3023", Harness.LineOf(source, "Outer(_done);")),
                ("TRL3023", Harness.LineOf(source, "new Starter(_done);")),
            ]);
    }

    [Test]
    public async Task A_held_delegate_handed_through_a_conditional_access_or_any_operand_of_a_choice_is_reported()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public sealed class Holder
                    {
                        public Action Action = static () => { };
                    }

                    public sealed class Choosing
                    {
                        static readonly Action Noop = static () => { };
                        Action _done = static () => { };
                        Action? _maybe = null;
                        Holder? _holder = null;

                        static void Call(Action? run) => run?.Invoke();

                        void Fallback(Action run) => Call(_maybe ?? run);

                        public void Hand(bool flag)
                        {
                            Call(_holder?.Action);
                            Call(_maybe ?? Noop);
                            Call(flag ? Noop : _done);
                            Call(flag switch { true => Noop, false => _done });
                            Fallback(_done);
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
                ("TRL3023", Harness.LineOf(source, "Call(_maybe ?? run);")),
                ("TRL3023", Harness.LineOf(source, "Call(_holder?.Action);")),
                ("TRL3023", Harness.LineOf(source, "Call(_maybe ?? Noop);")),
                ("TRL3023", Harness.LineOf(source, "Call(flag ? Noop : _done);")),
                ("TRL3023", Harness.LineOf(source, "Call(flag switch")),
                ("TRL3023", Harness.LineOf(source, "Fallback(_done);")),
            ]);
    }

    [Test]
    public async Task A_held_delegate_handed_as_the_receiver_of_an_extension_block_member_that_calls_it_is_reported()
    {
        const string source =
            Seam
            + """
                namespace Sample
                {
                    public static class Firing
                    {
                        extension(Action action)
                        {
                            public void Fire() => action();

                            public void Then(Action next) => next();
                        }
                    }

                    public sealed class Extending
                    {
                        Action _done = static () => { };

                        public void Hand()
                        {
                            _done.Fire();
                            Firing.Fire(_done);
                            _done.Then(static () => { });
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
                ("TRL3023", Harness.LineOf(source, "_done.Fire();")),
                ("TRL3023", Harness.LineOf(source, "Firing.Fire(_done);")),
            ]);
    }

    [Test]
    public async Task A_packable_assembly_the_seam_is_internal_to_is_held_to_neither_rule()
    {
        const string source = """
            namespace Sample
            {
                public abstract class Base
                {
                    public virtual void Changed() { }
                }

                public sealed class Caller
                {
                    System.Action? _done = null;

                    public void Call() => _done?.Invoke();
                }
            }
            """;

        var reported = await Harness.Analyze(
            new UserCodeAnalyzer(),
            source,
            buildProperties: Packable
        );

        await Assert.That(reported).IsEmpty();
    }
}
