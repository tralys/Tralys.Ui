namespace Tralys.Ui.Gallery.Stories;

/// <summary>A row of a story's tree: a name, the rows within it, whether it is locked, and what it counts.</summary>
sealed class Branch(int id, string name, Branch[] children) : TreeRow
{
    public static readonly KeyOf<Branch> Key = static b => b.Id;

    public static readonly TextOf<Branch> Named = static b => b.Name;

    public int Id { get; } = id;

    public string Name { get; } = name;

    public Branch[] Children { get; } = children;

    public bool Locked { get; init; }

    public int Badge { get; init; }
}

/// <summary>A story's tree of branches as the rows a tree shows, laid out once.</summary>
sealed class Forest : ITreeChildren<Branch>
{
    readonly Branch[] _roots;

    Forest(Branch[] roots, Branch? selected = null)
    {
        _roots = roots;
        Selected = selected is null ? default(UiKey) : selected.Id;
        Rows = new TreeRows<Branch>(this);
        Rows.Refresh();
    }

    public TreeRows<Branch> Rows { get; }

    public UiKey Selected { get; }

    public int ChildCount(Branch? parent) => (parent?.Children ?? _roots).Length;

    public Branch ChildAt(Branch? parent, int index) => (parent?.Children ?? _roots)[index];

    public static Forest Staff()
    {
        var b = new Builder();
        return new([
            b.Open(
                "Staff",
                b.Open("Engineers", b.Leaf("Alice (Lv 42)"), b.Leaf("Dave (Lv 31)")),
                b.Shut("Designers", b.Leaf("Bob (Lv 38)"))
            ),
            b.Shut("Contractors", b.Leaf("Erin (Lv 1)"), b.Leaf("Frank (Lv 99)")),
        ]);
    }

    public static Forest Lisbon()
    {
        var b = new Builder();
        var bakery = b.Leaf("Bakery");
        return new(
            [b.Open("Lisbon", b.Open("Baixa", b.Open("Shops", bakery, b.Leaf("Pharmacy"))))],
            bakery
        );
    }

    public static Forest Locks()
    {
        var b = new Builder();
        return new([
            b.Open("Unlocked", b.Leaf("Reports"), b.Locked("Payroll (locked)")),
            b.Locked("Locked branch", b.Leaf("Hidden")),
        ]);
    }

    public static Forest LongLabels()
    {
        var b = new Builder();
        var child = b.Leaf("A child whose name also runs past the edge");
        return new([b.Open("A folder whose name runs much wider than the tree", child)], child);
    }

    public static Forest Atlas()
    {
        var b = new Builder();
        return new([
            b.Open("Portugal", b.Leaf("Porto"), b.Leaf("Faro")),
            b.Open("Japan", b.Open("Tokyo", b.Leaf("Shibuya"), b.Leaf("Ginza")), b.Leaf("Kyoto")),
            b.Shut("Kenya", b.Leaf("Nairobi")),
        ]);
    }

    /// <summary>Ten regions of ten towns of ten districts, 1,110 rows; with <paramref name="opened"/>, the first region
    /// and its first town open.</summary>
    public static Forest Thousand(bool opened)
    {
        var b = new Builder();
        var regions = b.Nest(3, "Region");
        if (opened)
        {
            regions[0].IsExpanded = true;
            regions[0].Children[0].IsExpanded = true;
        }
        return new(regions);
    }

    public static Forest States()
    {
        var b = new Builder();
        var selected = b.Leaf("Selected leaf");
        return new(
            [
                b.Open(
                    "Open, with a selected leaf",
                    selected,
                    b.Locked("Disabled leaf"),
                    b.Shut("Shut, with leaves", b.Leaf("Hidden until opened"))
                ),
                new Branch(b.Next(), "An element header", []) { Badge = 2 },
            ],
            selected
        );
    }

    /// <summary>This repository's docking sources as a solution explorer shows them, the split view's file
    /// selected.</summary>
    public static Forest Solution()
    {
        var b = new Builder();
        var selected = b.Leaf("DockSplitView.cs");
        return new(
            [
                b.Open(
                    "Tralys.Ui.slnx",
                    b.Open(
                        "src",
                        b.Open(
                            "Tralys.Ui.Docking",
                            b.Open(
                                "Components",
                                b.Leaf("Dock.cs"),
                                b.Leaf("DockFloat.cs"),
                                b.Leaf("DockModel.cs"),
                                b.Leaf("DockOverlay.cs"),
                                selected,
                                b.Leaf("DockTabGroup.cs"),
                                b.Leaf("DockWindows.cs")
                            ),
                            b.Shut(
                                "Model",
                                b.Leaf("DockManager.cs"),
                                b.Leaf("DockNode.cs"),
                                b.Leaf("LayoutSerializer.cs")
                            ),
                            b.Leaf("PublicAPI.Shipped.txt")
                        ),
                        b.Shut("Tralys.Ui", b.Leaf("Tralys.Ui.csproj")),
                        b.Shut("Tralys.Ui.Engine", b.Leaf("Tralys.Ui.Engine.csproj"))
                    ),
                    b.Shut("tests", b.Leaf("Tralys.Ui.Docking.Tests"))
                ),
            ],
            selected
        );
    }

    public static Forest Levels()
    {
        var b = new Builder();
        return new([b.Open("First level", b.Open("Second level", b.Leaf("Third level")))]);
    }

    sealed class Builder
    {
        int _next;

        public int Next() => _next++;

        public Branch Leaf(string name) => new(_next++, name, []);

        public Branch Locked(string name, params Branch[] children) =>
            new(_next++, name, children) { Locked = true };

        public Branch Shut(string name, params Branch[] children) => new(_next++, name, children);

        public Branch Open(string name, params Branch[] children) =>
            new(_next++, name, children) { IsExpanded = true };

        public Branch[] Nest(int depth, string kind)
        {
            var branches = new Branch[10];
            for (var i = 0; i < branches.Length; i++)
                branches[i] = new(
                    _next++,
                    $"{kind} {i + 1}",
                    depth > 1 ? Nest(depth - 1, depth == 3 ? "Town" : "District") : []
                );
            return branches;
        }
    }
}
