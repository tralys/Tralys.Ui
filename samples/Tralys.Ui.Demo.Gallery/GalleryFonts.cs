using Tralys.Ui.Fonts;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Gallery;

/// <summary>The faces stories are set in, all embedded: Inter, which text naming no
/// family is set in, its heavier weights, Cascadia Code and the Lucide icon font.</summary>
public sealed class GalleryFonts : IDisposable
{
    static readonly byte[] Inter = Embedded("Inter-Regular.otf");

    static readonly byte[][] Faces =
    [
        Embedded("Inter-Medium.otf"),
        Embedded("Inter-SemiBold.otf"),
        Embedded("Inter-Bold.otf"),
        Embedded("CascadiaCode-Regular.otf"),
        Embedded("Lucide.ttf"),
    ];

    readonly FontCollection _fonts;

    /// <param name="textures">What the glyph atlas's pages are made with: a renderer's textures to draw, or memory
    /// ones to lay out without a GPU.</param>
    public GalleryFonts(ITextureFactory textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        _fonts = new FontCollection();
        var inter = _fonts.Add(Inter);
        foreach (var face in Faces)
            _fonts.Add(face);
        Services = new TextServices(_fonts, inter, textures);
    }

    public TextServices Services { get; }

    static byte[] Embedded(string name)
    {
        using var stream =
            typeof(GalleryFonts).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public void Dispose()
    {
        Services.Dispose();
        _fonts.Dispose();
    }
}
