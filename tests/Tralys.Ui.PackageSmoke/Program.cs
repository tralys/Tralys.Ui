using Tralys.Ui.Components;
using Tralys.Ui.Docking;
using Tralys.Ui.Mvvm;
using Tralys.Ui.PackageSmoke.ViewModels;
using Tralys.Ui.Testing;

namespace Tralys.Ui.PackageSmoke;

// Generated beside Tralys.Ui's generators, so a generator both packages shipped would emit Counter twice.
sealed partial class ShellViewModel : ObservableObject
{
    [ObservableProperty]
    public partial CounterViewModel? Counter { get; set; }
}

readonly record struct CounterProps
{
    public required ShellViewModel Shell { get; init; }
}

sealed class CounterView : Component<CounterProps>
{
    protected override void Render(Ui ui, in CounterProps p)
    {
        if (p.Shell.Counter is not { } counter)
            return;
        using (ui.Box(direction: Direction.Column, gap: 8, padding: 8))
        {
            ui.Tally(count: counter.Count, id: "count");
            ui.Progress(value: counter.Count, max: 10);
            ui.Button(text: "Add", onClick: counter.IncrementCommand, id: "add");
        }
    }
}

readonly record struct TallyProps
{
    public float Count { get; init; }
}

sealed class Tally : Component<TallyProps>
{
    protected override void Render(Ui ui, in TallyProps p) => ui.Text(ui.Format($"{p.Count}"));
}

static class Program
{
    static int Main()
    {
        if (!Smoke.TryStart(new Size(320, 120), 1f, out var smoke))
            return 1;
        string shown;
        using (smoke)
            shown = ShownAfterOneClick(smoke);
        if (shown != "1")
        {
            Console.Error.WriteLine($"The bound count shows {shown}, not 1.");
            return 1;
        }
        if (DrivenAfterOneClick() is var driven and not "1")
        {
            Console.Error.WriteLine($"The driven count shows {driven}, not 1.");
            return 1;
        }
        if (!DockRoundTrips())
        {
            Console.Error.WriteLine("The dock's layout did not save and load back.");
            return 1;
        }
        if (
            Themes.Dark.Gradient(SmokeGradient.Bar)
                is not { Space: Tralys.Ui.Rendering.GradientSpace.Angle } bar
            || bar.Start.X != 90f
        )
        {
            Console.Error.WriteLine(
                "The packed token compiler did not compile the app's gradient group in the platform TralysTokenContexts picks."
            );
            return 1;
        }
        using (var driver = UiDriver.Render(static ui => ui.Button(text: "Add")))
        {
            if (!McpSmoke.Lists(driver.View, "button"))
            {
                Console.Error.WriteLine("The MCP server's ui_snapshot did not list the button.");
                return 1;
            }
        }
        Console.WriteLine(
            "A view built from the packages bound, commanded, drew and was inspected."
        );
        return 0;
    }

    static string ShownAfterOneClick(Smoke smoke)
    {
        var view = smoke.View;
        var shell = new ShellViewModel { Counter = new CounterViewModel() };
        view.Mount<CounterView, CounterProps>(new CounterProps { Shell = shell });
        smoke.Frame();
        if (Smoke.Find(view.Root, "add") is not { } add || !view.TryAim(add, out var aim))
            return "no Add button shown";
        smoke.Click(aim.ViewPixel);
        smoke.Frame();
        return smoke.Renderer.DrawList.QuadCount > 0 && smoke.Inspects()
            ? Smoke.Find(view.Root, "count") is { } count
                ? Shown(count)
                : "no count"
            : "nothing drawn or inspected";
    }

    static string DrivenAfterOneClick()
    {
        var shell = new ShellViewModel { Counter = new CounterViewModel() };
        using var driver = UiDriver.Render(ui => ui.CounterView(shell: shell));
        driver.Click(driver.Get("add"));
        return Shown(driver.Get("count"));
    }

    static bool DockRoundTrips()
    {
        var dock = new DockManager();
        var tool = new DockElement("tool", "Tool");
        dock.Register(tool);
        dock.Dock(tool, DockPosition.Left);
        return Smoke.RoundTrips(dock);
    }

    static string Shown(Node node)
    {
        if (node.Kind == NodeKind.Text)
            return node.Text.ToString();
        foreach (var child in node.Children)
        {
            if (Shown(child) is { Length: > 0 } text)
                return text;
        }
        return "";
    }
}
