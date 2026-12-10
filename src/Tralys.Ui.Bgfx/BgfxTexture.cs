using System.Numerics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Bgfx;

using BgfxNet;

/// <summary>A <see cref="RenderTexture"/> <see cref="BgfxViewRenderer"/> can bind.</summary>
[Trusted]
public interface IBgfxTexture
{
    /// <summary>Read once per frame by each batch drawing the texture. While it is invalid, such as while the pixels
    /// load or after they were evicted, the batch is skipped; an adapter over evicted pixels asks for them again here.</summary>
    [FramePath]
    TextureHandle Handle { get; }
}

static class BgfxTexels
{
    public static TextureHandle CreateZeroed(
        int width,
        int height,
        ushort layers,
        TextureFormat format,
        int bytesPerTexel,
        bool hasMips = false
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var handle = Bgfx.CreateTexture2D(
            checked((ushort)width),
            checked((ushort)height),
            hasMips,
            layers,
            format,
            samplerFlags: SamplerFlags.UClamp | SamplerFlags.VClamp
        );

        // bgfx makes a texture created with memory immutable, so the zeros go in as the first updates.
        var levels = hasMips ? MipLevels(width, height) : 1;
        for (ushort layer = 0; layer < layers; layer++)
        {
            for (byte level = 0; level < levels; level++)
            {
                var levelWidth = MipSize(width, level);
                var levelHeight = MipSize(height, level);
                Bgfx.UpdateTexture2D(
                    handle,
                    layer,
                    level,
                    0,
                    0,
                    (ushort)levelWidth,
                    (ushort)levelHeight,
                    checked((uint)(levelWidth * bytesPerTexel * levelHeight)),
                    static (zeros, _) => zeros.Clear(),
                    0
                );
            }
        }
        return handle;
    }

    public static int MipLevels(int width, int height) =>
        1 + BitOperations.Log2((uint)Math.Max(width, height));

    public static int MipSize(int size, int level) => Math.Max(size >> level, 1);

    public static long ChainBytes(int width, int height)
    {
        var bytes = 0L;
        var levels = MipLevels(width, height);
        for (var level = 0; level < levels; level++)
            bytes += (long)MipSize(width, level) * MipSize(height, level) * 4;
        return bytes;
    }

    public static void FillChain(
        ReadOnlySpan<byte> straight,
        int stride,
        int width,
        int height,
        Span<byte> chain
    )
    {
        Premultiply(straight, stride, width, height, chain);
        var at = 0;
        var levels = MipLevels(width, height);
        for (var level = 1; level < levels; level++)
        {
            var fromWidth = MipSize(width, level - 1);
            var fromHeight = MipSize(height, level - 1);
            var fromSize = fromWidth * fromHeight * 4;
            var toWidth = MipSize(width, level);
            var toHeight = MipSize(height, level);
            ShrinkRgba(
                chain.Slice(at, fromSize),
                fromWidth,
                fromHeight,
                chain.Slice(at + fromSize, toWidth * toHeight * 4),
                toWidth,
                toHeight
            );
            at += fromSize;
        }
    }

    public static void ThrowUnlessImage(int width, int height, int stride, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width * 4);
        ArgumentOutOfRangeException.ThrowIfLessThan(length, stride * height);
    }

    public static void Premultiply(
        ReadOnlySpan<byte> straight,
        int stride,
        int width,
        int height,
        Span<byte> to
    )
    {
        var at = 0;
        for (var y = 0; y < height; y++)
        {
            var row = straight.Slice(y * stride, width * 4);
            for (var x = 0; x < row.Length; x += 4)
            {
                int alpha = row[x + 3];
                to[at++] = (byte)((row[x] * alpha + 127) / 255);
                to[at++] = (byte)((row[x + 1] * alpha + 127) / 255);
                to[at++] = (byte)((row[x + 2] * alpha + 127) / 255);
                to[at++] = (byte)alpha;
            }
        }
    }

    // Each texel averages the share of the level above that it covers, so an odd size shrinks without shifting the image.
    public static void ShrinkRgba(
        ReadOnlySpan<byte> from,
        int fromWidth,
        int fromHeight,
        Span<byte> to,
        int toWidth,
        int toHeight
    )
    {
        var at = 0;
        var total = (long)fromWidth * fromHeight;
        for (var y = 0; y < toHeight; y++)
        {
            var top = y * fromHeight;
            var bottom = top + fromHeight;
            for (var x = 0; x < toWidth; x++)
            {
                var left = x * fromWidth;
                var right = left + fromWidth;
                long r = 0,
                    g = 0,
                    b = 0,
                    a = 0;
                for (var fromY = top / toHeight; fromY * toHeight < bottom; fromY++)
                {
                    var tall =
                        Math.Min(bottom, (fromY + 1) * toHeight) - Math.Max(top, fromY * toHeight);
                    for (var fromX = left / toWidth; fromX * toWidth < right; fromX++)
                    {
                        var wide =
                            Math.Min(right, (fromX + 1) * toWidth)
                            - Math.Max(left, fromX * toWidth);
                        var weight = (long)wide * tall;
                        var texel = from.Slice((fromY * fromWidth + fromX) * 4, 4);
                        r += texel[0] * weight;
                        g += texel[1] * weight;
                        b += texel[2] * weight;
                        a += texel[3] * weight;
                    }
                }
                to[at++] = (byte)((r + total / 2) / total);
                to[at++] = (byte)((g + total / 2) / total);
                to[at++] = (byte)((b + total / 2) / total);
                to[at++] = (byte)((a + total / 2) / total);
            }
        }
    }

    [FramePath]
    public static void Write(
        RenderTexture texture,
        TextureHandle handle,
        ushort layer,
        int bytesPerTexel,
        int x,
        int y,
        int width,
        int height,
        ReadOnlySpan<byte> texels,
        int stride
    )
    {
        ObjectDisposedException.ThrowIf(!handle.IsValid, texture);
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x + width, texture.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(y + height, texture.Height);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width * bytesPerTexel);
        ArgumentOutOfRangeException.ThrowIfLessThan(texels.Length, stride * height);

        Bgfx.UpdateTexture2D(
            handle,
            layer,
            0,
            (ushort)x,
            (ushort)y,
            (ushort)width,
            (ushort)height,
            texels[..(stride * height)],
            checked((ushort)stride)
        );
    }

    [FramePath]
    public static void Destroy(ref TextureHandle handle)
    {
        if (!handle.IsValid)
            return;

        Bgfx.Destroy(handle);
        handle = default;
    }
}

/// <summary>A clamped, bilinear R8 texture whose texels are written after it is created.</summary>
public sealed class BgfxWritableTexture : WritableTexture, IBgfxTexture
{
    const int BytesPerTexel = 1;

    readonly int _width;
    readonly int _height;
    TextureHandle _handle;

    public BgfxWritableTexture(int width, int height)
    {
        _width = width;
        _height = height;
        _handle = BgfxTexels.CreateZeroed(width, height, 1, TextureFormat.R8, BytesPerTexel);
    }

    public override int Width => _width;

    public override int Height => _height;

    public TextureHandle Handle => _handle;

    public override void Write(
        int x,
        int y,
        int width,
        int height,
        ReadOnlySpan<byte> texels,
        int stride
    ) => BgfxTexels.Write(this, _handle, 0, BytesPerTexel, x, y, width, height, texels, stride);

    public override void Dispose() => BgfxTexels.Destroy(ref _handle);
}

/// <summary>Uploads decoded images with the mip levels that let them shrink without stair-stepping.</summary>
public static class BgfxImage
{
    /// <summary>A clamped, bilinear RGBA8 texture with every mip level of <paramref name="straightRgba"/>, tightly packed
    /// straight-alpha texels. Its texels are stored premultiplied, so the <see cref="RenderTexture"/> over it reports
    /// <see cref="RenderTexture.IsPremultiplied"/>. The caller destroys it.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused it; <see cref="BgfxRefusedException.Reason"/> says
    /// why.</exception>
    public static TextureHandle CreateTexture(
        int width,
        int height,
        ReadOnlySpan<byte> straightRgba
    )
    {
        BgfxTexels.ThrowUnlessImage(width, height, width * 4, straightRgba.Length);

        return Bgfx.CreateTexture2D(
            checked((ushort)width),
            checked((ushort)height),
            true,
            1,
            TextureFormat.RGBA8,
            TextureFlags.None,
            SamplerFlags.UClamp | SamplerFlags.VClamp,
            checked((uint)BgfxTexels.ChainBytes(width, height)),
            static (chain, image) => image.FillChain(chain),
            new StraightImage(straightRgba, width, height)
        );
    }

    readonly ref struct StraightImage(ReadOnlySpan<byte> rgba, int width, int height)
    {
        readonly ReadOnlySpan<byte> _rgba = rgba;

        public void FillChain(scoped Span<byte> chain) =>
            BgfxTexels.FillChain(_rgba, width * 4, width, height, chain);
    }
}

/// <summary>A clamped, bilinear RGBA8 texture array with mip levels, whose layers are written whole after it is created.
/// They are written straight-alpha and stored premultiplied.</summary>
public sealed class BgfxTextureArray : RenderTextureArray, IBgfxTexture, IDisposable
{
    // Direct3D 11 views a one-layer texture as plain 2D, which an array sampler cannot read.
    internal const ushort MinLayers = 2;
    const int BytesPerTexel = 4;

    readonly int _width;
    readonly int _height;
    readonly int _layers;
    TextureHandle _handle;

    public BgfxTextureArray(int width, int height, int layers)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layers);
        _width = width;
        _height = height;
        _layers = layers;
        _handle = BgfxTexels.CreateZeroed(
            width,
            height,
            Math.Max(checked((ushort)layers), MinLayers),
            TextureFormat.RGBA8,
            BytesPerTexel,
            hasMips: true
        );
    }

    public override int Width => _width;

    public override int Height => _height;

    public override int LayerCount => _layers;

    public override bool IsPremultiplied => true;

    public TextureHandle Handle => _handle;

    /// <summary>Replaces <paramref name="layer"/>'s image and its mip levels with the straight-alpha
    /// <paramref name="texels"/>, <paramref name="stride"/> bytes per row; they draw from the next frame submitted.</summary>
    public void Write(int layer, ReadOnlySpan<byte> texels, int stride)
    {
        ObjectDisposedException.ThrowIf(!_handle.IsValid, this);
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, _layers);
        BgfxTexels.ThrowUnlessImage(_width, _height, stride, texels.Length);

        var levels = BgfxTexels.MipLevels(_width, _height);
        var next = SharedArrays<byte>.Rent(
            BgfxTexels.MipSize(_width, 1) * BgfxTexels.MipSize(_height, 1) * BytesPerTexel
        );
        try
        {
            for (byte level = 0; level < levels; level++)
            {
                var width = BgfxTexels.MipSize(_width, level);
                var height = BgfxTexels.MipSize(_height, level);
                Bgfx.UpdateTexture2D(
                    _handle,
                    (ushort)layer,
                    level,
                    0,
                    0,
                    (ushort)width,
                    (ushort)height,
                    (uint)(width * height * BytesPerTexel),
                    static (block, chain) => chain.Fill(block),
                    new ChainLevel(texels, stride, _width, _height, level, levels, next)
                );
            }
        }
        finally
        {
            SharedArrays<byte>.Return(next);
        }
    }

    public void Dispose() => BgfxTexels.Destroy(ref _handle);

    // bgfx's block is readable only while it is filled, so each level leaves the one below it in next.
    readonly ref struct ChainLevel(
        ReadOnlySpan<byte> straight,
        int stride,
        int width,
        int height,
        byte level,
        int levels,
        Span<byte> next
    )
    {
        readonly ReadOnlySpan<byte> _straight = straight;
        readonly Span<byte> _next = next;

        public void Fill(scoped Span<byte> block)
        {
            var levelWidth = BgfxTexels.MipSize(width, level);
            var levelHeight = BgfxTexels.MipSize(height, level);
            if (level == 0)
                BgfxTexels.Premultiply(_straight, stride, width, height, block);
            else
                _next[..block.Length].CopyTo(block);

            if (level + 1 < levels)
                BgfxTexels.ShrinkRgba(
                    block,
                    levelWidth,
                    levelHeight,
                    _next,
                    BgfxTexels.MipSize(width, level + 1),
                    BgfxTexels.MipSize(height, level + 1)
                );
        }
    }
}

/// <summary>Creates <see cref="BgfxWritableTexture"/>s on the bgfx device.</summary>
public sealed class BgfxTextureFactory : ITextureFactory
{
    public WritableTexture CreateWritable(int width, int height) =>
        new BgfxWritableTexture(width, height);
}
