using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class ItemsAllocationTests
{
    [Test]
    public async Task AnArraysSource_KeepsNoListeners_SoTheThreadsShowingItShareNothingToChange()
    {
        var source = ItemsSource.From(new[] { "first", "second", "third" });
        var listener = new Deaf();

        var worst = AllocationGate.WorstFrameBytes(
            () => source.AddListener(listener),
            frames: 3,
            windows: 1,
            warmup: 0
        );

        await Assert.That(worst).IsEqualTo(0L);
    }

    [Test]
    public async Task ARenderWalkingARowList_AsEachFrameAppliesAChange_AllocatesNothing()
    {
        var rows = new Reshuffled();
        using var driver = UiDriver.Render(ui => ui.RowWalk(rows: rows.Rows, id: "walked"));

        var bytes = driver.WorstFrameBytes(
            rows,
            static (d, r) =>
            {
                r.Next();
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(driver.Get("walked").Text.ToString()).IsEqualTo(rows.Shown);
    }

    sealed class Reshuffled
    {
        public readonly RowList<string> Rows = new();
        int _tick;

        public string Shown => (_tick & 1) == 0 ? "1" : "2";

        public void Next()
        {
            _tick++;
            Rows.Add("a");
            if ((_tick & 1) != 0)
                Rows.Add("b");
            Rows.Apply();
        }
    }

    sealed class Deaf : IItemsSourceListener
    {
        public void OnItemsChanged(IItemsSource source, in ItemsChange change) { }
    }
}
