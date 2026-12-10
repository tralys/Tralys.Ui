using Tralys.Ui.Bgfx;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Gallery.Textures;

using BgfxNet;

/// <summary>An image file with a texture of its own, its size known from the header. Its pixels load when it is first
/// drawn.</summary>
sealed class FileTexture(AssetTextures owner, string path, ImageHeader header)
    : RenderTexture,
        IBgfxTexture,
        IImageLoad,
        IDisposable
{
    TextureHandle _handle;
    bool _requested;

    public override int Width => header.Width;

    public override int Height => header.Height;

    public override bool IsPremultiplied => !header.IsDds;

    public string Path => path;

    public TextureHandle Handle
    {
        get
        {
            if (!_handle.IsValid && !_requested)
            {
                _requested = true;
                owner.Request(this);
            }
            return _handle;
        }
    }

    /// <summary>Reads, decodes and uploads the file; a file that fails to stays undrawn.</summary>
    public void Load()
    {
        if (_handle.IsValid)
            return;

        var bytes = File.ReadAllBytes(path);
        if (header.IsDds)
        {
            _handle = Bgfx.CreateTexture(bytes, TextureFlags.None, AssetTextures.Sampling);
        }
        else
        {
            var image = header.Decode(bytes);
            _handle = BgfxImage.CreateTexture(image.Width, image.Height, image.Data);
        }
    }

    public void Dispose()
    {
        _requested = true;
        if (!_handle.IsValid)
            return;

        Bgfx.Destroy(_handle);
        _handle = default;
    }
}
