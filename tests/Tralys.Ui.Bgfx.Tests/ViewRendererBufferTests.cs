using Tralys.Ui.Rendering;

namespace Tralys.Ui.Bgfx.Tests;

using BgfxNet;

[NotInParallel(GpuDevice.Key)]
public sealed class ViewRendererBufferTests
{
    const int Size = 64;

    [Test]
    public async Task ARefusedBufferGrow_DrawsNothing_AndTheUnchangedViewDrawsOnceBgfxHasRoom()
    {
        Bgfx.RenderFrame(0);
        Bgfx.Init(new Init { Type = RendererType.Noop });

        int refusedDrawCalls;
        bool redrew;
        int redrawnDrawCalls;
        try
        {
            using var device = new BgfxRenderDevice();
            using var renderer = new BgfxViewRenderer(device);
            using var target = new BgfxRenderTarget(Size, Size);
            var view = new Rectangles { Count = 1 };
            device.BeginFrame();
            renderer.RenderTo(view, target, 0);
            Bgfx.Frame();

            var layout = new VertexLayout();
            layout.Begin(RendererType.Noop).Add(Attrib.Position, 2, AttribType.Float).End();
            var held = new List<DynamicVertexBufferHandle>();
            while (Bgfx.TryCreateDynamicVertexBuffer(1, layout, BufferFlags.None, out var buffer))
                held.Add(buffer);

            view.Count = 1000;
            device.BeginFrame();
            renderer.RenderTo(view, target, 0);
            refusedDrawCalls = renderer.DrawCalls;
            foreach (var buffer in held)
                Bgfx.Destroy(buffer);
            Bgfx.Frame();

            device.BeginFrame();
            redrew = renderer.RenderTo(view, target, 0);
            redrawnDrawCalls = renderer.DrawCalls;
            Bgfx.Frame();
        }
        finally
        {
            Bgfx.Shutdown();
        }

        await Assert.That(refusedDrawCalls).IsEqualTo(0);
        await Assert.That(redrew).IsTrue();
        await Assert.That(redrawnDrawCalls).IsGreaterThan(0);
    }

    sealed class Rectangles : IRenderedView
    {
        readonly RenderCommandBuffer _buffer = new();
        int _drawn;

        public int Count { get; set; }

        public int PixelWidth => Size;

        public int PixelHeight => Size;

        public bool Render(DrawList list)
        {
            if (Count == _drawn)
                return false;

            _drawn = Count;
            var dc = _buffer.Open();
            for (var i = 0; i < Count; i++)
                dc.DrawRectangle(Color.FromRgb(255, 0, 0), new Rect(i % Size, i / Size, 1, 1));
            list.Begin(Size, Size);
            list.Draw(_buffer);
            return true;
        }
    }
}
