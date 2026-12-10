using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Mcp.Tests;

public sealed class UiToolsTests
{
    sealed class Counter
    {
        public int Value;
    }

    static Callback Count(Counter counter) => Callback.Of(counter, static c => c.Value++);

    static UiSnapshotNode Listed(UiSnapshotNode? node) =>
        node ?? throw new InvalidOperationException("The snapshot does not list it.");

    [Test]
    public async Task A_click_lands_on_the_node_its_ref_names_and_a_line_reads_back_what_it_wrote()
    {
        var saves = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                ui.Button(text: "Save", onClick: Count(saves), id: "save");
                ui.Checkbox(value: true, disabled: true, id: "locked");
            }
        });
        using var rig = new Rig(("main", driver));

        var tree = rig.Snapshot();
        rig.Run(c => c.Click(Listed(tree.Find("button", "Save")).Ref));
        var locked = Listed(tree.Find("checkbox"));

        await Assert.That(saves.Value).IsEqualTo(1);
        await Assert
            .That((locked.Value, locked.Disabled, locked.View))
            .IsEqualTo(("true", true, "main"));
    }

    [Test]
    public async Task A_press_under_a_layer_is_refused_naming_what_covers_it_and_a_used_ref_is_stale()
    {
        var saves = new Counter();
        var covers = new Counter();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(width: 200, height: 100, align: Align.Start))
                {
                    ui.Button(text: "Save", onClick: Count(saves), id: "save");
                    using (ui.Layer(align: Align.Start, justify: Justify.Start))
                    using (ui.Box(width: 200, height: 100, onClick: Count(covers), id: "cover")) { }
                }
            },
            new Size(200, 100)
        );
        using var rig = new Rig(("main", driver));

        var save = rig.Ref("button", "Save");
        var refused = Assert.Throws<McpToolException>(() => rig.Run(c => c.Click(save)));
        rig.Run(c => c.Click(rig.Ref("box", "cover")));
        var stale = Assert.Throws<McpToolException>(() => rig.Run(c => c.Click(save)));

        await Assert.That(refused.Message).Contains("cover");
        await Assert.That(stale.Message).Contains("refs stale");
        await Assert.That((saves.Value, covers.Value)).IsEqualTo((0, 1));
    }

    [Test]
    public async Task Typing_reaches_the_focused_input_and_a_masked_one_never_shows_its_text()
    {
        var name = new ObservableText();
        var secret = new ObservableText("hunter2");
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
            {
                ui.Input(text: name, width: 200);
                ui.PasswordInput(text: secret, width: 200);
            }
        });
        using var rig = new Rig(("main", driver));

        rig.Run(c => c.Click(rig.Ref("input")));
        rig.Run(c => c.Type("Ada"));
        var text = rig.Run(static c => c.Call(UiToolNames.Snapshot));

        await Assert.That(name.ToString()).IsEqualTo("Ada");
        await Assert.That(text).DoesNotContain("hunter2");
    }

    [Test]
    public async Task A_control_with_no_text_is_labelled_by_its_tooltip_or_its_host()
    {
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8, padding: 40))
            {
                using (ui.Tooltip(text: "Closes the window"))
                    ui.Button(width: 24, height: 24);
                using (ui.Box(id: "host-labelled"))
                    ui.Button(width: 24, height: 24);
            }
        });
        using var rig = new Rig(("main", driver));

        var tree = rig.Snapshot();

        await Assert.That(tree.Find("button", "Closes the window")).IsNotNull();
        await Assert.That(tree.Find("button", "From the host")).IsNotNull();
    }

    [Test]
    public async Task Each_view_is_listed_under_its_name_and_a_ref_acts_in_its_own_view()
    {
        var first = new Counter();
        var second = new Counter();
        using var main = UiDriver.Render(ui =>
            ui.Button(text: "Go", onClick: Count(first), id: "go")
        );
        using var side = UiDriver.Render(ui =>
            ui.Button(text: "Go", onClick: Count(second), id: "go")
        );
        using var rig = new Rig(("main", main), ("side", side));

        var tree = rig.Snapshot();
        var go = Listed(tree.Find(static n => n.View == "side" && n.Is("button", "Go")));
        rig.Run(c => c.Click(go.Ref));

        await Assert
            .That(tree.Nodes.Select(static n => n.View).Distinct())
            .IsEquivalentTo(["main", "side"]);
        await Assert.That((first.Value, second.Value)).IsEqualTo((0, 1));
    }

    [Test]
    public async Task A_label_with_a_line_break_and_a_backslash_reads_back_as_it_was()
    {
        using var driver = UiDriver.Render(static ui => ui.Button(text: "C:\\new\nfolder"));
        using var rig = new Rig(("main", driver));

        await Assert.That(rig.Snapshot().Find("button", "C:\\new\nfolder")).IsNotNull();
    }

    [Test]
    public async Task Waiting_frames_takes_that_many_drains()
    {
        var thread = new McpThread();
        var waiting = thread.WaitFrames(5);

        for (var i = 0; i < 4; i++)
            thread.Drain();
        var early = waiting.IsCompleted;
        thread.Drain();

        await Assert.That((early, waiting.IsCompleted)).IsEqualTo((false, true));
    }

    [Test]
    public async Task Work_that_throws_faults_its_task_and_leaves_the_drain_running()
    {
        var thread = new McpThread();
        var failing = thread.Run(static () => throw new InvalidOperationException("boom"));
        var later = thread.Run(static () => 1);

        thread.Drain();

        await Assert.That(() => failing).Throws<InvalidOperationException>();
        await Assert.That(later.IsCompletedSuccessfully).IsTrue();
    }

    [Test]
    public async Task Stopping_the_server_fails_a_call_waiting_on_frames_instead_of_waiting_for_them()
    {
        var arrived = new TaskCompletionSource();
        await using var server = new McpServerHost(
            new McpHostOptions(0, "Tralys.Ui.Mcp.Tests")
        ).ConfigureMcp(mcp =>
            mcp.WithRequestFilters(filters =>
                filters.AddCallToolFilter(next =>
                    (request, cancellation) =>
                    {
                        arrived.TrySetResult();
                        return next(request, cancellation);
                    }
                )
            )
        );
        await using var client = await UiMcpClient.Connect(await server.Start());

        var waiting = client.WaitFrames(1_000_000);
        await Task.WhenAny(arrived.Task, waiting);
        var stopping = Stopwatch.StartNew();
        await server.DisposeAsync();
        var stopped = stopping.Elapsed;
        var failed = await Assert.ThrowsAsync<McpToolException>(() => waiting);

        await Assert.That(failed?.Message).Contains("shutting down");
        await Assert.That(stopped).IsLessThan(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task An_idle_drain_allocates_nothing()
    {
        var thread = new McpThread();

        await Assert.That(AllocationGate.WorstFrameBytes(thread.Drain)).IsEqualTo(0);
    }
}
