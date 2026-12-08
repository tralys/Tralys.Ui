using System.Text.RegularExpressions;

namespace Tralys.Ui.Mcp;

/// <summary>One line of a <c>ui_snapshot</c>: a node an agent can act on, by the ref the snapshot gave it.</summary>
/// <param name="Ref">What the input tools take to act on it, until the next input.</param>
/// <param name="Type">Its component's name, or its node kind, in lower case.</param>
/// <param name="Label">Its id, its first text or the tooltip that names it.</param>
/// <param name="Value">Its <c>Value</c> prop, when that is a flag or a number.</param>
/// <param name="Selected">Whether it is selected.</param>
/// <param name="Focused">Whether it has focus.</param>
/// <param name="Disabled">Whether it is disabled.</param>
/// <param name="View">The name of the view the node is in.</param>
/// <param name="Depth">How many listed nodes it sits under in its view.</param>
/// <param name="Index">Its place in the snapshot's order.</param>
/// <param name="Parent">The index of the listed node it sits under, or -1.</param>
public sealed record UiSnapshotNode(
    string Ref,
    string Type,
    string? Label,
    string? Value,
    bool Selected,
    bool Focused,
    bool Disabled,
    string View,
    int Depth,
    int Index,
    int Parent
)
{
    /// <summary>Whether the node is of <paramref name="type"/>, ignoring case, and labelled
    /// <paramref name="label"/> when one is given.</summary>
    public bool Is(string type, string? label = null) =>
        string.Equals(Type, type, StringComparison.OrdinalIgnoreCase)
        && (label is null || string.Equals(Label, label, StringComparison.Ordinal));

    public override string ToString() => $"{Type} \"{Label}\" [{Ref}]";
}

/// <summary>A parsed <c>ui_snapshot</c>, each view's nesting rebuilt from its indent.</summary>
public sealed partial class UiSnapshotTree
{
    readonly List<UiSnapshotNode> _nodes = [];

    UiSnapshotTree() { }

    /// <summary>The nodes in the snapshot's order.</summary>
    public IReadOnlyList<UiSnapshotNode> Nodes => _nodes;

    /// <summary>Reads the text <c>ui_snapshot</c> answered with; a line that is neither a view's header nor a node is
    /// skipped.</summary>
    public static UiSnapshotTree Parse(string snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var tree = new UiSnapshotTree();
        var parents = new Stack<UiSnapshotNode>();
        var view = "";
        foreach (var line in snapshot.Split('\n'))
        {
            if (Header().Match(line) is { Success: true } header)
            {
                view = header.Groups["view"].Value;
                parents.Clear();
                continue;
            }
            var match = Line().Match(line);
            if (!match.Success)
                continue;

            var depth = match.Groups["indent"].Length / 2;
            while (parents.Count > 0 && parents.Peek().Depth >= depth)
                parents.Pop();

            var node = new UiSnapshotNode(
                match.Groups["ref"].Value,
                match.Groups["type"].Value,
                match.Groups["label"].Success ? Unescape(match.Groups["label"].Value) : null,
                match.Groups["value"].Success ? match.Groups["value"].Value : null,
                match.Groups["selected"].Success,
                match.Groups["focused"].Success,
                match.Groups["disabled"].Success,
                view,
                depth,
                tree._nodes.Count,
                parents.Count > 0 ? parents.Peek().Index : -1
            );
            tree._nodes.Add(node);
            parents.Push(node);
        }
        return tree;
    }

    /// <summary>The first node <paramref name="match"/> matches.</summary>
    public UiSnapshotNode? Find(Func<UiSnapshotNode, bool> match) => _nodes.FirstOrDefault(match);

    /// <summary>The first node of <paramref name="type"/>, labelled <paramref name="label"/> when one is given.</summary>
    public UiSnapshotNode? Find(string type, string? label = null) => Find(n => n.Is(type, label));

    /// <summary>The first node <paramref name="match"/> matches under the first node <paramref name="scope"/>
    /// matches.</summary>
    public UiSnapshotNode? FindWithin(
        Func<UiSnapshotNode, bool> scope,
        Func<UiSnapshotNode, bool> match
    ) => Find(scope) is { } root ? Descendants(root).FirstOrDefault(match) : null;

    /// <summary>The first node after <paramref name="anchor"/> in the snapshot's order that
    /// <paramref name="match"/> matches, such as a row's own button after its label.</summary>
    public UiSnapshotNode? After(UiSnapshotNode anchor, Func<UiSnapshotNode, bool> match) =>
        _nodes.Skip(anchor.Index + 1).FirstOrDefault(match);

    /// <summary>The nodes listed under <paramref name="root"/>.</summary>
    public IEnumerable<UiSnapshotNode> Descendants(UiSnapshotNode root)
    {
        for (var i = root.Index + 1; i < _nodes.Count && _nodes[i].Depth > root.Depth; i++)
            yield return _nodes[i];
    }

    /// <summary>The top-level node <paramref name="node"/> lies under, such as the window it is in.</summary>
    public UiSnapshotNode Root(UiSnapshotNode node)
    {
        while (node.Parent >= 0)
            node = _nodes[node.Parent];
        return node;
    }

    /// <summary>Whether <paramref name="node"/> lies under <paramref name="ancestor"/>.</summary>
    public bool IsWithin(UiSnapshotNode node, UiSnapshotNode ancestor)
    {
        for (var at = node; at.Parent >= 0; at = _nodes[at.Parent])
        {
            if (at.Parent == ancestor.Index)
                return true;
        }
        return false;
    }

    static string Unescape(string label) =>
        Escaped()
            .Replace(
                label,
                static escape =>
                    escape.Groups["char"].Value switch
                    {
                        "n" => "\n",
                        "r" => "\r",
                        var other => other,
                    }
            );

    [GeneratedRegex("""\\(?<char>.)""")]
    private static partial Regex Escaped();

    [GeneratedRegex("""^# view (?<view>.+?)\s*$""")]
    private static partial Regex Header();

    [GeneratedRegex(
        """^(?<indent> *)- (?<type>\S+)(?: "(?<label>(?:[^"\\]|\\.)*)")?(?<selected> selected)?(?<focused> focused)?(?: value=(?<value>\S+))? \[ref=(?<ref>e\d+)\](?<disabled> \[disabled\])?\s*$"""
    )]
    private static partial Regex Line();
}
