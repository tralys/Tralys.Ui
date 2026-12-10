using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class CommandTests
{
    [Test]
    public async Task A_component_whose_command_cant_run_is_disabled_until_it_says_it_can()
    {
        var open = new Switches();
        var runs = new Counter();
        var command = new Command(
            Callback.Of(runs, static r => r.Value++),
            Query<bool>.Of(() => open.A)
        );
        var disabled = new Seen<bool>();
        using var driver = UiDriver.Render(ui =>
            ui.CommandButton(onClick: command, disabled: disabled, id: "button")
        );

        driver.Click(driver.Get<CommandButton>("button"));
        driver.Tab();
        var refused = (disabled.Value, runs.Value, driver.Focused);
        open.A = true;
        driver.Settle();
        driver.Click(driver.Get<CommandButton>("button"));

        await Assert.That(refused).IsEqualTo((true, 0, (Node?)null));
        await Assert.That(disabled.Value).IsFalse();
        await Assert.That(runs.Value).IsEqualTo(1);
    }

    [Test]
    public async Task An_async_command_whose_task_faults_at_once_reaches_the_fault_handler_and_can_run_again()
    {
        var faults = new List<Exception>();
        var command = new Command(
            AsyncCallback.Of(static () =>
                ValueTask.FromException(new InvalidOperationException("boom"))
            )
        );
        using var driver = UiDriver.Render(
            ui => ui.Button(text: "Save", onClick: command, id: "save"),
            onFault: faults.Add
        );

        driver.Click(driver.Get("save"));

        await Assert.That(faults.Select(f => f.Message)).IsEquivalentTo(["boom"]);
        await Assert.That(command.CanRun).IsTrue();
    }

    [Test]
    public async Task An_async_command_resumes_on_the_ui_thread_after_an_await_and_a_throw_there_reaches_the_fault_handler()
    {
        var faults = new List<Exception>();
        var items = new ObservableList<string> { "Load" };
        var gate = new TaskCompletionSource();
        var command = new Command(
            AsyncCallback.Of(async () =>
            {
                await gate.Task;
                items[0] = "Loaded";
                throw new InvalidOperationException("late");
            })
        );
        using var driver = UiDriver.Render(
            ui => ui.Button(text: items[0], onClick: command, id: "load"),
            onFault: faults.Add
        );

        driver.Click(driver.Get("load"));
        var elsewhere = new Thread(gate.SetResult);
        elsewhere.Start();
        elsewhere.Join();
        driver.Settle();

        await Assert.That(driver.Shows("Loaded")).IsTrue();
        await Assert.That(faults.Select(f => f.Message)).IsEquivalentTo(["late"]);
        await Assert.That(command.CanRun).IsTrue();
    }

    [Test]
    public async Task A_command_bound_to_a_pooled_parameter_reused_since_neither_runs_nor_can_run()
    {
        var ran = new List<Lease>();
        var command = new Command<Lease>(
            Callback<Lease>.Of(ran, static (r, lease) => r.Add(lease))
        );
        var lease = new Lease();
        var click = command.With(lease);

        lease.Expire();
        click.Invoke();

        await Assert.That(ran).IsEmpty();
        await Assert.That(click.CanRun).IsFalse();
    }
}
