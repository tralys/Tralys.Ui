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
        using var scratch = new Scratch();
        var known = Load(
            scratch,
            new KnownEntry(Route, "text", Label, text, "says", "Another row"),
            new KnownEntry(Route, "text", Label, size, "measures", "Another row")
        );

        var says = known.Judge(Route, "text", Label, text, null, "says").State;
        var measures = known.Judge(Route, "text", Label, size, null, "measures").State;

        await Assert.That(says).IsEqualTo(FindingState.Accepted);
        await Assert.That(measures).IsEqualTo(FindingState.Accepted);
    }

    [Test]
    public async Task An_entry_for_the_second_arms_element_accepts_only_that_arm_and_one_naming_no_arm_accepts_both()
    {
        const string Added = "Box[0]/Canvas#added";
        var box = Aspect.Box.Key();
        using var scratch = new Scratch();
        var known = Load(
            scratch,
            new KnownEntry("desktop/armed", "missing", Added, box, "gone", "Added", Arm: "b"),
            new KnownEntry("desktop/armless", "missing", Added, box, "gone", "Added")
        );

        FindingState Judged(string route, string? arm) =>
            known.Judge(route, "missing", Added, box, arm, "gone").State;

        await Assert
            .That((Judged("desktop/armed", "b"), Judged("desktop/armed", null)))
            .IsEqualTo((FindingState.Accepted, FindingState.Open));
        await Assert
            .That((Judged("desktop/armless", "b"), Judged("desktop/armless", null)))
            .IsEqualTo((FindingState.Accepted, FindingState.Accepted));
    }

    static KnownDifferences Load(Scratch scratch, params KnownEntry[] entries)
    {
        var path = scratch.Path("known.json");
        Known.Write(path, entries);
        return KnownDifferences.Load(path);
    }
}
