namespace Tralys.Ui.Compare.Tests;

public sealed class RouteCompareTests
{
    [Test]
    public async Task A_capture_whose_image_or_layout_cannot_be_decoded_is_unreadable_not_thrown()
    {
        using var scratch = new Scratch();
        var stem = scratch.Path("route");
        File.WriteAllText(stem + Captures.LayoutExtension, Layouts.OneBox);
        File.WriteAllBytes(stem + ".png", []);
        var corrupt = scratch.Path("corrupt");
        File.WriteAllText(corrupt + Captures.LayoutExtension, "{");
        new Frame(400, 300, new byte[400 * 300 * 3]).SavePng(corrupt + ".png");
        var options = new RunOptions("A", "B", Tolerances.Zero);

        var image = RouteCompare.Run(
            new RoutePair(
                "desktop",
                "route",
                "route",
                stem + Captures.LayoutExtension,
                stem + Captures.LayoutExtension,
                stem + ".png",
                stem + ".png"
            ),
            options
        );
        var unported = RouteCompare.Run(
            new RoutePair(
                "desktop",
                "corrupt",
                "corrupt",
                corrupt + Captures.LayoutExtension,
                null,
                corrupt + ".png",
                null
            ),
            options
        );

        await Assert
            .That(image.Findings.Select(static f => f.Brief))
            .IsEquivalentTo(["capture unreadable"]);
        await Assert
            .That(unported.Findings.Select(static f => f.Brief))
            .Contains("capture unreadable");
    }

    [Test]
    public async Task A_capture_in_another_schema_is_unreadable_not_thrown()
    {
        using var scratch = new Scratch();
        var layout = scratch.Path("route" + Captures.LayoutExtension);
        File.WriteAllText(
            layout,
            """{"view":{"width":400,"height":300,"scale":1},"elements":[]}"""
        );
        var route = new RoutePair("desktop", "route", "route", layout, layout, null, null);

        var result = RouteCompare.Run(route, new RunOptions("A", "B", Tolerances.Zero));

        await Assert
            .That(result.Findings.Select(static f => f.Brief))
            .IsEquivalentTo(["capture unreadable"]);
    }
}
