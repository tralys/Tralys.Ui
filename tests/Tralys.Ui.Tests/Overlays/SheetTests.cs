using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class SheetTests
{
    [Test]
    public async Task A_sheet_closes_on_escape_and_on_a_scrim_press_but_not_on_a_press_in_its_panel_and_gives_focus_back_to_its_opener()
    {
        var open = new Switches();
        var reports = new Reports();
        using var driver = UiDriver.Render(
            ui =>
            {
                ui.Button(
                    text: "Open",
                    onClick: Callback.Of(open, static s => s.A = true),
                    id: "opener"
                );
                using (
                    ui.Sheet(
                        open: open.A,
                        onOpenChange: Callback<bool>.Of(
                            open,
                            reports,
                            static (s, r, value) =>
                            {
                                r.Opens.Add(value);
                                s.A = value;
                            }
                        )
                    )
                )
                using (ui.Box(focusable: true, width: 40, height: 20, id: "inside")) { }
            },
            size: new Size(640, 480)
        );
        var scrim = new Vector2(630f, 240f);

        driver.Click(driver.Get("opener"));
        driver.Click(driver.Get("inside"));
        var kept = (reports.Opens.Count, driver.View.Layers.Length);
        driver.Press(Key.Escape);
        var escaped = driver.Focused == driver.Get("opener");
        driver.Click(driver.Get("opener"));
        driver.Click(scrim);

        await Assert.That(kept).IsEqualTo((0, 1));
        await Assert.That(escaped).IsTrue();
        await Assert.That(reports.Opens).IsEquivalentTo([false, false]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
        await Assert.That(driver.Focused).IsEqualTo(driver.Get("opener"));
    }

    [Test]
    public async Task A_sheet_given_a_transition_slides_in_from_its_edge_and_back_out_to_it_staying_drawn_until_out()
    {
        var left = Slide(SheetEdge.Left);
        var right = Slide(SheetEdge.Right);

        await Assert.That(left).IsEqualTo((-1, 0, 1, -1, 0));
        await Assert.That(right).IsEqualTo((1, 0, 1, 1, 0));
    }

    static (int Opening, int Open, int Drawn, int Closing, int Out) Slide(SheetEdge edge)
    {
        var open = new Switches();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Sheet(open: open.A, edge: edge, transition: new Transition(0.2f)))
                    ui.Text("Settings");
            },
            size: new Size(640, 480)
        );
        int Shift() =>
            Math.Sign(Kids.Of(driver.BoxOf<Sheet.Scrim>())[0].Visual.Transform.Matrix.M31);

        open.A = true;
        driver.Frame();
        driver.Frame(0.1f);
        var opening = Shift();
        driver.Settle();
        var rest = Shift();
        open.A = false;
        driver.Frame();
        driver.Frame(0.1f);
        var drawn = driver.View.Layers.Length;
        var closing = Shift();
        driver.Settle();

        return (opening, rest, drawn, closing, driver.View.Layers.Length);
    }
}
