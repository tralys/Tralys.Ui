using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class AnalyzerTests
{
    [Test]
    public async Task CreatingABclObservableCollection_IsFlagged()
    {
        const string source = """
            using System.Collections.ObjectModel;

            namespace Sample;

            class Items : ObservableCollection<int>;

            class Inventory
            {
                public Items Slots { get; } = new Items();

                public ObservableCollection<string> Names { get; } = [];
            }
            """;

        var lines = await Harness.Analyze(new CollectionChangedAnalyzer(), source);

        await Assert
            .That(lines)
            .IsEquivalentTo([
                ("TRL2101", Harness.LineOf(source, "new Items()")),
                ("TRL2101", Harness.LineOf(source, "Names { get; } = []")),
            ]);
    }
}
