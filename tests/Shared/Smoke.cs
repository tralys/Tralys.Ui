using System.Numerics;
using BgfxNet;
using Tralys.Ui.Bgfx;
using Tralys.Ui.DevTools;
using Tralys.Ui.Docking;
using Tralys.Ui.Fonts;

namespace Tralys.Ui;

sealed class Smoke : IDisposable
{
    static readonly TimeSpan FrameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

    readonly BgfxRenderDevice _device;
    readonly FontCollection _fonts;
    readonly TextServices _text;

    Smoke(Size size, float scale)
    {
        _device = new BgfxRenderDevice();
        Renderer = new BgfxViewRenderer(_device);
        _fonts = new FontCollection();
        using (
            var inter =
                typeof(Smoke).Assembly.GetManifestResourceStream("Inter-Regular.otf")
                ?? throw new InvalidOperationException("Inter-Regular.otf is not embedded.")
        )
            _text = new TextServices(_fonts, _fonts.Add(inter), new BgfxTextureFactory());
        Context = new UiContext(_text);
        View = new UiView(Context, new NoHost(), scale) { Size = size };
        Context.Advance(Now);
    }

    public UiContext Context { get; }

    public UiView View { get; }

    public BgfxViewRenderer Renderer { get; }

    public TimeSpan Now { get; private set; }

    public static Smoke Start(Size size, float scale)
    {
        BgfxNet.Bgfx.RenderFrame(0);
        BgfxNet.Bgfx.Init(new Init { Type = RendererType.Noop });
        return new Smoke(size, scale);
    }

    public void Advance()
    {
        Now += FrameTime;
        Context.Advance(Now);
    }

    public void Draw()
    {
        _device.BeginFrame();
        Renderer.Render(View, 0);
        BgfxNet.Bgfx.Frame();
    }

    public void Frame()
    {
        Advance();
        View.Update();
        Draw();
    }

    public void Click(Vector2 at)
    {
        View.PointerMove(Pointer.Mouse, at, MouseButtons.None, false, ModifierKeys.None, Now);
        View.PointerDown(Pointer.Mouse, at, MouseButton.Left, ModifierKeys.None, Now);
        View.PointerUp(Pointer.Mouse, at, MouseButton.Left, ModifierKeys.None, Now);
    }

    public bool Inspects(Node? selected = null)
    {
        using var inspector = new Inspector(View, new NoHost());
        inspector.Update();
        if (selected is not null)
        {
            inspector.Selected = selected;
            inspector.Update();
        }
        return HasText(inspector.View.Root);
    }

    public static Node? Find(Node node, string id)
    {
        foreach (var child in node.Children)
        {
            if (child.Id == id)
                return child;
            if (Find(child, id) is { } found)
                return found;
        }
        return null;
    }

    public static bool HasText(Node node)
    {
        foreach (var child in node.Children)
        {
            if (child.Kind == NodeKind.Text || HasText(child))
                return true;
        }
        return false;
    }

    public static bool RoundTrips(DockManager dock)
    {
        var layout = dock.SaveLayout();
        var left = dock.ElementsAt(DockPosition.Left).Length;
        dock.LoadLayout(layout);
        return left > 0
            && dock.SaveLayout() == layout
            && dock.ElementsAt(DockPosition.Left).Length == left;
    }

    public void Dispose()
    {
        View.Dispose();
        Context.Dispose();
        _text.Dispose();
        _fonts.Dispose();
        Renderer.Dispose();
        _device.Dispose();
        BgfxNet.Bgfx.Shutdown();
    }

    sealed class NoHost : IViewHost
    {
        public void SetCursor(Cursor? cursor) { }

        public string? GetClipboardText() => null;

        public void SetClipboardText(ReadOnlySpan<char> text) { }

        public void StartTextInput(TextInputKind kind, Rect area, bool byContact) { }

        public void StopTextInput() { }
    }
}
