using System.Buffers.Binary;
using BgfxNet;
using Tralys.Ui.Bgfx;

namespace Tralys.Ui.Demo;

sealed class OffscreenTarget : IDisposable
{
    const int HeaderSize = 18;
    const byte TrueColor = 2;
    const byte BitsPerPixel = 24;
    const byte TopDown = 0x20;

    readonly BgfxRenderTarget _target;
    readonly BgfxReadback _readback;
    bool _disposed;

    public OffscreenTarget(int width, int height)
    {
        try
        {
            _target = new BgfxRenderTarget(width, height);
        }
        catch (BgfxRefusedException e)
        {
            throw new DemoException(e.Message);
        }
        try
        {
            _readback = new BgfxReadback(_target);
        }
        catch (Exception e) when (e is BgfxException or OutOfMemoryException)
        {
            _target.Dispose();
            throw new DemoException(e.Message);
        }
    }

    public FrameBufferHandle FrameBuffer => _target.FrameBuffer;

    /// <summary>What the last <see cref="Read"/> read back, RGBA rows from the top, once <see cref="Land"/> returned true.</summary>
    public ReadOnlySpan<byte> Pixels => _readback.Pixels;

    // blitView must sort after the drawing views.
    public void Read(ushort blitView)
    {
        try
        {
            _readback.Read(blitView);
        }
        catch (Exception e) when (e is BgfxRefusedException or InvalidOperationException)
        {
            throw new DemoException(e.Message);
        }
    }

    public bool Land()
    {
        try
        {
            return _readback.TryLand();
        }
        catch (InvalidOperationException e)
        {
            throw new DemoException(e.Message);
        }
    }

    public void Save(string path)
    {
        var pixels = _readback.Pixels;
        var file = new byte[HeaderSize + _target.Width * _target.Height * 3];
        file[2] = TrueColor;
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), (ushort)_target.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), (ushort)_target.Height);
        file[16] = BitsPerPixel;
        file[17] = TopDown;
        for (int from = 0, to = HeaderSize; from < pixels.Length; from += 4, to += 3)
        {
            file[to] = pixels[from + 2];
            file[to + 1] = pixels[from + 1];
            file[to + 2] = pixels[from];
        }
        File.WriteAllBytes(path, file);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _readback.Dispose();
        _target.Dispose();
    }
}
