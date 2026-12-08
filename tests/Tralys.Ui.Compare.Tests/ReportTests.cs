using System.Text.Json;

namespace Tralys.Ui.Compare.Tests;

public sealed class ReportTests
{
    [Test]
    public async Task AnAcceptanceSavedWhereThePageSays_HoldsWithNoKnownFileNamed()
    {
        var root = Directory.CreateTempSubdirectory("ui-compare-");
        try
        {
            var (before, after) = (
                Path.Combine(root.FullName, "before"),
                Path.Combine(root.FullName, "after")
            );
            Directory.CreateDirectory(before);
            Directory.CreateDirectory(after);
            File.WriteAllText(Path.Combine(before, "route" + Captures.LayoutExtension), "");
            var routes = Captures.Pair("desktop", before, after, null);
            var options = new RunOptions("Before", "After", Tolerances.Zero);
            var finding = RouteCompare.Run(routes[0], options).Findings[0];
            File.WriteAllText(
                Path.Combine(root.FullName, "ui-known-differences.json"),
                JsonSerializer.Serialize(
                    new KnownFile([
                        new KnownEntry(
                            "desktop/route",
                            finding.Class.Key(),
                            finding.Element,
                            finding.Aspect.Key(),
                            finding.Fingerprint("desktop/route"),
                            "Retired screen"
                        ),
                    ]),
                    KnownJson.Default.KnownFile
                )
            );

            var exit = Report.Run(
                Path.Combine(root.FullName, "report"),
                routes,
                options,
                null,
                all: false
            );

            await Assert.That(exit).IsEqualTo(0);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task FoldedOrAcceptedDifferences_ListNoCause()
    {
        List<Judgement> judged =
        [
            Judge(DiffClass.Layout, "Box#window/Box#Open", Strength.Visible),
            Judge(
                DiffClass.Layout,
                "Box#window/Box#Accepted",
                Strength.Strong,
                state: FindingState.Accepted
            ),
            Judge(DiffClass.Within1, "Box#window/Box#Within", Strength.Strong),
            Judge(DiffClass.AaOnly, "Box#window/Image#Smoothed", Strength.Strong),
        ];

        var (causes, _) = Report.Worklist(judged, ["desktop"], Report.WorklistCap);

        await Assert.That(causes.Count).IsEqualTo(1);
        await Assert.That(causes[0]).Contains("Box#Open");
    }

    [Test]
    public async Task TheCap_KeepsTheMostSevereCause_OverEarlierClassesWithMoreMembers()
    {
        List<Judgement> judged = [];
        foreach (var name in (string[])["First", "Second", "Third"])
        foreach (var route in (string[])["desktop/shop", "desktop/shop_table"])
            judged.Add(Judge(DiffClass.Missing, $"Box#window/Box#{name}", Strength.Faint, route));
        judged.Add(Judge(DiffClass.Text, "Box#window/Text#Strong", Strength.Strong));

        var (causes, _) = Report.Worklist(judged, ["desktop"], cap: 1);

        await Assert.That(causes.Count).IsEqualTo(2);
        await Assert.That(causes[0]).Contains("Text#Strong");
    }

    static Judgement Judge(
        DiffClass diffClass,
        string element,
        Strength strength,
        string route = "desktop/shop",
        FindingState state = FindingState.Open
    ) =>
        new(
            "desktop",
            route,
            new Finding
            {
                Class = diffClass,
                Aspect = Aspect.Box,
                Element = element,
                ElementType = "Box",
                PathA = element,
                PathB = element,
                Summary = element,
                Brief = "moved +4,0",
                Strength = strength,
                Measure = element,
            },
            state
        );
}
