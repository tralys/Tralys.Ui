using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Tralys.Ui.Bgfx;
using Tralys.Ui.Gallery.Textures;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Web;

using BgfxNet;

[SupportedOSPlatform("browser")]
static partial class GalleryPage
{
    const ushort ViewId = BgfxViewRenderer.DefaultLayerViews;
    const double LongestFrameSeconds = 0.1;

    static readonly BrowserHost Host = new();
    static readonly ThemeClear Clear = new(ViewId);
    static SwapChain _swapChain;
    static ResetFlags _resetFlags;
    static Session? _session;
    static int _addressed = -1;
    static TimeSpan _now;
    static double _previousFrame;

    [JSImport("showStory", "main.js")]
    private static partial void ShowStory(string key);

    [JSImport("openLink", "main.js")]
    private static partial void OpenTab(string url);

    [JSExport]
    internal static void Start(int width, int height, double scale, string? story, bool coarse)
    {
        LandAssets();
        StartRenderer(width, height);
        var device = new BgfxRenderDevice();
        var renderer = new BgfxViewRenderer(device);
        var fonts = new GalleryFonts(new BgfxTextureFactory());
        var images = new AssetTextures();
        var context = new UiContext(
            fonts.Services,
            images,
            density: coarse ? Density.Touch : Density.Pointer
        )
        {
            Icons = Icons.Set,
        };
        var view = new UiView(context, Host, (float)scale);
        var model = new GalleryModel(story, states: false, windows: null)
        {
            Copy = static text => Host.SetClipboardText(text),
            OpenLink = static url => OpenTab(url),
        };
        _session = new Session(device, renderer, fonts, images, context, view, model);
        Resize(width, height, scale);
        context.Advance(_now);
        view.Mount(Slot.Of(model, GalleryShell.Root));
    }

    static Session Started =>
        _session
        ?? throw new InvalidOperationException("The page starts the gallery before it calls it.");

    [JSExport]
    [FramePath]
    internal static void Frame(double seconds)
    {
        var elapsed = _previousFrame == 0 ? 0 : seconds - _previousFrame;
        _previousFrame = seconds;
        _now += TimeSpan.FromSeconds(Math.Clamp(elapsed, 0, LongestFrameSeconds));
        var session = Started;
        session.Context.Advance(_now);
        session.Images.Pump();
        session.View.Update();
        session.Device.BeginFrame();
        Clear.Apply(session.Context.Theme);
        session.Renderer.Render(session.View, ViewId, 0, BgfxViewRenderer.DefaultLayerViews);
        Bgfx.Frame();
        if (session.Model.Shown != _addressed)
        {
            _addressed = session.Model.Shown;
            ShowStory(session.Model.Stories[_addressed].Key);
        }
    }

    [JSExport]
    [FramePath]
    internal static void Resize(int width, int height, double scale)
    {
        _swapChain.Width = (uint)width;
        _swapChain.Height = (uint)height;
        Bgfx.Reset(_resetFlags, _swapChain);
        var view = Started.View;
        view.Scale = (float)scale;
        view.Size = new Size(width / (float)scale, height / (float)scale);
    }

    [JSExport]
    internal static void PointerMove(double x, double y, int buttons, int modifiers) =>
        Started.View.PointerMove(
            Pointer.Mouse,
            At(x, y),
            Buttons(buttons),
            buttons != 0,
            (ModifierKeys)modifiers,
            _now
        );

    [JSExport]
    internal static void PointerDown(double x, double y, int button, int modifiers, int clicks) =>
        Started.View.PointerDown(
            Pointer.Mouse,
            At(x, y),
            (MouseButton)button,
            (ModifierKeys)modifiers,
            _now,
            clicks
        );

    [JSExport]
    internal static void PointerUp(double x, double y, int button, int modifiers) =>
        Started.View.PointerUp(
            Pointer.Mouse,
            At(x, y),
            (MouseButton)button,
            (ModifierKeys)modifiers,
            _now
        );

    [JSExport]
    internal static void PointerLeave() => Started.View.PointerLeave(Pointer.Mouse);

    [JSExport]
    internal static void Wheel(double x, double y, double right, double up, int modifiers) =>
        Started.View.Wheel(At(x, y), new Vector2((float)right, (float)up), (ModifierKeys)modifiers);

    [JSExport]
    internal static void TouchDown(int finger, double x, double y, int modifiers) =>
        Started.View.PointerDown(
            Touch(finger),
            At(x, y),
            MouseButton.Left,
            (ModifierKeys)modifiers,
            _now
        );

    [JSExport]
    internal static void TouchMove(int finger, double x, double y, int modifiers) =>
        Started.View.PointerMove(
            Touch(finger),
            At(x, y),
            MouseButtons.Left,
            true,
            (ModifierKeys)modifiers,
            _now
        );

    [JSExport]
    internal static void TouchUp(int finger, double x, double y, int modifiers) =>
        Started.View.PointerUp(
            Touch(finger),
            At(x, y),
            MouseButton.Left,
            (ModifierKeys)modifiers,
            _now
        );

    [JSExport]
    internal static void TouchCancel(int finger) => Started.View.PointerCancel(Touch(finger));

    [JSExport]
    internal static bool KeyDown(string code, string name, int modifiers, bool repeat, string text)
    {
        var view = Started.View;
        var taken = view.KeyDown(BrowserKeys.ToKey(code, name), (ModifierKeys)modifiers, repeat);
        if (text.Length > 0)
            taken |= view.TextInput(text);
        return taken;
    }

    [JSExport]
    internal static void KeyUp(string code, string name, int modifiers) =>
        Started.View.KeyUp(BrowserKeys.ToKey(code, name), (ModifierKeys)modifiers);

    [JSExport]
    internal static void Text(string text) => Started.View.TextInput(text);

    // A Backspace takes back a whole cluster, so compositions are compared by the clusters the editor sees.
    [JSExport]
    internal static void Compose(string shown, string text)
    {
        var view = Started.View;
        var same = 0;
        while (same < shown.Length && same < text.Length)
        {
            var cluster = StringInfo.GetNextTextElementLength(shown.AsSpan(same));
            if (
                StringInfo.GetNextTextElementLength(text.AsSpan(same)) != cluster
                || !shown.AsSpan(same, cluster).SequenceEqual(text.AsSpan(same, cluster))
            )
                break;
            same += cluster;
        }
        for (
            var at = same;
            at < shown.Length;
            at += StringInfo.GetNextTextElementLength(shown.AsSpan(at))
        )
        {
            view.KeyDown(Key.BackSpace, ModifierKeys.None, false);
            view.KeyUp(Key.BackSpace, ModifierKeys.None);
        }
        if (same < text.Length)
            view.TextInput(text.AsSpan(same));
    }

    // iOS raises its keyboard only for a focus made inside the gesture's handler.
    [JSExport]
    internal static void Settle() => Started.View.Update();

    // A paste event is the one way a page reads the clipboard without awaiting.
    [JSExport]
    internal static void Paste(string text)
    {
        Host.Paste(text);
        var view = Started.View;
        view.KeyDown(Key.V, ModifierKeys.Control, false);
        view.KeyUp(Key.V, ModifierKeys.Control);
    }

    [JSExport]
    internal static void Activate() => Started.View.WindowFocus(true);

    [JSExport]
    internal static void Deactivate() => Started.View.WindowFocus(false);

    static Vector2 At(double x, double y) => new((float)x, (float)y);

    static Pointer Touch(int finger) => new(PointerKind.Touch, (ulong)finger);

    // The DOM numbers the right button before the middle one.
    static MouseButtons Buttons(int buttons) =>
        (MouseButtons)(buttons & ~6)
        | ((buttons & 2) != 0 ? MouseButtons.Right : 0)
        | ((buttons & 4) != 0 ? MouseButtons.Middle : 0);

    sealed class Session(
        BgfxRenderDevice device,
        BgfxViewRenderer renderer,
        GalleryFonts fonts,
        AssetTextures images,
        UiContext context,
        UiView view,
        GalleryModel model
    )
    {
        public BgfxRenderDevice Device { get; } = device;

        public BgfxViewRenderer Renderer { get; } = renderer;

        public GalleryFonts Fonts { get; } = fonts;

        public AssetTextures Images { get; } = images;

        public UiContext Context { get; } = context;

        public UiView View { get; } = view;

        public GalleryModel Model { get; } = model;
    }

    static void StartRenderer(int width, int height)
    {
        // Rendering before init keeps bgfx on this thread instead of starting its render thread.
        Bgfx.RenderFrame(0);
        var init = new Init
        {
            Type = RendererType.WebGPU,
            Fallback = false,
            Reset = ResetFlags.Vsync,
        };
        init.SwapChain.Nwh = Marshal.StringToHGlobalAnsi("#canvas");
        init.SwapChain.Width = (uint)width;
        init.SwapChain.Height = (uint)height;
        init.PlatformData.Context = Bgfx.ImportPageWebGpuDevice();
        try
        {
            Bgfx.Init(init);
        }
        catch (BgfxRefusedException e)
        {
            throw new InvalidOperationException(
                $"bgfx could not start its WebGPU renderer: {e.Message}",
                e
            );
        }
        if (Bgfx.GetRendererType() != RendererType.WebGPU)
            throw new InvalidOperationException("bgfx could not start its WebGPU renderer.");

        _swapChain = init.SwapChain;
        _resetFlags = init.Reset;
    }

    // Stories name their images by path under the asset folder, and a page has no files but the ones written here.
    static void LandAssets()
    {
        var assembly = typeof(GalleryPage).Assembly;
        foreach (var name in assembly.GetManifestResourceNames())
        {
            var path = Path.Combine(AppContext.BaseDirectory, name);
            if (Path.GetDirectoryName(path) is { } directory)
                Directory.CreateDirectory(directory);
            using var resource =
                assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException(
                    $"The listed resource {name} does not open."
                );
            using var file = File.Create(path);
            resource.CopyTo(file);
        }
    }
}
