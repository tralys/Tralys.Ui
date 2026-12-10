using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal sealed class FakeServer
{
    public readonly List<string> Queries = [];
    public readonly List<TaskCompletionSource<string[]>> Asks = [];
    public string Header = "";
    public int Writer;

    public ISuggestionSource Source(Handler<SuggestionQuery> local = default) =>
        new RemoteSuggestions<string[]>(
            Query<string, ValueTask<string[]>>.Of(query =>
            {
                Queries.Add(query);
                var reply = new TaskCompletionSource<string[]>();
                Asks.Add(reply);
                return new ValueTask<string[]>(reply.Task);
            }),
            Query<SuggestionReply<string[]>, bool>.Of(answer =>
            {
                var (reply, rows) = (answer.Reply, answer.Rows);
                Writer = Environment.CurrentManagedThreadId;
                for (var i = 0; i < reply.Length; i++)
                    rows.AddRow(reply[i], i == 0 ? Header : "");
                return reply.Length > 0;
            }),
            local
        );

    public void Answer(int ask, params string[] names) => Asks[ask].SetResult(names);

    public void Refuse(int ask) => Asks[ask].SetResult([]);

    public void Fail(int ask, string message) =>
        Asks[ask].SetException(new InvalidOperationException(message));
}

internal sealed class SuggestOwner
{
    public readonly ObservableText Text = new();
    public readonly List<string> Submits = [];
    public ISuggestionSource? Source;
    public SuggestionList? Rows;
    public Callback<SuggestionSlot> OnAccept;
    public TextValue EmptyText;
    public int? MaxSuggestions;
    public Slot Footer;
    public Slot<SuggestionSlot> Item;
    public Slot Trailing;
    public float Width = 200f;
    public float MinPopupWidth;
    public Length MaxPopupHeight;

    public UiDriver Render() =>
        UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, gap: 8))
            {
                using (ui.Box(width: 40, height: 20, focusable: true, id: "before")) { }
                ui.SuggestionInput(
                    text: Text,
                    source: Source,
                    rows: Rows,
                    onAccept: OnAccept,
                    emptyText: EmptyText,
                    maxSuggestions: MaxSuggestions,
                    footer: Footer,
                    item: Item,
                    trailing: Trailing,
                    minPopupWidth: MinPopupWidth,
                    maxPopupHeight: MaxPopupHeight,
                    onSubmit: Callback.Of(this, static o => o.Submits.Add(o.Text.ToString())),
                    width: Width,
                    id: "field"
                );
            }
        });
}

internal static class Suggests
{
    public static Node Text(UiDriver driver) =>
        Nodes.Find(driver.Get("field"), NodeKind.EditableText);

    static SuggestionRowProps Props(Node row) => row.Props<SuggestionRowProps>();

    public static List<string> Rows(UiDriver driver)
    {
        var rows = new List<string>();
        foreach (var row in driver.All<SuggestionRow>())
            rows.Add(Props(row).Text ?? "");
        return rows;
    }

    public static bool IsOpen(UiDriver driver) =>
        !Nodes.Find(driver.Get<SuggestionRows>(), NodeKind.Box).Placement.Collapsed;

    public static Node Row(UiDriver driver, int index) =>
        Kids.Of(Nodes.Find(driver.All<SuggestionRow>()[index], NodeKind.Box))[^1];

    public static string? Lit(UiDriver driver)
    {
        foreach (var row in driver.All<SuggestionRow>())
        {
            if (Props(row).Lit)
                return Props(row).Text;
        }
        return null;
    }

    public static string? Header(UiDriver driver, int index) =>
        Props(driver.All<SuggestionRow>()[index]).Header;

    public static (int Anchor, int Caret) Selection(UiDriver driver)
    {
        var selection = driver.SelectionOf(Text(driver));
        return (selection.Anchor, selection.Caret);
    }
}
