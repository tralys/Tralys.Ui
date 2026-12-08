using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class PaginationTests
{
    [Test]
    public async Task It_reports_the_page_a_step_asks_for_and_shows_the_page_it_is_given_within_its_pages()
    {
        var page = new Paged { Value = 1 };
        using var driver = UiDriver.Render(
            ui =>
                ui.Pagination(
                    value: page.Value,
                    onValueChange: page.OnValueChange,
                    total: page.Total,
                    pageSize: 10,
                    width: 320
                ),
            context: TestIcons.Use
        );
        static bool[] Enabled(UiDriver d) =>
            [.. d.All<IconButton>().Select(b => (b.States & InputStates.Disabled) == 0)];

        driver.Click(driver.All<IconButton>()[2]);
        var stepped = (page.Reports.Count, driver.GetText("Page 1 of 5") is not null);
        page.Value = 5;
        driver.Rerender();
        var last = Enabled(driver);
        driver.Click(driver.All<IconButton>()[0]);
        page.Value = 7;
        driver.Rerender();
        var past = driver.GetText("Page 5 of 5") is not null;
        page.Value = 0;
        driver.Rerender();
        var before = (driver.GetText("Page 1 of 5") is not null, Enabled(driver));
        page.Value = 5;
        page.Total = 30;
        driver.Rerender();
        driver.Click(driver.All<IconButton>()[1]);

        await Assert.That(stepped).IsEqualTo((1, true));
        await Assert.That(last).IsEquivalentTo([true, true, false, false]);
        await Assert.That(past).IsTrue();
        await Assert.That(before.Item1).IsTrue();
        await Assert.That(before.Item2).IsEquivalentTo([false, false, true, true]);
        await Assert.That(page.Reports).IsEquivalentTo([2, 1, 2]);
    }

    [Test]
    public async Task One_page_or_none_renders_nothing()
    {
        var page = new Paged { Total = 30 };
        var size = new Counter();
        using var driver = UiDriver.Render(ui =>
            ui.Pagination(value: 1, total: page.Total, pageSize: size.Value)
        );

        var unpaged = Kids.Of(driver.Get<Pagination>()).Length;
        size.Value = 10;
        driver.Rerender();
        var paged = Kids.Of(driver.Get<Pagination>()).Length;
        page.Total = 10;
        driver.Rerender();

        await Assert.That((unpaged, paged)).IsEqualTo((0, 1));
        await Assert.That(Kids.Of(driver.Get<Pagination>()).Length).IsEqualTo(0);
    }

    sealed class Paged
    {
        public readonly List<int> Reports = [];
        public int Value;
        public int Total = 45;

        public Callback<int> OnValueChange =>
            Callback<int>.Of(this, static (p, page) => p.Reports.Add(page));
    }
}
