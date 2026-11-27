using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal static class TabLog
{
    public static Callback<UiKey> Of(Log log) =>
        Callback<UiKey>.Of(log, static (l, value) => l.Add(Name(value)));

    public static string Name(UiKey key) =>
        key.TryGetString(out var text) ? text ?? ""
        : key.TryGetLong(out var number)
            ? number.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : "";

    public static bool Selected(UiDriver driver, string id) =>
        (driver.Get(id).States & InputStates.Selected) != 0;

    public static string SelectedOf(UiDriver driver) =>
        driver
            .All<Tabs.Tab>()
            .Select(UiDriver.RootOf)
            .LastOrDefault(static box => (box.States & InputStates.Selected) != 0)
            is { } box
            ? box.Id ?? "?"
            : "";

    public static Paint Label(UiDriver driver, string id) => driver.Get(id).Inherit.Color;

    public static Paint Underline(UiDriver driver, string id)
    {
        foreach (var child in driver.Get(id).Children)
        {
            if (child.Kind == NodeKind.Box && child.Bounds.Height == 2f)
                return child.Visual.Background;
        }
        return default;
    }

    public static bool Ringed(Node tab) => ButtonLooks.HasRing(tab);

    [FramePath]
    public static void Three(
        Ui ui,
        bool panels = false,
        string? defaultValue = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Tabs(defaultValue: defaultValue, file: file, line: line))
        {
            using (ui.TabsList())
            {
                ui.TabsTab(value: "1", text: "One", id: "1");
                ui.TabsTab(value: "2", text: "Two", id: "2");
                ui.TabsTab(value: "3", text: "Three", id: "3");
            }
            if (!panels)
                return;
            Panel(ui, "1", "apply-1");
            Panel(ui, "2", "apply-2");
            Panel(ui, "3", "apply-3");
        }
    }

    [FramePath]
    static void Panel(
        Ui ui,
        string value,
        string button,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.TabsPanel(value: value, file: file, line: line))
        using (
            ui.Box(
                width: 60,
                height: 24,
                focusable: true,
                onClick: Callback.Of(static () => { }),
                id: button
            )
        ) { }
    }
}

internal sealed class TabBoard
{
    public readonly TabDragGroup Group = new();
    public readonly List<TabStrip> Strips = [];
    public readonly ValueLog<TabEvent> Log = new(static e => e.Spelled());
    public readonly Callback<TabDrag> Dragged;
    public bool Quiet;
    public int Reorders;

    public TabBoard() => Dragged = Callback<TabDrag>.Of(this, static (b, d) => b.Moved(d));

    public TabStrip Add(string key, params string[] tabs)
    {
        var strip = new TabStrip(this, key);
        foreach (var tab in tabs)
            strip.Tabs.Add(tab);
        Strips.Add(strip);
        return strip;
    }

    public string Order =>
        string.Join(
            " | ",
            Strips.Where(static s => s.Mounted).Select(static s => string.Join(",", s.Tabs))
        );

    void Moved(TabDrag drag)
    {
        Log.Add(new TabEvent("drag", drag.Value, drag.Over, drag.Position));
        Group.Hint(null, 0);
    }

    public static string Seams(UiDriver driver)
    {
        var seams = new List<string>();
        foreach (var line in driver.Draw().Lines)
        {
            var at = line.IndexOf("/Canvas", StringComparison.Ordinal);
            var draw = line.IndexOf(": line ", StringComparison.Ordinal);
            if (at < 0 || draw < 0)
                continue;
            var strip = line[..at];
            strip = strip[(strip.LastIndexOf('#') + 1)..];
            var ends = line[(draw + ": line ".Length)..];
            seams.Add($"{strip} {ends[..ends.IndexOf(" width", StringComparison.Ordinal)]}");
        }
        return string.Join(" ; ", seams);
    }

    public TabStrip Named(UiKey key)
    {
        foreach (var strip in Strips)
        {
            if ((UiKey)strip.Key == key)
                return strip;
        }
        throw new InvalidOperationException("No strip has the key.");
    }

    [FramePath]
    public void Render(
        Ui ui,
        bool grouped = false,
        bool reorderable = true,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Box(direction: Direction.Column, align: Align.Start, file: file, line: line))
            foreach (var strip in Strips)
                if (strip.Mounted)
                    TabStrip.Render(ui, strip, grouped ? Group : null, reorderable, key: strip.Key);
    }
}

internal sealed class TabStrip
{
    public readonly TabBoard Board;
    public readonly string Key;
    public readonly ObservableList<string> Tabs = new();
    public readonly Callback<TabReorder> Reorder;
    public readonly Callback<TabMove> Move;
    public readonly Callback<TabTearOff> TearOff;
    public readonly Callback<UiKey> End;
    public Callback<TabDrag> Drag { get; set; }
    public string? HiddenTab { get; set; }
    public float? Height { get; set; }
    public float? Width { get; set; }
    public bool Hidden { get; set; }
    public bool Mounted { get; set; } = true;

    public TabStrip(TabBoard board, string key)
    {
        Board = board;
        Key = key;
        Reorder = Callback<TabReorder>.Of(this, static (s, r) => s.Reordered(r));
        Move = Callback<TabMove>.Of(this, static (s, m) => s.Moved(m));
        TearOff = Callback<TabTearOff>.Of(this, static (s, t) => s.Torn(t));
        End = Callback<UiKey>.Of(this, static (s, v) => s.Ended(v));
    }

    void Torn(TabTearOff t) => Board.Log.Add(new TabEvent("tear", t.Value, null, t.Position));

    void Ended(UiKey value)
    {
        if (!Board.Quiet)
            Board.Log.Add(new TabEvent("end", value, null, default));
    }

    void Reordered(TabReorder r)
    {
        Board.Reorders++;
        if (!Board.Quiet)
            Board.Log.Add(new TabEvent("reorder", r.Value, null, default, r.From, r.To));
        Tabs.Move(r.From, r.To);
    }

    void Moved(TabMove m)
    {
        var tab = TabLog.Name(m.Value);
        Board.Log.Add(new TabEvent("move", m.Value, m.Target, default, To: m.Gap));
        Tabs.Remove(tab);
        var target = Board.Named(m.Target).Tabs;
        target.Insert(Math.Min(m.Gap, target.Count), tab);
    }

    [FramePath]
    public static void Render(
        Ui ui,
        TabStrip strip,
        TabDragGroup? group,
        bool reorderable,
        bool stacked = false,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (
            ui.Tabs(
                width: strip.Width ?? 320,
                height: strip.Height is { } height ? height : Length.Auto,
                reorderable: reorderable,
                dragGroup: group,
                groupKey: strip.Key,
                onReorder: strip.Reorder,
                onTabMove: strip.Move,
                onTabTearOff: strip.TearOff,
                onTabDrag: strip.Drag,
                onTabDragEnd: strip.End,
                hidden: strip.Hidden,
                position: stacked ? Position.Absolute : default,
                id: strip.Key,
                key: key,
                file: file,
                line: line
            )
        )
        {
            using (ui.TabsList())
                foreach (var tab in strip.Tabs)
                    ui.TabsTab(
                        value: tab,
                        text: tab,
                        width: 80,
                        hidden: tab == strip.HiddenTab,
                        key: tab,
                        id: tab
                    );
            foreach (var tab in strip.Tabs)
                using (ui.TabsPanel(value: tab, key: tab))
                using (ui.Box(height: 40)) { }
        }
    }
}

internal readonly record struct TabEvent(
    string Verb,
    UiKey Tab,
    UiKey? Other,
    Vector2 At,
    int From = 0,
    int To = 0
)
{
    public string Spelled()
    {
        var tab = TabLog.Name(Tab);
        var other = Other is { } key ? TabLog.Name(key) : "-";
        return Verb switch
        {
            "drag" => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"drag {tab} {At.X},{At.Y} {other}"
            ),
            "tear" => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"tear {tab} {At.X},{At.Y}"
            ),
            "reorder" => $"reorder {tab} {From} {To}",
            "move" => $"move {tab} {other} {To}",
            _ => $"end {tab}",
        };
    }
}
