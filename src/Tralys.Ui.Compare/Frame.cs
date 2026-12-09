using StbImageSharp;
using StbImageWriteSharp;

namespace Tralys.Ui.Compare;

/// <summary>A capture's pixels, red, green and blue: a screenshot's alpha is whatever the frame buffer held.</summary>
internal sealed class Frame(int width, int height, byte[] rgb)
{
    public int Width => width;

    public int Height => height;

    public byte[] Rgb => rgb;

    public static Frame Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        ImageResult image;
        try
        {
            image = ImageResult.FromMemory(bytes, StbImageSharp.ColorComponents.RedGreenBlue);
        }
        catch (Exception e)
        {
            throw new InvalidDataException($"{path} is no image: {e.Message}", e);
        }
        return new Frame(image.Width, image.Height, image.Data);
    }

    public Frame Cut(int x, int y, int cutWidth, int cutHeight)
    {
        var (left, top) = (Math.Clamp(x, 0, width), Math.Clamp(y, 0, height));
        var (w, h) = (Math.Min(cutWidth, width - left), Math.Min(cutHeight, height - top));
        var cut = new byte[w * h * 3];
        for (var row = 0; row < h; row++)
            Buffer.BlockCopy(rgb, ((top + row) * width + left) * 3, cut, row * w * 3, w * 3);
        return new Frame(w, h, cut);
    }

    public void SavePng(string path)
    {
        using var file = File.Create(path);
        new ImageWriter().WritePng(
            rgb,
            width,
            height,
            StbImageWriteSharp.ColorComponents.RedGreenBlue,
            file
        );
    }
}

/// <summary>A frame with where its layout sits on it: a box's pixel is its view units times the scale, less the origin.
/// <paramref name="Known"/> is false when nothing says where the frame was cut from.</summary>
internal sealed record PlacedFrame(
    Frame Frame,
    float OriginX,
    float OriginY,
    float Scale,
    bool Known
)
{
    public Box ToPixels(Box units) =>
        new(
            units.X * Scale - OriginX,
            units.Y * Scale - OriginY,
            units.Width * Scale,
            units.Height * Scale
        );

    /// <summary>Places <paramref name="raw"/> under <paramref name="layout"/>'s crop, cutting a frame that holds more
    /// than the crop.</summary>
    public static PlacedFrame Place(Frame raw, CaptureLayout layout)
    {
        var scale = layout.Scale;
        var (viewWidth, viewHeight) = (layout.ViewWidth * scale, layout.ViewHeight * scale);
        if (layout.Crop is { } crop)
        {
            var whole = raw.Width > crop.Width + 1 || raw.Height > crop.Height + 1;
            var frame = whole
                ? raw.Cut((int)crop.X, (int)crop.Y, (int)crop.Width, (int)crop.Height)
                : raw;

            // A crop the size of the view is the view: a story's boxes are in the canvas it was cut to.
            var isView = Near(crop.Width, viewWidth) && Near(crop.Height, viewHeight);
            return new PlacedFrame(frame, isView ? 0 : crop.X, isView ? 0 : crop.Y, scale, true);
        }

        if (Near(raw.Width, viewWidth) && Near(raw.Height, viewHeight))
            return new PlacedFrame(raw, 0, 0, scale, true);

        var root = layout.Root.Box;
        if (Near(raw.Width, root.Width * scale) && Near(raw.Height, root.Height * scale))
            return new PlacedFrame(raw, root.X * scale, root.Y * scale, scale, true);

        var drawn = layout.Root.Drawn().Select(static node => node.Visible).ToList();
        if (drawn.Count > 0)
        {
            var view = new Box(0, 0, layout.ViewWidth, layout.ViewHeight);
            var union = drawn.Where(view.Intersects).Aggregate(root, static (a, b) => a.Union(b));
            if (Near(raw.Width, union.Width * scale) && Near(raw.Height, union.Height * scale))
                return new PlacedFrame(raw, union.X * scale, union.Y * scale, scale, true);
        }

        return new PlacedFrame(raw, root.X * scale, root.Y * scale, scale, false);
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) <= 1f;
}
