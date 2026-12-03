using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Engine.Tests;

public sealed class AngleGradientTests
{
    static readonly GradientStops Fade = new([
        new(0f, Color.FromRgb(245, 101, 69)),
        new(1f, Color.FromRgb(153, 32, 28)),
    ]);

    static (float, float, float, float) Ends(float angle)
    {
        var pinned = Paint.Linear(Fade, angle).PinnedTo(new Rect(0, 0, 200, 20));
        return (
            MathF.Round(pinned.Start.X, 2),
            MathF.Round(pinned.Start.Y, 2),
            MathF.Round(pinned.End.X, 2),
            MathF.Round(pinned.End.Y, 2)
        );
    }

    [Test]
    public async Task An_angle_reaches_the_corners_CSS_reaches_on_a_box_that_is_not_square()
    {
        await Assert.That(Ends(45)).IsEqualTo((45f, 65f, 155f, -45f));
        await Assert.That(Ends(90)).IsEqualTo((0f, 10f, 200f, 10f));
        await Assert.That(Ends(180)).IsEqualTo((100f, 0f, 100f, 20f));
    }

    [Test]
    public async Task Reading_a_group_and_drawing_an_angled_gradient_allocate_nothing_once_warm()
    {
        var key = new TokenGroup<Paint>("gradient");
        var builder = new ThemeBuilder("probe");
        builder.Group(key, [Paint.Linear(Fade, 45f)]);
        var theme = builder.Build();
        var list = new DrawList(new GradientRampAtlas());
        var bar = new RenderCommandBuffer();

        void Frame()
        {
            bar.Open().DrawRectangle(theme.Group(key)[0], new Rect(0, 0, 200, 20));
            list.Begin(400, 100);
            list.Draw(bar);
        }

        await Assert.That(AllocationGate.WorstFrameBytes(Frame)).IsEqualTo(0L);
    }
}
