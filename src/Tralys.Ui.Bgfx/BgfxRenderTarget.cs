using Tralys.Ui.Rendering;

namespace Tralys.Ui.Bgfx;

using BgfxNet;

/// <summary>An offscreen RGBA8 colour target, clamped and bilinear when sampled. A view draws into it through
/// <see cref="FrameBuffer"/>, and an image draws it as a texture. Its size is fixed: another size takes a new target,
/// and a new source for the images showing it.</summary>
public sealed class BgfxRenderTarget : RenderTexture, IBgfxTexture, IDisposable
{
    const SamplerFlags Sampling = SamplerFlags.UClamp | SamplerFlags.VClamp;

    readonly bool _premultiplied = true;
    readonly int _width;
    readonly int _height;
    TextureHandle _color;

    /// <param name="width">The width in pixels, up to 65535.</param>
    /// <param name="height">The height in pixels, up to 65535.</param>
    /// <param name="mips">Whether to keep a mip chain for sampling it smaller than it is, such as on a distant surface.
    /// bgfx rebuilds the chain when the next view drawing into another target runs, as the view sampling it does.</param>
    /// <param name="depth">Whether to attach a depth and stencil buffer, for a 3D scene drawn into it. A view draws without
    /// one.</param>
    /// <param name="premultiplied">Whether its colour is premultiplied, as a view draws it; false for a scene drawn with
    /// straight alpha.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is not from 1 to 65535.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused a texture or the frame buffer;
    /// <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public BgfxRenderTarget(
        int width,
        int height,
        bool mips = false,
        bool depth = false,
        bool premultiplied = true
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, ushort.MaxValue);
        _width = width;
        _height = height;
        _premultiplied = premultiplied;
        var color = Bgfx.CreateTexture2D(
            (ushort)width,
            (ushort)height,
            mips,
            1,
            TextureFormat.RGBA8,
            TextureFlags.Rt,
            Sampling
        );
        var depthStencil = default(TextureHandle);
        try
        {
            if (depth)
                depthStencil = Bgfx.CreateTexture2D(
                    (ushort)width,
                    (ushort)height,
                    false,
                    1,
                    TextureFormat.D24S8,
                    TextureFlags.RtWriteOnly
                );
            ReadOnlySpan<TextureHandle> attachments = [color, depthStencil];
            FrameBuffer = Bgfx.CreateFrameBuffer(
                attachments[..(depth ? 2 : 1)],
                destroyTexture: true
            );
        }
        catch
        {
            Bgfx.Destroy(color);
            BgfxTexels.Destroy(ref depthStencil);
            throw;
        }
        _color = color;
    }

    BgfxRenderTarget(
        ushort width,
        ushort height,
        TextureHandle color,
        FrameBufferHandle frameBuffer
    )
    {
        _width = width;
        _height = height;
        _color = color;
        FrameBuffer = frameBuffer;
    }

    public override int Width => _width;

    public override int Height => _height;

    public override bool IsPremultiplied => _premultiplied;

    TextureHandle IBgfxTexture.Handle => _color;

    public FrameBufferHandle FrameBuffer { get; private set; }

    /// <summary>The colour attachment, to sample or to blit from.</summary>
    public TextureHandle Color => _color;

    [FramePath]
    internal static BgfxRenderTarget? TryCreate(ushort width, ushort height)
    {
        if (
            !Bgfx.TryCreateTexture2D(
                width,
                height,
                false,
                1,
                TextureFormat.RGBA8,
                TextureFlags.Rt,
                Sampling,
                out var color
            )
        )
            return null;
        if (Bgfx.TryCreateFrameBuffer([color], destroyTexture: true, out var frameBuffer))
            return new BgfxRenderTarget(width, height, color, frameBuffer);

        Bgfx.Destroy(color);
        return null;
    }

    [FramePath]
    public void Dispose()
    {
        if (!FrameBuffer.IsValid)
            return;

        Bgfx.Destroy(FrameBuffer);
        FrameBuffer = default;
        _color = default;
    }
}
