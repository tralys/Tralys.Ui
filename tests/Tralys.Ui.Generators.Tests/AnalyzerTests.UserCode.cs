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
                ("TRL3024", Harness.LineOf(source, "virtual void Changed()")),
                ("TRL3023", Harness.LineOf(source, "listener.Heard();")),
                ("TRL3023", Harness.LineOf(source, "_done?.Invoke();")),
                ("TRL3023", Harness.LineOf(source, "Action later")),
                ("TRL3023", Harness.LineOf(source, "void Local()")),
                ("TRL3023", Harness.LineOf(source, "Action caught")),
                ("TRL3023", Harness.LineOf(source, "_handlers[0]();")),
                ("TRL3023", Harness.LineOf(source, "_pair[0]();")),
            ]);
        await Assert.That(unpacked).IsEmpty();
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
