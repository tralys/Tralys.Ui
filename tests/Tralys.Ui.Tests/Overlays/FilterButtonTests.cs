using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class FilterButtonTests
{
    static readonly Slot Filters = Slot.Of(static ui =>
    {
        using (ui.Box(width: 120, height: 40)) { }
    });

    [Test]
    public async Task A_click_opens_its_filters_and_another_shuts_them()
    {
        var reports = new Reports();
        using var driver = UiDriver.Render(
            ui => ui.FilterButton(content: Filters, onOpenChange: reports.OnOpenChange),
            context: TestIcons.Use
        );

        driver.Click(driver.Get<IconButton>());
        driver.Click(driver.Get<IconButton>());

        await Assert.That(reports.Opens).IsEquivalentTo([true, false]);
    }
}
