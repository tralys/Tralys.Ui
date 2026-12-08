using System.Text.Json;

namespace Tralys.Ui.Compare.Tests;

public sealed class KnownDifferencesTests
{
    [Test]
    public async Task TwoAspectsOfOneElement_AreAcceptedEachOnItsOwn()
    {
        const string Route = "desktop/map";
        const string Label = "Box[0]/Text[0]";
        var text = Aspect.TextString.Key();
        var size = Aspect.TextDrawn.Key();
        var dir = Directory.CreateTempSubdirectory(nameof(KnownDifferencesTests)).FullName;
        KnownDifferences known;
        try
        {
            var path = Path.Combine(dir, "known.json");
            File.WriteAllText(
                path,
                JsonSerializer.Serialize(
                    new KnownFile([
                        new KnownEntry(Route, "text", Label, text, "says", "Another row"),
                        new KnownEntry(Route, "text", Label, size, "measures", "Another row"),
                    ]),
                    KnownJson.Default.KnownFile
                )
            );
            known = KnownDifferences.Load(path);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        var says = known.Judge(Route, "text", Label, text, null, "says").State;
        var measures = known.Judge(Route, "text", Label, size, null, "measures").State;

        await Assert.That(says).IsEqualTo(FindingState.Accepted);
        await Assert.That(measures).IsEqualTo(FindingState.Accepted);
    }
}
