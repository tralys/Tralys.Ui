using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class UiModelTests
{
    [Test]
    public async Task A_callback_taken_of_a_rows_model_does_nothing_once_the_row_shows_another_item()
    {
        var lines = Line.Many(1000);
        var sink = new ModelSink();
        var state = new ListState(lines);
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Scroll = scroll;
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        sink,
                        static (ui, s, line, _) => ui.ModelRow(item: line, sink: s)
                    ),
                    scroll: scroll,
                    height: 200
                );
            },
            new Size(300, 200)
        );
        var stale = sink.Kept[0];

        state.Scroll.ScrollTo(null, 4000);
        driver.Settle();
        state.Scroll.ScrollTo(null, 4400);
        driver.Settle();
        stale.Invoke();
        sink.Kept[225].Invoke();

        await Assert.That(sink.Bumped).IsEquivalentTo([225]);
    }

    [Test]
    public async Task A_model_made_after_a_faulted_render_mounts_once_and_the_one_it_replaced_never_unmounts()
    {
        var log = new List<string>();
        var dep = 1;
        var throws = true;
        using var driver = UiDriver.Render(
            ui =>
            {
                var model = ui.Model<int, LoggedModel>(dep);
                model.Data.Log = log;
                model.Data.Name = dep;
                if (throws)
                    throw new InvalidOperationException();
            },
            onFault: static _ => { }
        );

        throws = false;
        dep = 2;
        driver.Rerender();

        await Assert.That(log).IsEquivalentTo(["mounted 2"]);
    }

    [Test]
    public async Task A_model_whose_reset_threw_is_not_handed_to_a_later_mount()
    {
        var dep = 1;
        var madeFor = 0;
        using var driver = UiDriver.Render(
            ui =>
            {
                var model = ui.Model<int, ResetThrows>(dep);
                model.MadeFor ??= dep;
                madeFor = model.MadeFor.Value;
            },
            onFault: static _ => { }
        );

        dep = 2;
        driver.Rerender();

        await Assert.That(madeFor).IsEqualTo(2);
    }

    [Test]
    public async Task A_rows_model_whose_reset_threw_is_not_handed_to_the_next_item_its_row_shows()
    {
        var lines = Line.Many(1000);
        var state = new ListState(lines);
        var stale = new List<int>();
        using var driver = UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                state.Scroll = scroll;
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        stale,
                        static (ui, stale, line, _) =>
                        {
                            var model = ui.Model<ResetThrows>();
                            model.MadeFor ??= line.Id;
                            if (model.MadeFor != line.Id)
                                stale.Add(line.Id);
                            using (ui.Box(height: line.Height)) { }
                        }
                    ),
                    scroll: scroll,
                    height: 200
                );
            },
            new Size(300, 200),
            onFault: static _ => { }
        );

        state.Scroll.ScrollTo(null, 4000);
        driver.Settle();
        state.Scroll.ScrollTo(null, 4400);
        driver.Settle();

        await Assert.That(stale).IsEmpty();
    }
}

internal sealed class ResetThrows : UiModel
{
    public int? MadeFor;

    protected override void Reset() => throw new InvalidOperationException();
}

public sealed class ModelSink
{
    public readonly Dictionary<int, Callback> Kept = [];
    public readonly List<int> Bumped = [];
}

public readonly record struct ModelRowProps
{
    public required Line Item { get; init; }

    public required ModelSink Sink { get; init; }
}

public sealed class ModelRow : Component<ModelRowProps>
{
    protected override void Render(Ui ui, in ModelRowProps p)
    {
        var model = ui.Model<RowModel>();
        model.Data.Item = p.Item.Id;
        model.Data.Sink = p.Sink;
        p.Sink.Kept[p.Item.Id] = model.Bump;
        using (ui.Box(height: p.Item.Height)) { }
    }
}

internal sealed class RowModel : UiModel<RowModel.Values>
{
    internal Callback Bump => Callback.Of(this, static m => m.Data.Sink?.Bumped.Add(m.Data.Item));

    internal struct Values
    {
        public int Item;
        public ModelSink? Sink;
    }
}

internal sealed class LoggedModel : UiModel<LoggedModel.Values>
{
    protected override void Mounted() => Data.Log?.Add($"mounted {Data.Name}");

    protected override void Unmounted() => Data.Log?.Add($"unmounted {Data.Name}");

    internal struct Values
    {
        public List<string>? Log;
        public int Name;
    }
}
