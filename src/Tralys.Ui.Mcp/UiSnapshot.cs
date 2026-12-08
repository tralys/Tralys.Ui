using System.Globalization;
using System.Text;
using Tralys.Ui.Components;

namespace Tralys.Ui.Mcp;

/// <summary>Writes each view's labelled tree and keeps the ref each line gives its node until the next one. It lists the
/// library's components, the text fields and every node with an id that is shown and on screen, each view's layers
/// after its tree.</summary>
sealed class UiSnapshot
{
    static readonly string? Library = typeof(Tooltip).Namespace;

    readonly Dictionary<string, (NodeHandle Node, string View)> _refs = new(StringComparer.Ordinal);
    int _next;
    IMcpUiHost? _host;

    public bool TryGet(string id, out NodeHandle node, out string view)
    {
        var found = _refs.TryGetValue(id, out var entry);
        (node, view) = entry;
        return found;
    }

    public string Build(List<McpView> views, IMcpUiHost host)
    {
        _host = host;
        _refs.Clear();
        _next = 0;

        var text = new StringBuilder();
        foreach (var (name, view, _) in views)
        {
            text.Append("# view ").Append(name).Append('\n');
            var screen = new Rect(0f, 0f, view.Size.Width, view.Size.Height);
            Walk(view.Root, name, text, 0, screen, default);
            foreach (var layer in view.Layers)
                Walk(layer, name, text, 0, screen, default);
        }
        return text.ToString();
    }

    /// <summary>What a node takes from above: the tooltip or host label naming it, and whether it sits in a masked
    /// field.</summary>
    readonly record struct Inherited(string? Tip, bool Masked);

    void Walk(Node node, string view, StringBuilder text, int indent, Rect screen, Inherited from)
    {
        if (node.Placement.Hidden || node.Placement.Collapsed || node.IsLayoutHidden)
            return;

        from = new Inherited(
            TipText(node) ?? _host?.Label(node) ?? from.Tip,
            from.Masked || IsMasked(node)
        );
        var listed = IsInteractable(node) && IsOnScreen(node, screen);
        if (listed)
            Line(node, view, text, indent, from);

        foreach (var child in node.Children)
        {
            if (child.Layer is null)
                Walk(child, view, text, listed ? indent + 1 : indent, screen, from);
        }
    }

    void Line(Node node, string view, StringBuilder text, int indent, Inherited from)
    {
        var id = $"e{++_next}";
        _refs[id] = (node.Handle, view);

        text.Append(' ', indent * 2).Append("- ").Append(TypeName(node));

        var label = (from.Masked ? node.Id : Label(node)) ?? from.Tip;
        if (!string.IsNullOrEmpty(label))
            text.Append(" \"").Append(Escape(label)).Append('"');

        var states = node.States;
        if ((states & InputStates.Selected) != 0)
            text.Append(" selected");
        if ((states & InputStates.Focused) != 0)
            text.Append(" focused");
        var value = new ValueReader();
        if (node.DescribeProps(value) && value.Text is { } shown)
            text.Append(" value=").Append(shown);

        text.Append(" [ref=").Append(id).Append(']');
        if ((states & InputStates.Disabled) != 0)
            text.Append(" [disabled]");
        text.Append('\n');
    }

    static bool IsInteractable(Node node) =>
        node.Kind == NodeKind.EditableText
        || node.Id is not null
        || node is { Kind: NodeKind.Component, Component.Namespace: var space } && space == Library;

    static bool IsOnScreen(Node node, Rect screen) =>
        node.LaidOut is { } laidOut
        && laidOut.VisibleBounds.Intersect(screen) is { Width: > 0f, Height: > 0f };

    static string TypeName(Node node)
    {
        var name = node.Component?.Name ?? node.Kind.ToString();
        var arity = name.IndexOf('`');
        return (arity < 0 ? name : name[..arity]).ToLowerInvariant();
    }

    static string? Label(Node node) => string.IsNullOrEmpty(node.Id) ? FirstText(node) : node.Id;

    static string? TipText(Node node) =>
        node.Component == typeof(Tooltip)
        && node.Props<TooltipProps>().Text is { IsNull: false } tip
        && !tip.Span.IsWhiteSpace()
            ? tip.Span.ToString()
            : null;

    static string? FirstText(Node node)
    {
        if (node.Component == typeof(Icon) || node.Component == typeof(Kbd) || IsMasked(node))
            return null;

        if (node.Kind is NodeKind.Text or NodeKind.EditableText && !node.Text.IsEmpty)
            return node.Text.ToString();

        foreach (var child in node.Children)
        {
            if (FirstText(child) is { } text)
                return text;
        }
        return null;
    }

    static bool IsMasked(Node node) =>
        node.Component == typeof(Input)
        && node.Props<InputProps>() is var props
        && (props.Masked ?? props.Kind == TextInputKind.Password);

    static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");

    /// <summary>A component's <c>Value</c> prop, as text, when it is a flag or a number.</summary>
    sealed class ValueReader : IPropsVisitor
    {
        public string? Text { get; private set; }

        public void Prop<T>(string name, in T value)
        {
            if (name != "Value")
                return;

            Text = value switch
            {
                bool flag => flag ? "true" : "false",
                float number => number.ToString("0.###", CultureInfo.InvariantCulture),
                double number => number.ToString("0.###", CultureInfo.InvariantCulture),
                int number => number.ToString(CultureInfo.InvariantCulture),
                _ => null,
            };
        }
    }
}
