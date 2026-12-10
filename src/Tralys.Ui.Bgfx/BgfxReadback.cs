namespace Tralys.Ui.Bgfx;

using BgfxNet;

/// <summary>Reads a <see cref="BgfxRenderTarget"/>'s colour, or one of its mips, back to the CPU as RGBA rows from the
/// top: <see cref="Read"/> copies it into a texture of its own and asks bgfx to read that, and <see cref="TryLand"/>
/// takes the pixels once they arrive, some frames later. The target stays the caller's.</summary>
public sealed class BgfxReadback : IDisposable
{
    readonly BgfxRenderTarget _source;
    readonly byte _mip;
    readonly byte[] _pixels;
    readonly HostBuffer _landing;
    TextureHandle _staging;

    /// <param name="source">The target to read.</param>
    /// <param name="mip">Which of its mips to read; any but the first needs a target made with mips.</param>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> is disposed.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused the texture the target is copied into.</exception>
    /// <exception cref="BgfxPoolExhaustedException">Every host buffer is in use.</exception>
    public BgfxReadback(BgfxRenderTarget source, byte mip = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(!source.FrameBuffer.IsValid, source);
        _source = source;
        _mip = mip;
        Width = BgfxTexels.MipSize(source.Width, mip);
        Height = BgfxTexels.MipSize(source.Height, mip);
        _staging = Bgfx.CreateTexture2D(
            (ushort)Width,
            (ushort)Height,
            false,
            1,
            TextureFormat.RGBA8,
            TextureFlags.BlitDst | TextureFlags.ReadBack
        );

        _pixels = new byte[Width * Height * 4];
        try
        {
            _landing = Bgfx.CreateHostBuffer((uint)_pixels.Length);
        }
        catch
        {
            BgfxTexels.Destroy(ref _staging);
            throw;
        }
    }

    /// <summary>The width of the mip read, in pixels.</summary>
    public int Width { get; }

    /// <summary>The height of the mip read, in pixels.</summary>
    public int Height { get; }

    /// <summary>What the last <see cref="Read"/> brought back, once <see cref="TryLand"/> returned true.</summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>Copies the target into the readback on <paramref name="view"/> and asks bgfx to read it back.</summary>
    /// <param name="view">The view the copy runs on, after every view drawing into the target.</param>
    /// <exception cref="ObjectDisposedException">The readback or the target is disposed.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused the read.</exception>
    /// <exception cref="InvalidOperationException">The last read has not landed, or the renderer could not read it
    /// back.</exception>
    public void Read(ushort view)
    {
        ObjectDisposedException.ThrowIf(!_staging.IsValid, this);
        ObjectDisposedException.ThrowIf(!_source.FrameBuffer.IsValid, _source);
        ThrowIfFailed();
        var staging = new TextureRegion { Handle = _staging };
        Bgfx.Blit(view, staging, new TextureRegion { Handle = _source.Color, Mip = _mip });
        Bgfx.Read(staging, _landing);
    }

    /// <summary>Copies what the last <see cref="Read"/> brought back into <see cref="Pixels"/> once it has arrived.</summary>
    /// <returns>Whether it had.</returns>
    /// <exception cref="ObjectDisposedException">The readback is disposed.</exception>
    /// <exception cref="InvalidOperationException">The renderer could not read the target back.</exception>
    public bool TryLand()
    {
        ObjectDisposedException.ThrowIf(!_staging.IsValid, this);
        if (_landing.TryCopyTo(_pixels))
            return true;

        ThrowIfFailed();
        return false;
    }

    public void Dispose()
    {
        if (!_staging.IsValid)
            return;

        Bgfx.Destroy(_landing);
        BgfxTexels.Destroy(ref _staging);
    }

    void ThrowIfFailed()
    {
        if (_landing.ReadStatus == ReadStatus.Failed)
            throw new InvalidOperationException(
                $"The renderer could not read the {Width}x{Height} target back."
            );
    }
}
