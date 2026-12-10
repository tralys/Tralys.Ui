using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<ListBox<int>>("Data")]
static class ScrollToLastStories
{
    static readonly KeyOf<int> ByNumber = KeyOf<int>.Of(static n => n);
    static readonly Query<int, TextValue> Entry = Query<int, TextValue>.Of(static n =>
        n.ToString(System.Globalization.CultureInfo.InvariantCulture)
    );
    static readonly Slot<int> Row = Slot<int>.Of(static (ui, n, _) => ui.Text($"Entry {n}"));

    sealed class Log
    {
        public readonly ObservableList<int> Entries = new();
        public readonly IItemsSource<int> Items;
        public int Logged;

        public Log()
        {
            for (var i = 1; i <= 30; i++)
                Entries.Add(i);
            Logged = 30;
            Items = ItemsSource.From(Entries);
        }

        [FramePath]
        public void Next(ScrollHandle scroll)
        {
            Entries.RemoveAt(0);
            Entries.Add(++Logged);
            scroll.ScrollToEnd();
        }
    }

    [FramePath]
    public static void ScrollToLast(Ui ui)
    {
        var log = ui.Remember(static () => new Log());
        var scroll = ui.ScrollHandle();
        ui.Effect(scroll, 0, static (s, _, _) => s.ScrollToEnd());
        using (
            ui.Captioned(
                text: "Each entry logged takes the oldest row to the end, and the list scrolls to it after",
                width: 280,
                weight: WeightToken.Interface
            )
        )
        {
            ui.Button(
                text: "Log an entry",
                onClick: Callback.Of(log, scroll, static (l, s) => l.Next(s)),
                alignSelf: AlignSelf.Start
            );
            ui.ListBox(items: log.Items, itemKey: ByNumber, item: Row, scroll: scroll, height: 160);
        }
    }
}
