using Tralys.Ui.Components;

namespace Tralys.Ui.Gallery.Stories;

[Stories<Tree.Item>("Data")]
static class TreeItemStories
{
    static readonly Action<Ui, Branch> Badged = static (ui, branch) =>
    {
        using (ui.Box(align: Align.Center, gap: 8))
        {
            ui.Text(branch.Name);
            ui.Badge(count: branch.Badge);
        }
    };

    static readonly Slot<Branch> StateRows = Slot<Branch>.Of(
        static (ui, branch, _) =>
        {
            if (branch.Badge > 0)
                ui.TreeItem(content: Slot.Of(branch, Badged));
            else
                ui.TreeItem(text: branch.Name, disabled: branch.Locked);
        }
    );

    static readonly Slot<Branch> FlatRow = Slot<Branch>.Of(
        static (ui, branch, _) =>
            ui.TreeItem(
                text: branch.Name,
                depth: branch.Depth,
                hasChildren: branch.HasChildren,
                expanded: branch.IsExpanded,
                onExpandedChange: Callback<bool>.Of(branch, static (b, open) => b.IsExpanded = open)
            )
    );

    [FramePath]
    public static void States(Ui ui)
    {
        var forest = ui.Remember(static () => Forest.States());
        var value = ui.State(forest.Selected);
        using (ui.Box(padding: 16))
            ui.Tree(
                items: forest.Rows,
                itemKey: Branch.Key,
                itemText: Branch.Named,
                item: StateRows,
                value: value.Value,
                onValueChange: value.Setter,
                onExpandedChange: Tree<Branch>.ApplyExpanded,
                width: 240,
                height: 200
            );
    }

    [FramePath]
    public static void Levels(Ui ui)
    {
        var forest = ui.Remember(static () => Forest.Levels());
        var value = ui.State(forest.Selected);
        using (
            ui.Captioned(
                text: "A row's indent: four spacing units for every level above it",
                gap: 4,
                align: Align.Start,
                padding: 16
            )
        )
        {
            ui.Tree(
                items: forest.Rows,
                itemKey: Branch.Key,
                itemText: Branch.Named,
                value: value.Value,
                onValueChange: value.Setter,
                onExpandedChange: Tree<Branch>.ApplyExpanded,
                width: 240,
                height: 120
            );
        }
    }

    [FramePath]
    public static void FlatRows(Ui ui)
    {
        var forest = ui.Remember(static () => Forest.Thousand(opened: true));
        using (
            ui.Captioned(
                text: "A thousand places as one virtualized list, each row indented by its depth",
                gap: 4,
                align: Align.Start,
                padding: 16
            )
        )
        {
            var scroll = ui.ScrollHandle();
            using (ui.Box(width: 240, height: 240))
            {
                ui.VirtualList(
                    items: forest.Rows,
                    itemKey: Branch.Key,
                    item: FlatRow,
                    scroll: scroll,
                    gutter: ScrollAreaBar.Gutter(ScrollbarVisibility.Auto),
                    grow: 1
                );
                ui.EdgeBar(scroll: scroll, vertical: true);
            }
        }
    }
}
