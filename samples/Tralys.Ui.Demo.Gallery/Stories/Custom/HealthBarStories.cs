using Tralys.Ui.Components;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<HealthBar>("Custom")]
static class HealthBarStories
{
    [FramePath]
    public static void Default(Ui ui)
    {
        using (
            ui.Captioned(
                text: "A health meter drawn on a canvas: full, part full, low and pulsing, and upright",
                width: 240,
                weight: WeightToken.Interface
            )
        )
        {
            ui.HealthBar(value: 100, height: 8);
            ui.HealthBar(value: 62, height: 8);
            ui.HealthBar(value: 18, height: 8);
            ui.HealthBar(
                value: 45,
                orientation: Orientation.Vertical,
                width: 8,
                height: 60,
                alignSelf: AlignSelf.Start
            );
        }
    }
}
