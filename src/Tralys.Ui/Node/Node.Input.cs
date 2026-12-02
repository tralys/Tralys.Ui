namespace Tralys.Ui;

public sealed partial class Node
{
    internal int TabIndex => Interaction?.Props.TabIndex ?? 0;

    /// <summary>The kinds of input the node's own handlers take; none for a node that wrote no handler.</summary>
    public NodeInputs Inputs => Interaction?.Props.Inputs ?? NodeInputs.None;

    /// <summary>How long a pointer resting on the node waits before its hover shows what it opens, a tooltip or a
    /// submenu; zero when its hover opens nothing later.</summary>
    public TimeSpan HoverDelay =>
        Interaction?.Props.OnHoverChange.State is IHoverDelayed delayed
            ? delayed.HoverDelay
            : TimeSpan.Zero;

    /// <summary>Where in the code the node was written.</summary>
    public NodeSource Source => new(Site.File, Site.Line);
}
