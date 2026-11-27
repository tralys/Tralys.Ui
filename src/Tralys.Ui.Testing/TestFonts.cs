using Tralys.Ui.Fonts;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Testing;

internal static class TestFonts
{
    static readonly byte[] Inter = Load();

    [ThreadStatic]
    static TextServices? t_services;

    [ThreadStatic]
    static FontCollection? t_fonts;

    public static TextServices ForThisThread()
    {
        if (t_services is { } services)
            return services;
        var fonts = t_fonts = new FontCollection();
        var face = fonts.Add(Inter);
        return t_services = new TextServices(fonts, face, new MemoryTextures(), atlasPageSize: 512);
    }

    public static void ReleaseThread()
    {
        t_services?.Dispose();
        t_services = null;
        t_fonts?.Dispose();
        t_fonts = null;
    }

    static byte[] Load()
    {
        using var stream =
            typeof(TestFonts).Assembly.GetManifestResourceStream(
                "Tralys.Ui.Testing.Inter-Regular.otf"
            ) ?? throw new InvalidOperationException("Tralys.Ui.Testing embeds Inter-Regular.otf.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    sealed class MemoryTextures : ITextureFactory
    {
        public WritableTexture CreateWritable(int width, int height) =>
            new MemoryTexture(width, height);
    }

    sealed class MemoryTexture(int width, int height) : WritableTexture
    {
        readonly byte[] _texels = new byte[width * height];

        public override int Width => width;

        public override int Height => height;

        public override void Write(
            int x,
            int y,
            int w,
            int h,
            ReadOnlySpan<byte> texels,
            int stride
        )
        {
            for (var row = 0; row < h; row++)
                texels.Slice(row * stride, w).CopyTo(_texels.AsSpan((y + row) * width + x));
        }

        public override void Dispose() { }
    }
}
