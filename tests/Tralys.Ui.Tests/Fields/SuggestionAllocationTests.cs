using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class SuggestionAllocationTests
{
    [Test]
    public async Task Filtering_a_suggestion_inputs_rows_and_moving_the_lit_one_every_frame_allocates_nothing()
    {
        string[] names = ["Dreamline", "Dreamland", "Nimbus", "Sunrise", "Driftwood", "Aurora"];
        var source = new LocalSuggestions(
            Callback<List<string>>.Of(names, static (names, n) => n.AddRange(names))
        );
        var owner = new SuggestOwner { Source = source };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("d");
        var rows = await Assert
            .That(driver.Get<SuggestionRows>().Props<SuggestionRowsProps>().Rows)
            .IsNotNull();
        var cycle = new Filtering(source, rows);

        var bytes = AllocationGate.WorstFrameBytes(
            () => Filtering.Frame(driver, cycle),
            warmup: 1000
        );
        source.Suggest("d", rows);
        driver.Frame();

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(Suggests.Rows(driver).Count).IsGreaterThan(0);
    }

    [Test]
    public async Task A_remote_answers_word_retyped_in_any_case_with_the_arrows_every_frame_allocates_nothing()
    {
        var server = new FakeServer();
        var source = (RemoteSuggestions<string[]>)server.Source();
        var owner = new SuggestOwner { Source = source, MaxSuggestions = 5 };
        using var driver = owner.Render();
        driver.Focus(Suggests.Text(driver));
        driver.Type("dragonfire", settle: false);
        driver.Frame(0.3f);
        driver.Frame(0f);
        server.Answer(0, "Dragonfire", "Dragonfire Keep");
        driver.Frame(0f);
        var rows = await Assert
            .That(driver.Get<SuggestionRows>().Props<SuggestionRowsProps>().Rows)
            .IsNotNull();
        var cycle = new Retyping(source, rows);

        var bytes = driver.WorstFrameBytes(cycle, Retyping.Frame);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(server.Queries).IsEquivalentTo(["dragonfire"]);
        await Assert.That(cycle.SecondLit).IsTrue();
    }

    sealed class Filtering(ISuggestionSource source, SuggestionList rows)
    {
        static readonly string[] Queries = ["d", "dr", "n", "ni", "x", "r"];
        readonly ISuggestionSource _source = source;
        readonly SuggestionList _rows = rows;
        int _tick;

        public static void Frame(UiDriver d, Filtering f)
        {
            switch (f._tick++ % 4)
            {
                case 0:
                    f._source.Suggest(Queries[f._tick / 4 % Queries.Length], f._rows);
                    break;
                case 1:
                    d.KeyDown(Key.Down, settle: false);
                    break;
                case 2:
                    d.KeyDown(Key.Up, settle: false);
                    break;
            }
            d.Frame();
        }
    }

    sealed class Retyping(ISuggestionSource source, SuggestionList rows)
    {
        static readonly string[] Cases = ["dragonfire", "DRAGONFIRE", "DragonFire", "dRaGoNfIrE"];
        readonly ISuggestionSource _source = source;
        readonly SuggestionList _rows = rows;
        int _tick;
        public bool SecondLit = true;

        public static void Frame(UiDriver d, Retyping r)
        {
            var at = r._tick++;
            if (at % 3 == 0)
                r._source.Suggest(Cases[at / 3 % Cases.Length], r._rows);
            else if (at % 3 == 1)
                d.KeyDown(Key.Down, settle: false);
            else
            {
                r.SecondLit &= ReferenceEquals(r._rows.Selected, r._rows.Slots[1]);
                d.KeyDown(Key.Up, settle: false);
            }
            d.Frame();
        }
    }
}
