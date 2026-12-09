using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class IconTests
{
    static readonly IconGlyph Star = new(0xe176, "lucide");

    [Test]
    public async Task An_icon_of_a_role_draws_nothing_until_the_context_gets_its_set_then_the_sets_glyph_in_its_font()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, gap: 8))
            {
                ui.Icon(glyph: IconGlyph.Of(IconRole.Search), id: "search");
                using (ui.Box(width: 10, height: 10, id: "after")) { }
            }
        });
        var before = (driver.All<Icon>()[0].Bounds.Size, driver.Get("after").ViewBounds.X);

        driver.View.Context.Icons = TestIcons.Set;
        driver.Settle();
        var glyph = Nodes.Find(driver.Get("search"), NodeKind.Text);
        var drawn = TestIcons.Set.Glyph(IconRole.Search);

        await Assert.That(before).IsEqualTo((default(Size), 0f));
        var family = await Assert.That(drawn.FontFamily).IsNotNull();
        await Assert
            .That((glyph.Text.ToString(), glyph.Env.FontFamily))
            .IsEqualTo((drawn.Text.ToString(), family));
    }

    [Test]
    public async Task An_info_icon_takes_its_rungs_icon_size_less_2_unless_sized_and_follows_the_rung_and_density_while_a_plain_one_stands_16()
    {
        var rung = new RungModel { Size = ComponentSize.Xs };
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(align: Align.Start, gap: 8))
                {
                    ui.Icon(variant: IconVariant.Info, rung: rung.Size, id: "info");
                    ui.Icon(variant: IconVariant.Info, size: 11, rung: rung.Size, id: "sized");
                    ui.Icon(glyph: IconGlyph.Of(IconRole.Info), id: "plain");
                }
            },
            context: TestIcons.Use
        );
        float Size(string id) => Nodes.Find(driver.Get(id), NodeKind.Text).Env.FontSize;
        float Rung(ComponentSize size, Density density) =>
            Themes.Dark.Dimensions(density).Size(size).IconSize - 2f;
        var info = Nodes.Find(driver.Get("info"), NodeKind.Text);

        var xs = (Size("info"), Size("sized"), Size("plain"));
        rung.Size = ComponentSize.Lg;
        driver.Rerender();
        var lg = Size("info");
        driver.View.Context.Density = Density.Touch;
        driver.Settle();

        await Assert.That(xs).IsEqualTo((Rung(ComponentSize.Xs, Density.Pointer), 11f, 16f));
        await Assert
            .That(info.Inherit.Color)
            .IsEqualTo((Paint)Themes.Dark.Color(ColorToken.FgMuted));
        await Assert.That(lg).IsEqualTo(Rung(ComponentSize.Lg, Density.Pointer));
        await Assert.That(Size("info")).IsEqualTo(Rung(ComponentSize.Lg, Density.Touch));
    }

    [Test]
    public async Task An_icon_takes_the_text_colour_around_it_and_one_with_no_glyph_takes_no_space()
    {
        var accent = Themes.Dark.Color(ColorToken.FgAccent);
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(align: Align.Start, gap: 8, color: accent))
            {
                ui.Icon(glyph: Star, id: "star");
                ui.Icon();
                using (ui.Box(width: 10, height: 10, id: "after")) { }
            }
        });
        var star = driver.Get("star");

        await Assert.That(Nodes.Find(star, NodeKind.Text).Env.Color).IsEqualTo((Paint)accent);
        await Assert.That(driver.Get("after").ViewBounds.X).IsEqualTo(star.ViewBounds.Right + 8f);
    }

    [Test]
    public async Task A_path_icon_fills_its_figures_nonzero_as_svg_does_unless_told_even_odd()
    {
        var squares = SvgPath.Parse("M0 0H20V20H0Z M10 10H30V30H10Z");
        var ink = Color.FromRgb(9, 9, 9);
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(gap: 8))
            {
                using (ui.Box(width: 30, height: 30))
                    ui.PathIcon(path: squares, fill: ink, grow: 1, id: "plain");
                using (ui.Box(width: 30, height: 30))
                    ui.PathIcon(
                        path: squares,
                        fill: ink,
                        fillRule: FillRule.EvenOdd,
                        grow: 1,
                        id: "evenodd"
                    );
            }
        });
        bool Fills(string id, string rule) =>
            driver.Drawn("path", id)[0].Operands.Split(' ').Contains(rule);

        await Assert.That(Fills("plain", "nonzero")).IsTrue();
        await Assert.That(Fills("evenodd", "even-odd")).IsTrue();
    }

    sealed class RungModel
    {
        public ComponentSize Size;
    }
}
