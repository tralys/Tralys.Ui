namespace Tralys.Ui;

public sealed partial class Node
{
    internal int TabIndex => Interaction?.Props.TabIndex ?? 0;
}
