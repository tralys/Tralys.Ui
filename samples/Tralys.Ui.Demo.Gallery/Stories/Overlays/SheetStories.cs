using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<Sheet>("Overlays")]
static class SheetStories
{
    static readonly IItemsSource<string> Pages = ItemsSource.From(
        new[] { "Inbox", "Drafts", "Sent", "Archive", "Trash" }
    );

    [FramePath]
    public static void Left(Ui ui)
    {
        var open = ui.State(true);
        var page = ui.State<UiKey>("Inbox");
        using (ui.Box(width: 480, height: 320)) { }
        using (ui.Sheet(open: open.Value, onOpenChange: open.Setter, width: 240))
            Nav(ui, page.Value, page.Setter, default);
    }

    [FramePath]
    public static void Right(Ui ui)
    {
        var t = ui.Theme;
        var open = ui.State(true);
        var notify = ui.State(true);
        var sounds = ui.State(false);
        var update = ui.State(true);
        using (ui.Box(width: 480, height: 320)) { }
        using (
            ui.Sheet(open: open.Value, onOpenChange: open.Setter, edge: SheetEdge.Right, width: 280)
        )
        using (ui.Box(direction: Direction.Column, gap: 16, padding: 16, grow: 1))
        {
            ui.Text("Settings", variant: TextVariant.Heading, color: t.Color(ColorToken.FgStrong));
            ui.Switch(value: notify.Value, onValueChange: notify.Setter, label: "Notifications");
            ui.Switch(value: sounds.Value, onValueChange: sounds.Setter, label: "Sounds");
            ui.Switch(
                value: update.Value,
                onValueChange: update.Setter,
                label: "Update on its own"
            );
            using (ui.Box(justify: Justify.End, grow: 1, align: Align.End))
                ui.Button(text: "Done", onClick: StoryOpen.Closer(open));
        }
    }

    [FramePath]
    public static void Toggle(Ui ui)
    {
        var open = ui.State(false);
        var page = ui.State<UiKey>("Inbox");
        using (ui.Box(width: 480, height: 320, align: Align.Center, justify: Justify.Center))
            ui.Button(text: "Open the menu", onClick: StoryOpen.Opener(open));
        using (
            ui.Sheet(
                open: open.Value,
                onOpenChange: open.Setter,
                width: 240,
                transition: default(Transition)
            )
        )
            Nav(
                ui,
                page.Value,
                page.Setter,
                Callback<UiKey>.Of(open, static (o, _) => o.Value = false)
            );
    }

    [FramePath]
    static void Nav(
        Ui ui,
        UiKey page,
        Callback<UiKey> onPick,
        Callback<UiKey> onGo,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        using (ui.Box(direction: Direction.Column, gap: 8, padding: 12, file: file, line: line))
        {
            ui.Text(
                "Mail",
                variant: TextVariant.Caption,
                color: t.Color(ColorToken.FgMuted),
                margin: new Thickness(4f, 4f, 0f, 0f)
            );
            ui.ListBox(
                realizeAll: true,
                items: Pages,
                itemKey: Words.ByText,
                itemText: Words.Text,
                value: page,
                onValueChange: onPick,
                onItemActivate: onGo
            );
        }
    }
}
