namespace Tralys.Ui.Testing;

/// <summary>Queries over a node and the nodes under it, in tree order, or over the nodes above it. Below a node they
/// leave out the rows a virtual list keeps spare (<see cref="Node.IsSpareRow"/>) and what those hold.</summary>
public static class NodeQueries
{
    /// <summary>Every node at or under <paramref name="within"/> that <paramref name="match"/> takes.</summary>
    public static IReadOnlyList<Node> All(this Node within, Func<Node, bool> match)
    {
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(match);
        var found = new List<Node>();
        Collect(within, static (node, match) => match(node), match, found);
        return found;
    }

    /// <summary>The one node at or under <paramref name="within"/> that <paramref name="match"/> takes.</summary>
    /// <exception cref="InvalidOperationException">None does, or more than one.</exception>
    public static Node Single(this Node within, Func<Node, bool> match)
    {
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(match);
        return Single(within, static (node, match) => match(node), match, "matching");
    }

    /// <summary>Whether <paramref name="match"/> takes a node at or under <paramref name="within"/>.</summary>
    public static bool Any(this Node within, Func<Node, bool> match)
    {
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(match);
        return Any(within, static (node, match) => match(node), match);
    }

    /// <summary>The nearest node above <paramref name="node"/> that <paramref name="match"/> takes; null when none
    /// does.</summary>
    public static Node? Above(this Node node, Func<Node, bool> match)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(match);
        for (var at = node.Parent; at is not null; at = at.Parent)
        {
            if (match(at))
                return at;
        }
        return null;
    }

    internal static Node Single<TState>(
        Node within,
        Func<Node, TState, bool> match,
        TState state,
        string what
    )
    {
        var found = new List<Node>();
        Collect(within, match, state, found);
        return found.Count == 1
            ? found[0]
            : throw new InvalidOperationException(
                $"Expected one node {what}, found {found.Count}."
            );
    }

    internal static void Collect<TState>(
        Node within,
        Func<Node, TState, bool> match,
        TState state,
        List<Node> found
    )
    {
        if (match(within, state))
            found.Add(within);
        foreach (var child in within.Children)
        {
            if (!child.IsSpareRow)
                Collect(child, match, state, found);
        }
    }

    internal static bool Any<TState>(Node within, Func<Node, TState, bool> match, TState state)
    {
        if (match(within, state))
            return true;
        foreach (var child in within.Children)
        {
            if (!child.IsSpareRow && Any(child, match, state))
                return true;
        }
        return false;
    }
}
