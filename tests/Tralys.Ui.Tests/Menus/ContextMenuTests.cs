using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class ContextMenuTests
{
    static readonly Slot Rows = Slot.Of(static ui =>
    {
        ui.MenuItem(text: "Copy", id: "copy");
        ui.MenuItem(text: "Paste", id: "paste");
    });

    static Callback<bool> Reports(Log log, string what) =>
        Callback<bool>.Of(log, what, static (l, w, open) => l.Add(open ? w : "shut"));

    [Test]
    public async Task A_right_click_opens_the_menu_at_the_pointer_reporting_with_the_state_it_was_given()
    {
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(padding: 40))
                using (ui.ContextMenu(menu: Rows, onOpenChange: Reports(log, "report")))
                using (ui.Box(width: 200, height: 100, id: "area")) { }
            },
            context: TestIcons.Use
        );
        var area = driver.Get("area").ViewBounds;

        driver.Click(driver.Get("area"), MouseButton.Right);
        var panel = Menus.Panel(driver).ViewBounds;

        await Assert.That(log.ToString()).IsEqualTo("report");
        await Assert
            .That((panel.X, panel.Y))
            .IsEqualTo((area.X + area.Width / 2f, area.Y + area.Height / 2f));
        await Assert.That(driver.Focused).IsEqualTo(Menus.Panel(driver));
    }

    [Test]
    public async Task A_held_finger_opens_the_menu_without_clicking_what_it_held_and_one_slid_off_opens_nothing()
    {
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 40))
                {
                    using (ui.ContextMenu(menu: Rows, onOpenChange: Reports(log, "button")))
                        ui.Button(text: "Hold me", onClick: Menus.Logs(log, "click"), id: "button");
                    using (ui.ContextMenu(menu: Rows, onOpenChange: Reports(log, "area")))
                    using (ui.Box(width: 200, height: 100, id: "area")) { }
                }
            },
            context: TestIcons.Use
        );

        driver.LongPress(driver.Get("button"));
        var held = (log.ToString(), driver.View.Layers.Length);
        driver.Press(Key.Escape);
        var finger = driver.Hold(driver.Get("area"), PointerKind.Touch);
        driver.Frame(0.6f);
        finger.MoveBy(new Vector2(0f, 300f));
        finger.Release();

        await Assert.That(held).IsEqualTo(("button", 1));
        await Assert.That(log.ToString()).IsEqualTo("button shut");
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
    }

    [Test]
    public async Task A_held_finger_opens_the_menu_where_it_lifts_whatever_another_finger_drags_meanwhile()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Row, align: Align.Start, gap: 40))
                {
                    using (ui.ContextMenu(menu: Rows))
                    using (ui.Box(width: 200, height: 100, id: "area")) { }
                    using (ui.Box(width: 200, height: 100, id: "other")) { }
                }
            },
            context: TestIcons.Use
        );
        var area = driver.Get("area").ViewBounds;

        var held = driver.Hold(driver.Get("area"), PointerKind.Touch, settle: false);
        var other = driver.Hold(driver.Get("other"), PointerKind.Touch, settle: false);
        driver.Frame((float)UiView.HoldTime.TotalSeconds);
        other.MoveBy(new Vector2(10f, 10f), settle: false);
        held.Release();
        var panel = Menus.Panel(driver).ViewBounds;

        await Assert
            .That((panel.X, panel.Y))
            .IsEqualTo((area.X + area.Width / 2f, area.Y + area.Height / 2f));
    }

    [Test]
    public async Task A_held_finger_opens_the_menu_where_it_lifts_though_a_hovering_mouse_moves_in_that_frame()
    {
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Row, align: Align.Start, gap: 40))
                {
                    using (ui.ContextMenu(menu: Rows))
                    using (ui.Box(width: 200, height: 100, id: "area")) { }
                    using (ui.Box(width: 200, height: 100, id: "other")) { }
                }
            },
            context: TestIcons.Use
        );
        var area = driver.Get("area").ViewBounds;

        var held = driver.Hold(driver.Get("area"), PointerKind.Touch);
        driver.Frame((float)UiView.HoldTime.TotalSeconds);
        held.Release(settle: false);
        driver.Hover(driver.Get("other"));
        var panel = Menus.Panel(driver).ViewBounds;

        await Assert
            .That((panel.X, panel.Y))
            .IsEqualTo((area.X + area.Width / 2f, area.Y + area.Height / 2f));
    }

    [Test]
    public async Task A_menu_its_owner_opens_after_refusing_a_request_opens_at_the_pointer()
    {
        var board = new MenuBoard();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Row, align: Align.Start, gap: 40))
                {
                    using (ui.ContextMenu(menu: Rows, open: board.Open))
                    using (ui.Box(width: 200, height: 100, id: "area")) { }
                    using (ui.Box(width: 200, height: 100, id: "other")) { }
                }
            },
            context: TestIcons.Use
        );
        var other = driver.Get("other").ViewBounds;

        driver.Click(driver.Get("area"), MouseButton.Right);
        driver.Hover(driver.Get("other"));
        board.Open = true;
        driver.Settle();
        var panel = Menus.Panel(driver).ViewBounds;

        await Assert
            .That((panel.X, panel.Y))
            .IsEqualTo((other.X + other.Width / 2f, other.Y + other.Height / 2f));
    }

    [Test]
    public async Task A_context_menu_with_no_rows_leaves_the_request_to_the_one_around_it()
    {
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.ContextMenu(menu: Rows, onOpenChange: Reports(log, "outer")))
                using (ui.Box(padding: 20))
                using (ui.ContextMenu(onOpenChange: Reports(log, "inner")))
                using (ui.Box(width: 100, height: 60, id: "inner")) { }
            },
            context: TestIcons.Use
        );

        driver.Click(driver.Get("inner"), MouseButton.Right);

        await Assert.That(log.ToString()).IsEqualTo("outer");
        await Assert.That(driver.View.Layers.Length).IsEqualTo(1);
    }

    [Test]
    public async Task A_right_click_inside_an_open_menu_opens_no_context_menu_of_the_area_around_it()
    {
        var log = new Log();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(padding: 20))
                using (ui.ContextMenu(menu: Rows, onOpenChange: Reports(log, "area")))
                using (ui.Box(width: 300, height: 200, align: Align.Start))
                    ui.MenuButton(text: "Actions", menu: MenuButtons.Rows, id: "menu");
            },
            context: TestIcons.Use
        );

        driver.Click(driver.Get("menu"));
        driver.Click(driver.Get("rename"), MouseButton.Right);

        await Assert.That(log.ToString()).IsEqualTo("");
        await Assert.That(Menus.Panels(driver)).IsEqualTo(1);
    }
}
