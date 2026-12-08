using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class OverlayFrameTests
{
    [Test]
    public async Task A_frame_with_no_inset_lays_its_content_at_its_edge_and_clips_it()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start))
            using (ui.OverlayFrame(inset: OverlayInset.None))
            using (ui.Box(width: 100, height: 50, id: "body")) { }
        });
        var frame = driver.BoxOf<Overlay.Frame>();
        var body = driver.Get("body").ViewBounds;

        await Assert
            .That((body.X - frame.ViewBounds.X, frame.Layout.Overflow))
            .IsEqualTo((1f, Overflow.Clip));
    }

    [Test]
    public async Task A_frame_given_a_shadow_casts_it_in_place_of_the_themes()
    {
        var own = new BoxShadow(0f, 8f, 24f, 0f, Color.FromArgb(64, 0, 0, 0));
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.OverlayFrame(shadow: own))
                ui.Text("Saved");
        });

        await Assert.That(driver.BoxOf<Overlay.Frame>().Visual.Shadow).IsEqualTo(own);
    }

    [Test]
    public async Task A_frame_pads_rows_by_4_text_as_a_control_of_its_rung_and_a_block_by_its_rungs_inset_and_tells_its_rows_its_rung()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, gap: 24))
            {
                using (ui.OverlayFrame())
                    ui.RungProbe(id: "list");
                using (ui.OverlayFrame(inset: OverlayInset.Text, size: ComponentSize.Sm))
                    ui.RungProbe(id: "text");
                using (ui.OverlayFrame(inset: OverlayInset.Block, size: ComponentSize.Lg))
                    ui.RungProbe(id: "block");
            }
        });
        var sizes = Themes.Dark.Dimensions(Density.Pointer);

        await Assert.That(Offset(driver, "list")).IsEqualTo(new Thickness(5f));
        await Assert
            .That(Offset(driver, "text"))
            .IsEqualTo(Grown(sizes.Size(ComponentSize.Sm).Padding));
        await Assert
            .That(Offset(driver, "block"))
            .IsEqualTo(Grown(sizes.Size(ComponentSize.Lg).Inset));
        driver.GetText(nameof(ComponentSize.Md));
        driver.GetText(nameof(ComponentSize.Sm));
        driver.GetText(nameof(ComponentSize.Lg));
    }

    static Thickness Grown(Thickness padding) =>
        new(padding.Left + 1f, padding.Top + 1f, padding.Right + 1f, padding.Bottom + 1f);

    static Thickness Offset(UiDriver driver, string id)
    {
        var probe = driver.Get(id);
        var frame = (
            probe.Above(static n => n.Kind == NodeKind.Box && n.Layout.Border.Left > 0f)
            ?? throw new InvalidOperationException($"No edged box holds '{id}'.")
        ).ViewBounds;
        var inner = probe.ViewBounds;
        return new Thickness(
            inner.X - frame.X,
            inner.Y - frame.Y,
            frame.Right - inner.Right,
            frame.Bottom - inner.Bottom
        );
    }
}

internal readonly record struct RungProbeProps;

internal sealed class RungProbe : Component<RungProbeProps>
{
    protected override void Render(Ui ui, in RungProbeProps p)
    {
        var size = ui.Use(Overlay.Frame.Context).Size;
        using (ui.Box(width: 40, height: 20))
            ui.Text(Names[(int)size]);
    }

    static readonly string[] Names = Enum.GetNames<ComponentSize>();
}
