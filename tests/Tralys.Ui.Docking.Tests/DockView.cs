using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Docking.Tests;

/// <summary>A dock over a manager with an element docked at each position given, in a 1000 by 700 view; an element's
/// panel shows its content when that is a string.</summary>
sealed class DockView
{
    internal static readonly Slot<DockElement> Text = Slot<DockElement>.Of(
        static (ui, element, _) =>
        {
            if (element.Content is string text)
                ui.Text(text);
        }
    );

    public DockView(params (string Id, DockPosition Position)[] docked)
        : this(Docked(docked)) { }

    public DockView(
        DockManager manager,
        IDockWindowHost? host = null,
        Slot<DockElement> content = default,
        bool centerDockable = true
    )
    {
        Manager = manager;
        Shown = manager;
        Host = host;
        Content = content.IsEmpty ? Text : content;
        CenterDockable = centerDockable;
        Ui = UiDriver.Render(
            ui =>
            {
                if (Mounted)
                    ui.Dock(
                        manager: Shown,
                        content: Content,
                        windowHost: Host,
                        centerDockable: CenterDockable,
                        onResize: Callback.Of(this, static d => d.Resizes++)
                    );
            },
            size: new Size(1000f, 700f)
        );
    }

    public DockManager Manager { get; }

    public DockManager? Shown { get; set; }

    public bool Mounted { get; set; } = true;

    public IDockWindowHost? Host { get; set; }

    public Slot<DockElement> Content { get; }

    public bool CenterDockable { get; set; }

    public int Resizes { get; private set; }

    public UiDriver Ui { get; }

    /// <summary>A dock with c and d split in the centre, d to <paramref name="side"/> of c, beside
    /// <paramref name="others"/>.</summary>
    public static DockView SideBySide(
        DockDirection side = DockDirection.Right,
        params (string Id, DockPosition Position)[] others
    )
    {
        var dock = new DockView([
            .. others,
            ("c", DockPosition.Center),
            ("d", DockPosition.Center),
        ]);
        dock.Manager.DockRelativeTo(dock["d"], dock["c"], side);
        dock.Ui.Settle();
        return dock;
    }

    public static DockManager NewManager(params string[] ids)
    {
        var manager = new DockManager();
        foreach (var id in ids)
            manager.Add(id);
        return manager;
    }

    public static DockManager Docked(params (string Id, DockPosition Position)[] docked)
    {
        var manager = new DockManager();
        foreach (var (id, position) in docked)
            manager.Add(id, position);
        return manager;
    }

    public DockElement this[string id] => Manager.Element(id);

    /// <summary>The tab of the element titled <paramref name="title"/>.</summary>
    public Node Tab(string title) => Tab(Ui.Root, title);

    public static Node Tab(Node root, string title) =>
        RootOf(Single(root, node => IsTabOf(node, title)));

    /// <summary>The tab group that shows <paramref name="element"/>: the one holding its tab, or for a panel alone in a
    /// floating window, which shows no tab, the group under the window's title.</summary>
    public Node Strip(DockElement element) =>
        RootOf(
            (
                Any(Ui.Root, node => IsTabOf(node, element.Title))
                    ? Above(Tab(element.Title), typeof(DockTabGroup))
                : Above(Title(element.Title), typeof(DockFloat)) is { } window
                    ? Single(window, node => node.Component == typeof(DockTabGroup))
                : null
            )
                ?? throw new InvalidOperationException(
                    $"The tab of '{element.Title}' is in no group."
                )
        );

    /// <summary>Whether <paramref name="node"/> or a node under it is text reading <paramref name="text"/>.</summary>
    public static bool Shows(Node node, string text) => Any(node, at => IsText(at, text));

    public static bool IsText(Node node, string text) =>
        node.Kind == NodeKind.Text && node.Text.SequenceEqual(text);

    public static bool IsTabOf(Node node, string title) =>
        node.Component == typeof(Tabs.Tab) && Shows(node, title);

    /// <summary>Whether <paramref name="node"/> is a floating panel's title bar, the one showing
    /// <paramref name="title"/> unless that is null.</summary>
    public static bool IsTitleOf(Node node, string? title) =>
        node.Component == typeof(DockFloatTitle) && (title is null || Shows(node, title));

    /// <summary>The title bar of the one floating panel, or of the one with <paramref name="title"/>.</summary>
    public Node Title(string? title = null) => Title(Ui.Root, title);

    public static Node Title(Node root, string? title = null) =>
        RootOf(Single(root, node => IsTitleOf(node, title)));

    /// <summary>Holds <paramref name="from"/> and drags it past the drag threshold to <paramref name="to"/>, still
    /// holding.</summary>
    public HeldPointer Drag(Node from, Vector2 to) => Drag(Ui, from, to);

    /// <inheritdoc cref="Drag(Node, Vector2)"/>
    public static HeldPointer Drag(UiDriver ui, Node from, Vector2 to)
    {
        var mouse = ui.Hold(from);
        mouse.MoveBy(new Vector2(10f, 0f));
        mouse.MoveTo(to);
        return mouse;
    }

    public Node Overlay => RootOf(Single(Ui.Root, node => node.Component == typeof(DockOverlay)));

    public bool OverlayShown => Overlay.Children.MoveNext();

    /// <summary>The overlay's boxes <paramref name="size"/> square: 48 for the compass, 40 for the root indicators.</summary>
    public List<Node> Boxes(float size) =>
        All(Overlay, node => node.ViewBounds.Width == size && node.ViewBounds.Height == size);

    public List<Node> Compass => Boxes(DockLook.CompassSize);

    public List<Node> Indicators => Boxes(DockLook.RootSize);

    /// <summary>The previews of where a drop lands: the overlay's boxes that are neither indicators nor the label.</summary>
    public List<Node> Previews
    {
        get
        {
            var previews = new List<Node>();
            foreach (var child in Overlay.Children)
            {
                var size = child.ViewBounds.Width;
                if (
                    size != DockLook.CompassSize
                    && size != DockLook.RootSize
                    && !Any(child, node => node.Kind == NodeKind.Text)
                )
                    previews.Add(child);
            }
            return previews;
        }
    }

    /// <summary>The handles of the edges, then those of the splits inside the regions, in tree order.</summary>
    public List<Node> Handles(bool nested) =>
        All(
                Ui.Root,
                node =>
                    node.Kind == NodeKind.Component
                    && node.Component == typeof(ResizeHandle)
                    && (Above(node, typeof(DockSplitView)) is not null) == nested
            )
            .ConvertAll(RootOf);

    /// <summary>The width of the region <paramref name="element"/>'s group shows in, or 0 while it shows none.</summary>
    public float WidthOf(DockElement element) =>
        Any(Ui.Root, node => IsTabOf(node, element.Title)) ? Strip(element).ViewBounds.Width : 0f;

    public static Vector2 CentreOf(Node node) =>
        new(
            node.ViewBounds.X + node.ViewBounds.Width / 2f,
            node.ViewBounds.Y + node.ViewBounds.Height / 2f
        );

    /// <summary>The first node in or under <paramref name="node"/> that lays out with an area.</summary>
    public static Node Laid(Node node)
    {
        if (!node.ViewBounds.IsEmpty)
            return node;
        foreach (var child in node.Children)
        {
            if (Laid(child) is { ViewBounds.IsEmpty: false } found)
                return found;
        }
        return node;
    }

    public static Node RootOf(Node component)
    {
        var children = component.Children;
        return children.MoveNext() ? children.Current : component;
    }

    public static Node? Above(Node node, Type component)
    {
        for (var at = node.Parent; at is not null; at = at.Parent)
        {
            if (at.Component == component)
                return at;
        }
        return null;
    }

    public static bool Any(Node root, Func<Node, bool> match)
    {
        if (match(root))
            return true;
        foreach (var child in root.Children)
        {
            if (Any(child, match))
                return true;
        }
        return false;
    }

    public static List<Node> All(Node root, Func<Node, bool> match)
    {
        var found = new List<Node>();
        Collect(root, match, found);
        return found;
    }

    static void Collect(Node node, Func<Node, bool> match, List<Node> found)
    {
        if (match(node))
            found.Add(node);
        foreach (var child in node.Children)
            Collect(child, match, found);
    }

    static Node Single(Node root, Func<Node, bool> match)
    {
        var found = All(root, match);
        return found.Count == 1
            ? found[0]
            : throw new InvalidOperationException($"Found {found.Count} matches, not one.");
    }
}

static class DockManagerLookup
{
    /// <summary>Registers an element of <paramref name="id"/>, titled after it, and docks it at
    /// <paramref name="position"/>, or leaves it hidden.</summary>
    public static DockElement Add(
        this DockManager manager,
        string id,
        DockPosition position = DockPosition.None,
        DockType type = DockType.Tool
    )
    {
        var element = new DockElement(id, id, type);
        manager.Register(element);
        return manager.Placed(element, position);
    }

    /// <summary>Registers <paramref name="source"/> and docks its element at <paramref name="position"/>, or leaves
    /// it hidden.</summary>
    public static DockElement Add(
        this DockManager manager,
        IDockSource source,
        DockPosition position = DockPosition.None,
        DockType type = DockType.Tool
    ) => manager.Placed(manager.Register(source, type), position);

    static DockElement Placed(this DockManager manager, DockElement element, DockPosition position)
    {
        if (position != DockPosition.None)
            manager.Dock(element, position);
        return element;
    }

    public static DockElement Element(this DockManager manager, string id) =>
        manager.GetElement(id)
        ?? throw new InvalidOperationException($"No element '{id}' is registered.");

    // [a b*] is a group showing b, H(… …) and V(… …) splits beside and above each other, - an empty region.
    public static string Shape(this DockManager manager, DockPosition position) =>
        manager.Shape(manager.Region(position));

    public static string Shape(this DockManager manager, DockNode? node) =>
        node switch
        {
            DockTabs tabs =>
                $"[{string.Join(" ", tabs.Elements.Select(e => ReferenceEquals(e, manager.ActiveTabOf(tabs)) ? e.Id + "*" : e.Id))}]",
            DockSplit split =>
                $"{(split.Orientation == SplitOrientation.Horizontal ? "H" : "V")}({manager.Shape(split.First)} {manager.Shape(split.Second)})",
            _ => "-",
        };

    public static string Shape(this FloatingWindow window) =>
        window.Manager is { } manager ? manager.Shape(window.Tabs) : "-";

    public static DockTabs Tabs(this DockManager manager, DockElement element) =>
        manager.TabsOf(element)
        ?? throw new InvalidOperationException($"'{element.Id}' is in no group.");
}

/// <summary>A source that counts its element's closes and reopens, and renames itself and marks itself dirty on
/// demand.</summary>
sealed class RecordingSource(
    string id,
    DockPosition position = DockPosition.Center,
    string? title = null
) : DockSource(id, title ?? id)
{
    public override DockPosition DefaultPosition => position;

    public int ClosedCalls { get; private set; }

    public int Reopened { get; private set; }

    public override void OnClosed(DockClosed closed) => ClosedCalls++;

    public override void OnReopened() => Reopened++;

    public void Edit(string title)
    {
        Title = title;
        IsDirty = true;
    }
}
