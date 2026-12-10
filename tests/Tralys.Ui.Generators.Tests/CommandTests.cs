using Microsoft.CodeAnalysis;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Mvvm.Generators;

namespace Tralys.Ui.Generators.Tests;

public sealed class CommandTests
{
    [Test]
    public async Task AnAsyncCommand_RefusesToRunAgainWhileInFlight()
    {
        var pending = new TaskCompletionSource();
        var runs = 0;
        var command = new Command(
            AsyncCallback.Of(() =>
            {
                runs++;
                return new ValueTask(pending.Task);
            })
        );

        command.Run();
        command.Run();
        pending.SetResult();

        await Assert.That(runs).IsEqualTo(1);
    }

    [Test]
    public async Task AnAsyncRunThatThrowsBeforeItsTask_SettlesTheCommand_AndReachesACallerWithNoFaultSink()
    {
        var command = new Command(
            AsyncCallback.Of(static () => throw new InvalidOperationException("boom"))
        );

        await Assert.That(command.Run).Throws<InvalidOperationException>();
        await Assert.That(command.IsRunning).IsFalse();
    }

    [Test]
    public async Task EveryCommandShape_Compiles()
    {
        const string source = """
            using System.Threading.Tasks;
            using Tralys.Ui.Mvvm;

            namespace Sample;

            public sealed partial class Inventory
            {
                [DelegateCommand]
                void Sort() { }

                [DelegateCommand]
                void Open(Slot slot) { }

                [DelegateCommand]
                ValueTask Save() => default;

                [DelegateCommand]
                ValueTask Drop(Slot? slot) => default;
            }

            sealed class Slot;

            static class Bound
            {
                static (Command, Command<Slot>, Command, Command<Slot?>) Of(Inventory inventory) =>
                    (
                        inventory.SortCommand,
                        inventory.OpenCommand,
                        inventory.SaveCommand,
                        inventory.DropCommand
                    );
            }
            """;

        var errors = Harness
            .Diagnostics(new DelegateCommandGenerator(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString());

        await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task A_command_or_observable_property_owner_inside_a_file_local_type_is_an_error_at_that_type()
    {
        const string source = """
            using Tralys.Ui.Mvvm;

            namespace Sample;

            file static partial class Outer
            {
                public sealed partial class Inventory : ObservableObject
                {
                    [ObservableProperty]
                    public partial int Count { get; set; }

                    [DelegateCommand]
                    void Sort() { }
                }
            }
            """;

        Harness.Run(
            [new DelegateCommandGenerator(), new ObservablePropertyGenerator()],
            Harness.Compile(source),
            out var reported
        );

        await Assert
            .That(reported.Select(Harness.Located))
            .IsEquivalentTo([
                ("TRL3107", Harness.LineOf(source, "class Outer")),
                ("TRL3207", Harness.LineOf(source, "class Outer")),
            ]);
    }

    [Test]
    public async Task AStaticCommandMethod_AndASecondOverload_AreErrors()
    {
        const string source = """
            using Tralys.Ui.Mvvm;

            namespace Sample;

            public sealed partial class Inventory
            {
                [DelegateCommand]
                static void Sort() { }

                [DelegateCommand]
                void Open() { }

                [DelegateCommand]
                void Open(int slot) { }
            }
            """;

        var errors = Harness
            .Diagnostics(new DelegateCommandGenerator(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Located());

        await Assert
            .That(errors)
            .IsEquivalentTo([
                ("TRL3104", Harness.LineOf(source, "static void Sort")),
                ("TRL3105", Harness.LineOf(source, "void Open(int slot)")),
            ]);
    }

    [Test]
    public async Task AGenericCommandMethod_OrOneTakingItsParameterByReferenceOrAsARefStruct_IsAnError()
    {
        const string source = """
            using System;
            using Tralys.Ui.Mvvm;

            namespace Sample;

            public sealed partial class Inventory
            {
                [DelegateCommand]
                void Sort<T>() { }

                [DelegateCommand]
                void Open(ref int slot) { }

                [DelegateCommand]
                void Find(ReadOnlySpan<char> name) { }
            }
            """;

        var errors = Harness
            .Diagnostics(new DelegateCommandGenerator(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Located());

        await Assert
            .That(errors)
            .IsEquivalentTo([
                ("TRL3106", Harness.LineOf(source, "void Sort<T>")),
                ("TRL3106", Harness.LineOf(source, "void Open(ref int slot)")),
                ("TRL3106", Harness.LineOf(source, "void Find(")),
            ]);
    }
}
