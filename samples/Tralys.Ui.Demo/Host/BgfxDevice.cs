using Tralys.Ui.Bgfx;

namespace Tralys.Ui.Demo;

using BgfxNet;

sealed class BgfxDevice : IDisposable
{
    SwapChain _swapChain;
    readonly ResetFlags _resetFlags;
    readonly bool _headless;
    bool _disposed;

    /// <summary>Starts bgfx on <paramref name="renderer"/>, on the GPU of <paramref name="vendor"/> and, unless it
    /// is zero, <paramref name="device"/> when there is one, or for <see cref="PciIdFlags.SoftwareRasterizer"/> on
    /// Vulkan, a CPU device such as lavapipe.</summary>
    public BgfxDevice(
        SdlWindow window,
        RendererType renderer,
        bool headless,
        bool vsync,
        PciIdFlags vendor = PciIdFlags.None,
        ushort device = 0
    )
    {
        var supported = SupportedRenderers();
        if (Array.IndexOf(supported, renderer) < 0)
            throw new DemoException(
                $"This platform's bgfx has no {Name(renderer)} renderer; it has {string.Join(", ", Array.ConvertAll(supported, Name))}."
            );

        // Rendering before init keeps bgfx on this thread instead of starting its render thread.
        Bgfx.RenderFrame(0);
        var init = new Init
        {
            Type = renderer,
            VendorId = (ushort)vendor,
            DeviceId = device,
            Fallback = false,
            Reset = vsync ? ResetFlags.Vsync : ResetFlags.None,
        };
        if (!headless)
            init.PlatformData.Type = Fill(ref init.SwapChain, window);

        try
        {
            Bgfx.Init(init);
        }
        catch (BgfxRefusedException e)
        {
            throw new DemoException(
                $"bgfx could not start its {Name(renderer)} renderer: {e.Message}"
            );
        }
        if (Bgfx.GetRendererType() != renderer)
        {
            var started = Bgfx.GetRendererType();
            Bgfx.Shutdown();
            throw new DemoException(
                $"bgfx started {Name(started)} when asked for {Name(renderer)}."
            );
        }

        try
        {
            Rendering = new BgfxRenderDevice();
        }
        catch (Exception e)
        {
            Bgfx.Shutdown();
            if (e is NotSupportedException or BgfxRefusedException)
                throw new DemoException(e.Message);
            throw;
        }

        _swapChain = init.SwapChain;
        _resetFlags = init.Reset;
        _headless = headless;
        Renderer = renderer;
    }

    public RendererType Renderer { get; }

    /// <summary>What every view's renderer on this device shares.</summary>
    public BgfxRenderDevice Rendering { get; }

    /// <summary>The PCI vendor id of the device bgfx started on; lavapipe reports Mesa's.</summary>
    public static ushort VendorId => Bgfx.GetCaps().VendorId;

    /// <summary>The PCI device id of the device bgfx started on.</summary>
    public static ushort DeviceId => Bgfx.GetCaps().DeviceId;

    public static RendererType Default =>
        OperatingSystem.IsWindows() ? RendererType.Direct3D11
        : OperatingSystem.IsMacOS() ? RendererType.Metal
        : RendererType.Vulkan;

    public static string Name(RendererType renderer) =>
        renderer switch
        {
            RendererType.Noop => "no-op",
            RendererType.Direct3D11 => "Direct3D 11",
            RendererType.Direct3D12 => "Direct3D 12",
            RendererType.OpenGL => "OpenGL",
            RendererType.OpenGLES => "OpenGL ES",
            _ => renderer.ToString(),
        };

    /// <summary>A frame buffer drawing to <paramref name="window"/>'s own swap chain, made as the first window's
    /// was; the caller destroys it.</summary>
    public FrameBufferHandle CreateWindowTarget(SdlWindow window)
    {
        var swapChain = _swapChain;
        Fill(ref swapChain, window);
        return Bgfx.CreateFrameBuffer(swapChain);
    }

    /// <summary>Resizes <paramref name="target"/>'s swap chain to <paramref name="window"/>'s size, in place: creating
    /// another for the same window would destroy this one twice.</summary>
    [FramePath]
    public void ResizeWindowTarget(FrameBufferHandle target, SdlWindow window)
    {
        var swapChain = _swapChain;
        Fill(ref swapChain, window);
        Bgfx.UpdateSwapChain(target, swapChain);
    }

    static NativeWindowHandleType Fill(ref SwapChain swapChain, SdlWindow window)
    {
        var (nwh, ndt, type) = window.Surface();
        swapChain.Nwh = nwh;
        swapChain.Ndt = ndt;
        swapChain.Width = (uint)window.PixelWidth;
        swapChain.Height = (uint)window.PixelHeight;
        return type;
    }

    [FramePath]
    public void Frame()
    {
        try
        {
            Bgfx.Frame();
        }
        catch (BgfxDeviceLostException)
        {
            throw new DemoException($"bgfx lost the {Name(Renderer)} device.");
        }
    }

    [FramePath]
    public void Resize(int width, int height)
    {
        if (_headless)
            return;

        _swapChain.Width = (uint)width;
        _swapChain.Height = (uint)height;
        Bgfx.Reset(_resetFlags, _swapChain);
    }

    static RendererType[] SupportedRenderers()
    {
        Span<RendererType> supported = stackalloc RendererType[(int)RendererType.Count];
        var count = Bgfx.GetSupportedRenderers(supported);
        return supported[..count].ToArray();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Rendering.Dispose();
        Bgfx.Shutdown();
    }
}
