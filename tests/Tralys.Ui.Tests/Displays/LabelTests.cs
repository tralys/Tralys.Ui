using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class LabelTests
{
    [Test]
    public async Task A_badge_counts_to_99_then_reads_99_plus_after_its_prefix()
    {
        var badge = new BadgeModel { Count = 5, Prefix = "@" };
        using var driver = UiDriver.Render(ui =>
            ui.Badge(count: badge.Count, prefix: badge.Prefix, id: "badge")
        );
        string Shown() => Nodes.Find(driver.Get("badge"), NodeKind.Text).Text.ToString();

        var prefixed = Shown();
        badge.Count = 100;
        driver.Rerender();
        var past = Shown();
        badge.Prefix = null;
        badge.Count = 99;
        driver.Rerender();

        await Assert.That((prefixed, past, Shown())).IsEqualTo(("@5", "@99+", "99"));
    }

    [Test]
    public async Task Tags_badges_and_status_badges_label_without_acting_so_a_click_passes_through()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    direction: Direction.Column,
                    align: Align.Start,
                    gap: 8,
                    padding: 8,
                    onClick: Callback.Of(clicks, static c => c.Value++)
                )
            )
            {
                ui.Tag(text: "Member", id: "tag");
                ui.Badge(count: 4, id: "badge");
                ui.StatusBadge(text: "Done", state: StatusBadgeState.Done, id: "status");
            }
        });

        foreach (var id in (string[])["tag", "badge", "status"])
            driver.Click(driver.Get(id));

        await Assert.That(clicks.Value).IsEqualTo(3);
    }

    [Test]
    public async Task A_kbd_spells_its_chord_and_a_click_passes_through()
    {
        var clicks = new Counter();
        using var driver = UiDriver.Render(ui =>
        {
            using (
                ui.Box(
                    direction: Direction.Column,
                    align: Align.Start,
                    gap: 8,
                    onClick: Callback.Of(clicks, static c => c.Value++)
                )
            )
            {
                ui.Kbd(text: "F", id: "f");
                ui.Kbd(chord: Chord.Of(Key.PageUp, ModifierKeys.Control | ModifierKeys.Shift));
                ui.Kbd(chord: Key.Escape);
            }
        });

        driver.Click(driver.Get("f"));

        driver.GetText("Ctrl+Shift+PgUp");
        driver.GetText("Esc");
        await Assert.That(clicks.Value).IsEqualTo(1);
    }

    sealed class BadgeModel
    {
        public int Count;
        public string? Prefix;
    }
}
