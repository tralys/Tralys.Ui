namespace Tralys.Ui;

public sealed partial class UiView
{
    /// <summary>Throws when the tree has come apart: a node, host, payload or hook still in it that went back to its
    /// pool, a child that names another parent, or sibling links that disagree.</summary>
    internal void CheckIntegrity() => Check(_root, _root._parent);

    static void Check(Node node, Node? parent)
    {
        if (node.IsSpare)
            throw Faults.Broken(node, "is back in its pool but still in the tree");
        if (!ReferenceEquals(node._parent, parent))
            throw Faults.Broken(node, "names another parent than the one holding it");
        if (node.Host is { IsSpare: true })
            throw Faults.Broken(node, "has a host back in its pool");
        if (node.Payload is { IsSpare: true })
            throw Faults.Broken(node, "has a payload back in its pool");
        if (node.Hooks is { IsSpare: true })
            throw Faults.Broken(node, "has a hook list back in its pool");
        if (node.Hooks is { } hooks)
        {
            for (var i = 0; i < hooks.Items.Count; i++)
            {
                if (hooks.Items[i].IsSpare)
                    throw Faults.Broken(node, "keeps a hook back in its pool");
            }
        }
        Node? previous = null;
        for (var child = node._first; child is not null; child = child._next)
        {
            if (!ReferenceEquals(child._prev, previous))
                throw Faults.Broken(
                    child,
                    "names another sibling before it than the one before it"
                );
            Check(child, node);
            previous = child;
        }
        if (!ReferenceEquals(node._last, previous))
            throw Faults.Broken(node, "names another last child than its last");
    }
}
