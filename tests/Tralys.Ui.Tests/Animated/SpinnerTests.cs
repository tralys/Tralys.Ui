using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using static Tralys.Ui.Tests.AnimatedLooks;

namespace Tralys.Ui.Tests;

public sealed class SpinnerTests
{
    [Test]
    public async Task A_spinner_turns_every_frame_once_a_second_without_end()
    {
        using var driver = UiDriver.Render(ui => ui.Spinner(id: "spinner"), context: TestIcons.Use);
        var spinner = driver.Get("spinner");

        var start = Turn(spinner);
        driver.Frame();
        var stepped = Turned(start, spinner);
        driver.Frame(0.25f - 1f / 60f);
        var quarter = Turned(start, spinner);
        driver.Frame(10f);
        var later = Turned(start, spinner);

        await Assert.That(stepped).IsEqualTo(6f).Within(0.01f);
        await Assert.That(quarter).IsEqualTo(90f).Within(0.01f);
        await Assert.That(later).IsEqualTo(90f).Within(0.01f);
        await Assert.That(driver.View.NeedsFrame).IsTrue();
    }

    static float Turned(float from, Node spinner) => ((Turn(spinner) - from) % 360f + 360f) % 360f;
}
