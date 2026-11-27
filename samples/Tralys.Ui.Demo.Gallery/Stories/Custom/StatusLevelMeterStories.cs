using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<StatusLevelMeter>("Custom")]
static class StatusLevelMeterStories
{
    [FramePath]
    public static void Levels(Ui ui)
    {
        using (
            ui.Captioned(
                text: "A level meter drawn on a canvas: two levels and a third part filled, then one banked behind a gate",
                width: 200,
                weight: WeightToken.Interface
            )
        )
        {
            ui.StatusLevelMeter(level: 2, maxLevel: 5, percent: 40, height: 6);
            ui.StatusLevelMeter(level: 3, maxLevel: 5, percent: 100, height: 6);
        }
    }
}
