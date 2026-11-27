using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

internal sealed class FieldOwner<T>
    where T : struct
{
    public State<T> Value;

    public readonly List<T> Reports = [];
    public readonly List<T> Submits = [];
    public NumberMode Mode;
    public string? Format;
    public T Min;
    public T? Max;
    public bool ReadOnly;

    public T Shown => Value.Value;

    public Callback<T> Set =>
        Callback<T>.Of(
            this,
            static (o, v) =>
            {
                o.Reports.Add(v);
                o.Value.Value = v;
            }
        );

    public Callback<T> Submit => Callback<T>.Of(this, static (o, v) => o.Submits.Add(v));

    public UiDriver Render(
        T start,
        Action<Ui, FieldOwner<T>> field,
        Density density = default,
        float width = 0f
    ) =>
        UiDriver.Render(
            ui =>
            {
                Value = ui.State(start);
                using (
                    ui.Box(
                        direction: Direction.Column,
                        align: width > 0f ? Align.Stretch : Align.Start,
                        gap: 8,
                        width: width > 0f ? width : Length.Auto
                    )
                )
                {
                    field(ui, this);
                    using (ui.Box(width: 40, height: 20, focusable: true, id: "after")) { }
                }
            },
            density: density
        );
}

internal static class Pads
{
    public static Node Key(UiDriver driver, NumberPadKeyKind kind)
    {
        foreach (var key in driver.All<NumberPad.Key>())
        {
            if (key.Props<NumberPadKeyProps>().Kind == kind)
                return key;
        }
        throw new InvalidOperationException($"No {kind} key.");
    }

    public static List<NumberPadKeyKind> Shown(UiDriver driver)
    {
        var shown = new List<NumberPadKeyKind>();
        foreach (var key in driver.All<NumberPad.Key>())
            shown.Add(key.Props<NumberPadKeyProps>().Kind);
        return shown;
    }
}

internal sealed class SliderOwner
{
    public State<float> Value;

    public readonly List<bool> Ends = [];
    public float Min;
    public float? Max;
    public float? Step;
    public float? PageStep;
    public float? TickFrequency;
    public TickPlacement Ticks;
    public bool Snap;
    public bool MoveToPress;
    public bool Inverted;
    public bool Vertical;
    public bool Disabled;
    public bool Focusable;

    public UiDriver Render(
        float value,
        float width = 216f,
        float height = 200f,
        Action<UiContext>? context = null
    ) =>
        UiDriver.Render(
            ui =>
            {
                var state = Value = ui.State(value);
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    if (Focusable)
                        using (ui.Box(width: 40, height: 20, focusable: true, id: "before")) { }
                    ui.Slider(
                        value: state.Value,
                        onValueChange: state.Setter,
                        min: Min,
                        max: Max,
                        step: Step,
                        pageStep: PageStep,
                        moveToPress: MoveToPress,
                        tickFrequency: TickFrequency,
                        ticks: Ticks,
                        snapToTicks: Snap,
                        inverted: Inverted,
                        orientation: Vertical ? Orientation.Vertical : Orientation.Horizontal,
                        width: width,
                        height: height,
                        disabled: Disabled,
                        onDragEnd: Callback<bool>.Of(
                            Ends,
                            static (e, cancelled) => e.Add(cancelled)
                        )
                    );
                }
            },
            context: context
        );
}

internal static class Sliders
{
    public static Node Root(UiDriver driver) => Nodes.Find(driver.Get<Slider>(), NodeKind.Box);

    public static Node Track(UiDriver driver) => Kid(Root(driver), 0);

    public static Node Fill(UiDriver driver) => Kid(Track(driver), 1);

    public static List<Node> Kids(Node node)
    {
        var kids = new List<Node>();
        foreach (var child in node.Children)
            kids.Add(child);
        return kids;
    }

    public static Node Kid(Node node, int index) => Kids(node)[index];

    public static float Value(UiDriver driver) => driver.Get<Slider>().Props<SliderProps>().Value;

    public static Node Thumb(UiDriver driver) =>
        Nodes.Find(driver.Get<SliderThumb>(), NodeKind.Box);

    public static Vector2 ThumbCentre(UiDriver driver) => Thumb(driver).ViewBounds.Centre();

    public static float ThumbShare(UiDriver driver)
    {
        var track = Track(driver).ViewBounds;
        return (ThumbCentre(driver).X - track.X) / track.Width;
    }
}

internal sealed class FakeServer
{
    public readonly List<string> Queries = [];
    public readonly List<TaskCompletionSource<string[]>> Asks = [];
    public string Header = "";
    public int Writer;

    public ISuggestionSource Source(SuggestionWriter? local = null) =>
        new RemoteSuggestions<string[]>(
            query =>
            {
                Queries.Add(query);
                var reply = new TaskCompletionSource<string[]>();
                Asks.Add(reply);
                return new ValueTask<string[]>(reply.Task);
            },
            (reply, rows) =>
            {
                Writer = Environment.CurrentManagedThreadId;
                for (var i = 0; i < reply.Length; i++)
                    rows.AddRow(reply[i], i == 0 ? Header : "");
                return reply.Length > 0;
            },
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
        Sliders.Kids(Nodes.Find(driver.All<SuggestionRow>()[index], NodeKind.Box))[^1];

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
        if (Text(driver).Payload is not EditorPayload editor)
            throw new InvalidOperationException("The field holds no editor.");
        return (editor.Selection.Anchor, editor.Selection.Caret);
    }
}
