using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class ButtonAllocationTests
{
    [Test]
    public async Task A_buttons_command_run_by_a_click_every_frame_allocates_nothing()
    {
        var runs = new Counter();
        var frames = new Counter();
        var command = new Command(Callback.Of(runs, static r => r.Value++));
        using var driver = UiDriver.Render(ui =>
            ui.Button(text: "Save", onClick: command, id: "save")
        );
        var save = driver.Get("save");

        var bytes = driver.WorstFrameBytes(
            (save, frames),
            static (d, s) =>
            {
                d.Click(s.save, settle: false);
                s.frames.Value++;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(runs.Value).IsEqualTo(frames.Value);
    }

    [Test]
    public async Task A_command_parameter_changed_and_run_by_a_button_a_shortcut_and_an_action_every_frame_allocates_nothing()
    {
        var runs = new Counter();
        var frames = new Counter();
        var command = new Command<int>(
            Callback<int>.Of(runs, static (r, _) => r.Value++),
            Query<int, bool>.Of(static p => p > 0)
        );
        var model = new Model();
        using var driver = UiDriver.Render(ui =>
        {
            var run = command.With(model.On ? 2 : 1);
            ui.Shortcut(Chord.Of(Key.S, ModifierKeys.Control), run);
            ui.Action(UiAction.Back, run);
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                ui.Button(text: "Save", onClick: run, id: "save");
                ui.ActionBarProbe();
            }
        });
        var save = driver.Get("save");

        var bytes = driver.WorstFrameBytes(
            (save, model, frames),
            static (d, s) =>
            {
                s.model.On = !s.model.On;
                d.Frame();
                d.Click(s.save, settle: false);
                d.Press(Key.S, ModifierKeys.Control, settle: false);
                d.Press(Key.Escape, settle: false);
                s.frames.Value++;
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(runs.Value).IsEqualTo(3 * frames.Value);
    }

    [Test]
    public async Task An_async_command_awaited_on_every_click_and_completed_allocates_nothing()
    {
        var handler = new PendingHandler();
        var command = new Command(AsyncCallback.Of(handler.Run));
        using var driver = UiDriver.Render(ui =>
            ui.Button(text: "Save", onClick: command, id: "save")
        );
        var run = new AsyncRun(driver.Get("save"), handler);

        var bytes = driver.WorstFrameBytes(
            run,
            static (d, r) =>
            {
                d.Click(r.Save, settle: false);
                d.Frame();
                if ((r.Save.States & InputStates.Disabled) != 0)
                    r.Greyed++;
                r.Handler.Finish();
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(run.Greyed).IsEqualTo(handler.Runs);
    }

    [Test]
    public async Task Space_held_on_a_repeat_button_for_many_frames_allocates_nothing()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
            ui.RepeatButton(
                text: "More",
                onClick: Callback.Of(clicks, static c => c.Value++),
                id: "more"
            )
        );
        driver.Focus(driver.Get("more"));
        driver.KeyDown(Key.Space, settle: false);

        var bytes = driver.WorstFrameBytes(static d =>
        {
            d.KeyDown(Key.Space, repeat: true, settle: false);
            d.Frame();
        });

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(clicks.Value).IsGreaterThan(10);
    }

    sealed class AsyncRun(Node save, PendingHandler handler)
    {
        public readonly Node Save = save;
        public readonly PendingHandler Handler = handler;
        public int Greyed;
    }
}
