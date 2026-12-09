using Tralys.Ui.Components;

namespace Tralys.Ui.Gallery.Stories;

[Stories<Scrollbar>("Structure")]
static class ScrollbarStories
{
    [FramePath]
    public static void Default(Ui ui)
    {
        var vertical = ui.State(40d);
        var horizontal = ui.State(60d);
        using (ui.Box(gap: 24))
        {
            using (ui.Captioned(text: "Vertical", gap: 16))
            {
                ui.Scrollbar(
                    value: vertical.Value,
                    onValueChange: Follow(vertical),
                    max: 100,
                    viewportSize: 20,
                    height: 160,
                    alignSelf: AlignSelf.Center
                );
            }
            using (ui.Captioned(text: "Horizontal", gap: 16))
            {
                ui.Scrollbar(
                    value: horizontal.Value,
                    onValueChange: Follow(horizontal),
                    max: 100,
                    viewportSize: 20,
                    orientation: Orientation.Horizontal,
                    width: 200,
                    alignSelf: AlignSelf.Start
                );
            }
        }
    }

    [FramePath]
    public static void Disabled(Ui ui)
    {
        var value = ui.State(40d);
        ui.Scrollbar(
            value: value.Value,
            onValueChange: Follow(value),
            max: 100,
            viewportSize: 20,
            height: 160,
            disabled: true
        );
    }

    [FramePath]
    public static void LongExtent(Ui ui)
    {
        var value = ui.State(40000d);
        ui.Scrollbar(
            value: value.Value,
            onValueChange: Follow(value),
            max: 100000,
            viewportSize: 20,
            height: 160
        );
    }

    static readonly string[] Captions =
    [
        "Half shown",
        "At the start",
        "At the end",
        "Shortest thumb",
        "Nothing to scroll",
    ];

    static readonly double[] Maxes = [100d, 100d, 100d, 1000d, 0d];

    static readonly double[] Viewports = [100d, 20d, 20d, 1d, 20d];

    static readonly double[] Starts = [0d, 0d, 100d, 500d, 0d];

    [FramePath]
    public static void Thumbs(Ui ui)
    {
        using (ui.Box(gap: 24))
            for (var i = 0; i < Captions.Length; i++)
            {
                var value = ui.State(Starts[i], key: i);
                using (ui.Captioned(text: Captions[i], gap: 16, key: i))
                {
                    ui.Scrollbar(
                        value: value.Value,
                        onValueChange: Follow(value),
                        max: Maxes[i],
                        viewportSize: Viewports[i],
                        height: 160,
                        alignSelf: AlignSelf.Center
                    );
                }
            }
    }

    static Callback<ScrollbarChange> Follow(State<double> value) =>
        Callback<ScrollbarChange>.Of(value, static (v, change) => v.Value = change.Value);
}
