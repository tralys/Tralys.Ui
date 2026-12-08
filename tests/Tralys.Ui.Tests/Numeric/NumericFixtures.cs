using System.Numerics;
using Tralys.Ui.Components;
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

    public static Node Kid(Node node, int index) => Kids.Of(node)[index];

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
