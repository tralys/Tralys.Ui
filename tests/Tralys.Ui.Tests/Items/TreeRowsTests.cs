using System.Runtime.CompilerServices;
using Tralys.Ui.Controls;
using Tralys.Ui.Mvvm;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class TreeRowsTests
{
    [Test]
    public async Task AFilter_ShowsEachMatchBeneathEveryRowAboveIt_AndNoOtherRow()
    {
        var forest = Forest.Fleet();
        var rows = forest.Rows();
        rows.Filter = new RowFilter<Node>(Query<Node, bool>.Of(static node => node.Name == "Ace"));

        await Assert
            .That(Names(rows))
            .IsEquivalentTo(["Fleet", "Wing", "Ace"], CollectionOrdering.Matching);
        await Assert.That(Depths(rows)).IsEquivalentTo([0, 1, 2], CollectionOrdering.Matching);
        await Assert.That(rows[1].HasChildren && !rows[2].HasChildren).IsTrue();
    }

    [Test]
    public async Task ACollapsedRow_HidesEveryRowBeneathIt_WhichShowAsTheyWereOnceItExpands()
    {
        var forest = Forest.Fleet();
        var rows = forest.Rows();
        var all = Names(rows);

        forest.Find("Fleet").IsExpanded = false;
        var collapsed = Names(rows);
        forest.Find("Fleet").IsExpanded = true;

        await Assert
            .That(all)
            .IsEquivalentTo(
                ["Fleet", "Wing", "Ace", "Rookie", "Tanker", "Depot", "Crate"],
                CollectionOrdering.Matching
            );
        await Assert
            .That(collapsed)
            .IsEquivalentTo(["Fleet", "Depot", "Crate"], CollectionOrdering.Matching);
        await Assert.That(Names(rows)).IsEquivalentTo(all, CollectionOrdering.Matching);
    }

    [Test]
    public async Task LayingTheRowsOut_ReadsNoRowTracked_SoARenderThatLaysThemOutDependsOnNone()
    {
        var forest = Forest.Fleet();
        var render = new Render();

        using (Observation.Track(render))
            forest.Rows();

        await Assert.That(render.Dependencies.Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnderAFilter_ARowAShutRowHides_StillShowsWhereAnOpenOneHoldsIt()
    {
        var shared = new Leaf(3, "Shared");
        var grove = new Grove(new Leaf(1, "Shut", shared), new Leaf(2, "Open", shared).Open());

        grove.Rows.Filter = new RowFilter<Leaf>(
            Query<Leaf, bool>.Of(static leaf => leaf.Name == "Shared")
        );

        await Assert.That(Trees.Shown(grove)).IsEqualTo("Shut Open Shared");
    }

    [Test]
    public async Task AComparer_OrdersEachRowsChildren_BeneathTheirOwnRow()
    {
        var forest = Forest.Fleet();
        var rows = forest.Rows();

        rows.Comparer = Comparer<Node>.Create(
            static (a, b) => string.CompareOrdinal(b.Name, a.Name)
        );

        await Assert
            .That(Names(rows))
            .IsEquivalentTo(
                ["Fleet", "Wing", "Rookie", "Ace", "Tanker", "Depot", "Crate"],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task AFiltersRefresh_LaysOutATreeListenedTo_AndOneUnheardOnceItIsListenedTo()
    {
        var rows = Forest.Fleet().Rows();
        var shown = "Ace";
        var filter = new RowFilter<Node>(Query<Node, bool>.Of(node => node.Name == shown));
        rows.Filter = filter;

        shown = "Crate";
        filter.Refresh();
        rows.AddListener(new Deaf());
        var caughtUp = Names(rows);
        shown = "Tanker";
        filter.Refresh();

        await Assert.That(caughtUp).IsEquivalentTo(["Depot", "Crate"], CollectionOrdering.Matching);
        await Assert
            .That(Names(rows))
            .IsEquivalentTo(["Fleet", "Tanker"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AFaultInjectedInAFiltersRefresh_LandsBeneathTheTree_WhichStillLaysItsRowsOut()
    {
        var rows = Forest.Fleet().Rows();
        var shown = new HashSet<string> { "Ace" };
        var filter = new RowFilter<Node>(Query<Node, bool>.Of(node => shown.Contains(node.Name)));
        rows.Filter = filter;
        rows.AddListener(new Deaf());

        UserCode.Inject(0, 0);
        filter.Refresh();
        var walked = UserCode.Calls;
        shown.Add("Rookie");
        var faulted = Injection.FaultsCall(walked + 1, filter.Refresh);

        await Assert.That(faulted).IsTrue();
        await Assert
            .That(Names(rows))
            .IsEquivalentTo(["Fleet", "Wing", "Ace", "Rookie"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AWalkThatThrows_LeavesTheNextRefreshLayingOutEveryRow()
    {
        var forest = Forest.Fleet();
        var rows = forest.Rows();
        var all = Names(rows);

        forest.FailsOnce = forest.Find("Wing");
        await Assert.That(() => rows.Refresh()).Throws<InvalidOperationException>();
        rows.Refresh();

        await Assert.That(Names(rows)).IsEquivalentTo(all, CollectionOrdering.Matching);
    }

    [Test]
    public async Task ARowsHandlerThrowingAsTheTreeLaysItOut_LeavesNoRowLaidOutTwice()
    {
        var forest = Forest.Fleet();
        var rows = forest.Rows();
        var throws = true;
        forest.Find("Wing").PropertyChanged += (_, _) =>
        {
            if (!throws)
                return;
            throws = false;
            throw new InvalidOperationException("A row's handler failed.");
        };

        await Assert
            .That(() =>
                rows.Filter = new RowFilter<Node>(
                    Query<Node, bool>.Of(static node => node.Name is "Wing" or "Tanker")
                )
            )
            .Throws<InvalidOperationException>();
        rows.Refresh();

        await Assert
            .That(Names(rows))
            .IsEquivalentTo(["Fleet", "Wing", "Tanker"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ATreeNoLongerListenedTo_IsNotKeptAliveByAFilterThatOutlivesIt()
    {
        var filter = new RowFilter<Node>(Query<Node, bool>.Of(static _ => true));
        var tree = FilteredThenLeft(filter);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await Assert.That(tree.IsAlive).IsFalse();
        GC.KeepAlive(filter);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference FilteredThenLeft(RowFilter filter)
    {
        var rows = Forest.Fleet().Rows();
        rows.Filter = filter;
        var listener = new Deaf();
        rows.AddListener(listener);
        rows.RemoveListener(listener);
        return new WeakReference(rows);
    }

    static List<string> Names(TreeRows<Node> rows) => [.. rows.Select(static row => row.Name)];

    static List<int> Depths(TreeRows<Node> rows) => [.. rows.Select(static row => row.Depth)];

    sealed class Render : IChangeObserver
    {
        Dependencies _dependencies;

        public ref Dependencies Dependencies => ref _dependencies;

        public void OnChanged(object source, int property) { }
    }

    /// <summary>A node of a test tree, holding its children.</summary>
    sealed class Node(string name, params Node[] children) : TreeRow
    {
        public string Name { get; } = name;

        public Node[] Children { get; } = children;

        public override string ToString() => Name;
    }

    /// <summary>A test tree, every row expanded.</summary>
    sealed class Forest : ITreeChildren<Node>
    {
        readonly Node[] _roots;

        public Forest(params Node[] roots)
        {
            _roots = roots;
            foreach (var root in roots)
                Expand(root);
        }

        public static Forest Fleet() =>
            new(
                new Node(
                    "Fleet",
                    new Node("Wing", new Node("Ace"), new Node("Rookie")),
                    new Node("Tanker")
                ),
                new Node("Depot", new Node("Crate"))
            );

        public TreeRows<Node> Rows()
        {
            var rows = new TreeRows<Node>(this);
            rows.Refresh();
            return rows;
        }

        public Node? FailsOnce { get; set; }

        public Node Find(string name) =>
            Find(_roots, name) ?? throw new InvalidOperationException($"No node is named {name}.");

        public int ChildCount(Node? parent)
        {
            if (parent is not null && ReferenceEquals(parent, FailsOnce))
            {
                FailsOnce = null;
                throw new InvalidOperationException("The children failed to load.");
            }
            return (parent?.Children ?? _roots).Length;
        }

        public Node ChildAt(Node? parent, int index) => (parent?.Children ?? _roots)[index];

        static void Expand(Node node)
        {
            node.IsExpanded = true;
            foreach (var child in node.Children)
                Expand(child);
        }

        static Node? Find(Node[] nodes, string name)
        {
            foreach (var node in nodes)
            {
                if (node.Name == name)
                    return node;
                if (Find(node.Children, name) is { } found)
                    return found;
            }
            return null;
        }
    }
}
