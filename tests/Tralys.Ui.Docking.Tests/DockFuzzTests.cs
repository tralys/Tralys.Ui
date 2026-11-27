namespace Tralys.Ui.Docking.Tests;

public sealed class DockFuzzTests
{
    static readonly string[] Ids = ["a", "b", "c", "d", "e", "f"];

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Random_operations_keep_the_dock_whole_its_view_in_step_and_its_saved_layout_stable(
        int seed
    )
    {
        var random = new Random(seed);
        var manager = new DockManager();
        foreach (var id in Ids)
            manager.Add(id, type: id is "e" or "f" ? DockType.Document : DockType.Tool);
        var dock = new DockView(manager);
        var log = new List<string>();
        var problem = "";

        for (var step = 0; step < 300 && problem.Length == 0; step++)
        {
            var raised = 0;
            void Count(object? sender, EventArgs e) => raised++;
            manager.LayoutChanged += Count;
            try
            {
                log.Add(Step(manager, random));
            }
            catch (Exception e)
            {
                problem = $"step {step} threw {e.GetType().Name}: {e.Message}";
                break;
            }
            finally
            {
                manager.LayoutChanged -= Count;
            }
            dock.Ui.Settle();

            problem =
                raised > 1
                    ? $"{raised} layout changes from one operation"
                    : Broken(manager)
                        ?? MissedByTheView(manager, dock)
                        ?? (step % 10 == 0 ? ChangedByARoundTrip(manager) : null)
                        ?? "";
        }

        await Assert.That(problem).IsEqualTo("").Because(string.Join("\n", log));
    }

    static string Step(DockManager m, Random random)
    {
        var element = m.Element(Ids[random.Next(Ids.Length)]);
        var placed = m.Elements.Where(e => e.State != DockState.Hidden).ToList();
        switch (random.Next(13))
        {
            case 0:
                var root = DockPositionExtensions.RootRegions[random.Next(5)];
                m.Dock(element, root);
                return $"dock {element.Id} {root}";
            case 1 when placed.Count > 0:
                var target = placed[random.Next(placed.Count)];
                var side =
                    target.State == DockState.Floating
                        ? DockDirection.Center
                        : (DockDirection)random.Next(5);
                m.DockRelativeTo(element, target, side);
                return $"dock {element.Id} {side} of {target.Id}";
            case 2 when placed.Count > 0:
                var tabs = m.Tabs(placed[random.Next(placed.Count)]);
                var index = random.Next(tabs.Elements.Length + 1);
                m.DockInto(element, tabs, index);
                return $"dock {element.Id} into {m.ActiveTabOf(tabs).Id}'s group at {index}";
            case 3:
                m.Float(element, random.Next(400), random.Next(300), 200, 150);
                return $"float {element.Id}";
            case 4:
                m.Hide(element);
                return $"hide {element.Id}";
            case 5:
                m.Show(element);
                return $"show {element.Id}";
            case 6:
                m.Activate(element);
                return $"activate {element.Id}";
            case 7 when element.State != DockState.Hidden:
                var to = random.Next(-1, 4);
                m.MoveTab(element, to);
                return $"move {element.Id} to {to}";
            case 8:
                m.Close(element);
                return $"close {element.Id}";
            case 9 when Splits(m) is { Count: > 0 } splits:
                var share = random.Next(1, 10) / 10f;
                m.Resize(splits[random.Next(splits.Count)], share);
                return $"resize a split to {share}";
            case 10 when m.FloatingWindows.Count > 0:
                var window = m.FloatingWindows[random.Next(m.FloatingWindows.Count)];
                window.RequestClose();
                return "close a window";
            case 11 when random.Next(5) == 0:
                m.ResetLayout();
                return "reset";
            case 12:
                m.LoadLayout(m.SaveLayout());
                return "save and load";
            default:
                return "nothing";
        }
    }

    static string? Broken(DockManager m)
    {
        var at = new Dictionary<DockElement, DockPosition>();
        foreach (var position in DockPositionExtensions.RootRegions)
        {
            foreach (var element in m.ElementsAt(position))
                at[element] = position;
        }
        foreach (var element in m.ElementsAt(DockPosition.Floating))
            at[element] = DockPosition.Floating;
        foreach (var element in m.Elements)
        {
            var expected =
                !at.TryGetValue(element, out var position) ? DockState.Hidden
                : position == DockPosition.Floating ? DockState.Floating
                : DockState.Docked;
            if (element.State != expected)
                return $"{element.Id} reads {element.State} but is {expected}";
            if (expected != DockState.Hidden && element.Position != position)
                return $"{element.Id} reads {element.Position} but sits at {position}";
        }
        if (m.ActiveElement is { } active && !at.ContainsKey(active))
            return $"the active element {active.Id} is not in the dock";
        if (m.ActiveElement is { } shown && m.ActiveTabOf(m.Tabs(shown)) != shown)
            return $"the active element {shown.Id} is not the tab its group shows";
        return null;
    }

    static string? MissedByTheView(DockManager m, DockView dock)
    {
        foreach (var element in m.Elements)
        {
            var tabs = DockView.All(dock.Ui.Root, node => DockView.IsTabOf(node, element.Id)).Count;
            var alone = element.State == DockState.Floating && m.Tabs(element).Elements.Length == 1;
            var expected = element.State == DockState.Hidden || alone ? 0 : 1;
            if (tabs != expected)
                return $"the dock shows {tabs} tabs of {element.Id}, not {expected}";
            if (alone && !DockView.Any(dock.Ui.Root, node => DockView.IsTitleOf(node, element.Id)))
                return $"the dock shows no window titled {element.Id}, alone in its float";
        }
        return null;
    }

    static string? ChangedByARoundTrip(DockManager m)
    {
        var saved = m.SaveLayout();
        var copy = new DockManager();
        foreach (var element in m.Elements)
            copy.Register(new DockElement(element.Id, element.Title, element.DockType));
        copy.LoadLayout(saved);
        return copy.SaveLayout() == saved
            ? null
            : $"the layout saved back as\n{copy.SaveLayout()}\nnot\n{saved}";
    }

    static List<DockSplit> Splits(DockManager m)
    {
        var splits = new List<DockSplit>();
        void Walk(DockNode? node)
        {
            if (node is not DockSplit split)
                return;
            splits.Add(split);
            Walk(split.First);
            Walk(split.Second);
        }
        foreach (var position in DockPositionExtensions.RootRegions)
            Walk(m.Region(position));
        return splits;
    }
}
