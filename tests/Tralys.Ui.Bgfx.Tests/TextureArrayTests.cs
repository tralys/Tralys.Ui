namespace Tralys.Ui.Bgfx.Tests;

using BgfxNet;

[NotInParallel(GpuDevice.Key)]
public sealed class TextureArrayTests
{
    [Test]
    public async Task AnArrayAsWideAsBgfxAllows_TakesALayer()
    {
        const int Width = 16384;
        Bgfx.RenderFrame(0);
        Bgfx.Init(new Init { Type = RendererType.Noop });
        bool created;
        try
        {
            using var array = new BgfxTextureArray(Width, 1, 1);
            array.Write(0, new byte[Width * 4], Width * 4);
            Bgfx.Frame();
            created = array.Handle.IsValid;
        }
        finally
        {
            Bgfx.Shutdown();
        }

        await Assert.That(created).IsTrue();
    }
}
