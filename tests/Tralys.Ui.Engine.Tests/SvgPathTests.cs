using Tralys.Ui.Rendering;

namespace Tralys.Ui.Engine.Tests;

public sealed class SvgPathTests
{
    [Test]
    public async Task AnArcSweepingAlmostNothing_StillReachesItsEnd()
    {
        var bounds = SvgPath.Parse("M0 0 a10 10 0 0 1 .01 0 l0 5").Bounds;

        await Assert.That(bounds.Right).IsEqualTo(0.01f).Within(1e-5f);
    }
}
