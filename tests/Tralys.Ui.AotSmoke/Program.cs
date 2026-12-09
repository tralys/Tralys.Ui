using Tralys.Ui.Testing;

namespace Tralys.Ui.AotSmoke;

static class Program
{
    const int Width = 1280;
    const int Height = 720;
    const float Scale = 1.25f;

    static int Main()
    {
        if (!Smoke.TryStart(new Size(Width / Scale, Height / Scale), Scale, out var smoke))
            return 1;
        var view = smoke.View;
        var model = new SmokeModel();
        view.Mount<SmokeRoot, SmokeProps>(new SmokeProps { Model = model });
        view.Update();

        var failures = 0;
        void Require(bool ok, string why)
        {
            if (ok)
                return;
            Console.Error.WriteLine(why);
            failures++;
        }

        var toggle = Smoke.Find(view.Root, "switch");
        Require(toggle is not null, "The switch was not mounted.");
        var button = Smoke.Find(view.Root, "button");
        Require(button is not null, "The button was not mounted.");
        Require(
            view.Layers.Length == 3,
            "The combobox or the tooltip did not open its popup, or the suggestion input did not mount its own."
        );
        var at =
            toggle is not null && view.TryAim(toggle, out var onToggle)
                ? onToggle.ViewPixel
                : default;
        var save =
            button is not null && view.TryAim(button, out var onButton)
                ? onButton.ViewPixel
                : default;
        var tick = 0;
        var flips = 0;
        var animating = 0;

        void Frame()
        {
            smoke.Advance();
            if (++tick % 20 == 0)
            {
                var before = model.On;
                smoke.Click(at);
                flips += model.On != before ? 1 : 0;
            }
            else if (tick % 20 == 10)
                smoke.Click(save);
            model.Tick++;
            view.Update();
            animating += view.IsIdle ? 0 : 1;
            smoke.Draw();
        }

        var worst = AllocationGate.WorstFrameBytes(Frame);

        Require(flips > 0, "Clicking the switch did not report its flipped value.");
        Require(model.Clicks > 0, "Clicking the button did not run its onClick.");
        Require(animating > 0, "The switch's thumb and the box's colour never animated.");
        Require(
            model.HighestPulse - model.LowestPulse > 0.5f,
            "The loop did not run its phase through the cycle."
        );
        Require(model.Draws > 0, "The canvas never drew.");
        var quads = smoke.Renderer.DrawList.QuadCount;
        Require(quads > 0, "The view drew nothing.");
        Require(Smoke.RoundTrips(model.Dock), "The dock's layout did not save and load back.");
        Require(smoke.Inspects(toggle), "The inspector did not show the target's tree.");
        Require(
            McpSmoke.Lists(view, "switch"),
            "The MCP server's ui_snapshot did not list the switch."
        );

        smoke.Dispose();

        Console.WriteLine($"{quads} quads a frame; the worst frame allocated {worst} B.");
        return worst == 0 && failures == 0 ? 0 : 1;
    }
}
