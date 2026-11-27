using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class TextFlowTests
{
    [Test]
    public async Task Text_switched_to_wrap_after_mount_lays_out_as_text_mounted_wrapped()
    {
        var model = new Model();
        using var switched = UiDriver.Render(
            ui => ui.SqueezedText(wrap: model.Remember),
            new Size(200, 200)
        );
        model.Remember = true;
        switched.Settle();
        using var mounted = UiDriver.Render(ui => ui.SqueezedText(wrap: true), new Size(200, 200));

        await Assert
            .That(switched.Get("text").ViewBounds)
            .IsEqualTo(mounted.Get("text").ViewBounds);
    }
}

public readonly record struct SqueezedTextProps
{
    public bool Wrap { get; init; }
}

/// <summary>Text in a row narrower than it, so its min-content width decides how far it shrinks.</summary>
public sealed class SqueezedText : Component<SqueezedTextProps>
{
    protected override void Render(Ui ui, in SqueezedTextProps p)
    {
        using (ui.Box(width: 60, direction: Direction.Row))
            ui.Text("a few words that wrap", wrap: p.Wrap, id: "text");
    }
}
