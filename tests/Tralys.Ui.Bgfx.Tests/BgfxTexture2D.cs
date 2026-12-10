using Tralys.Ui.Rendering;

namespace Tralys.Ui.Bgfx.Tests;

using BgfxNet;

/// <summary>A texture created from pixels and owned by this object.</summary>
sealed class BgfxTexture2D : RenderTexture, IBgfxTexture, IDisposable
{
    readonly int _width;
    readonly int _height;
    readonly bool _premultiplied;
    TextureHandle _handle;

    BgfxTexture2D(int width, int height, bool premultiplied, TextureHandle handle)
    {
        _width = width;
        _height = height;
        _premultiplied = premultiplied;
        _handle = handle;
    }

    public override int Width => _width;

    public override int Height => _height;

    public override bool IsPremultiplied => _premultiplied;

    public TextureHandle Handle => _handle;

    /// <summary>A texture of <paramref name="pixels"/>, tightly packed in <paramref name="format"/>, sampled as
    /// <paramref name="flags"/> say: clamped and bilinear unless given others.</summary>
    public static BgfxTexture2D Create(
        int width,
        int height,
        TextureFormat format,
        ReadOnlySpan<byte> pixels,
        bool premultiplied = false,
        SamplerFlags flags = SamplerFlags.UClamp | SamplerFlags.VClamp
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var handle = Bgfx.CreateTexture2D(
            checked((ushort)width),
            checked((ushort)height),
            false,
            1,
            format,
            TextureFlags.None,
            flags,
            pixels
        );
        return new BgfxTexture2D(width, height, premultiplied, handle);
    }

    /// <summary>A texture of the straight-alpha RGBA8 <paramref name="pixels"/>, with its mip levels.</summary>
    public static BgfxTexture2D CreateMipmapped(int width, int height, ReadOnlySpan<byte> pixels) =>
        new(width, height, true, BgfxImage.CreateTexture(width, height, pixels));

    public void Dispose()
    {
        if (!_handle.IsValid)
            return;

        Bgfx.Destroy(_handle);
        _handle = default;
    }
}
