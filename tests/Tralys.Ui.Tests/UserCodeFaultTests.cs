using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class UserCodeFaultTests
{
    [Test]
    public async Task A_handler_that_throws_leaves_the_handlers_after_it_told_and_its_fault_to_the_caller()
    {
        var card = new Card();
        var told = new List<string>();
        card.PropertyChanged += static (_, _) => throw new InvalidOperationException();
        card.PropertyChanged += (_, e) => told.Add(e.PropertyName ?? "");

        await Assert.That(() => card.Title = "set").Throws<InvalidOperationException>();
        await Assert.That(told).IsEquivalentTo(["Title"]);
    }

    [Test]
    public async Task A_remembered_value_whose_make_throws_keeps_the_last_one_until_one_is_made()
    {
        var model = new Model();
        var first = new Gate();
        var second = new Gate { Fails = true };
        var gate = first;
        var shown = new List<Lease>();
        var faults = new List<Exception>();
        using var driver = UiDriver.Render(
            ui =>
            {
                _ = model.Count;
                shown.Add(
                    ui.Remember(
                        gate,
                        static g => g.Fails ? throw new InvalidOperationException() : new Lease()
                    )
                );
            },
            onFault: faults.Add
        );

        gate = second;
        model.Count = 1;
        driver.Settle();
        var keptWhileFailing = !shown[0].Disposed;
        second.Fails = false;
        model.Count = 2;
        driver.Settle();

        await Assert.That(faults.Count).IsEqualTo(1);
        await Assert.That(keptWhileFailing).IsTrue();
        await Assert.That(shown[^1].Disposed).IsFalse();
        await Assert.That(shown[0].Disposed).IsTrue();
    }

    [Test]
    public async Task A_remembered_value_whose_dispose_throws_goes_to_on_fault_and_the_rest_are_still_disposed()
    {
        var remembers = true;
        var kept = new Lease();
        var faults = new List<Exception>();
        using var driver = UiDriver.Render(
            ui =>
            {
                if (!remembers)
                    return;
                ui.Remember(kept, static k => k);
                ui.Remember(static () => new Throwing());
            },
            onFault: faults.Add
        );

        remembers = false;
        driver.Rerender();

        await Assert.That(faults.Count).IsEqualTo(1);
        await Assert.That(kept.Disposed).IsTrue();
    }

    [Test]
    public async Task On_fault_sees_user_code_after_its_finally_blocks_ran()
    {
        var busy = new Gate();
        var seen = new List<bool>();
        using var driver = UiDriver.Render(
            ui =>
                ui.Effect(
                    busy,
                    0,
                    static (b, _, _) =>
                    {
                        b.Fails = true;
                        try
                        {
                            throw new InvalidOperationException();
                        }
                        finally
                        {
                            b.Fails = false;
                        }
                    }
                ),
            onFault: _ => seen.Add(busy.Fails)
        );

        await Assert.That(seen).IsEquivalentTo([false]);
    }

    sealed class Gate
    {
        public bool Fails;
    }

    sealed class Lease : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    sealed class Throwing : IDisposable
    {
        public void Dispose() => throw new InvalidOperationException();
    }

    sealed class Card : ObservableObject
    {
        string _title = "";

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }
    }
}

internal static class Injection
{
    public static bool FaultsFirstCall(Action change)
    {
        UserCode.Inject(1, 0);
        try
        {
            change();
            return false;
        }
        catch (InjectedFault)
        {
            return true;
        }
        finally
        {
            UserCode.Inject(0, 0);
        }
    }
}
