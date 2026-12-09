namespace Tralys.Ui.Compare;

internal readonly record struct Lab(float L, float A, float B)
{
    public float DeltaE(Lab other)
    {
        var (dl, da, db) = (L - other.L, A - other.A, B - other.B);
        return MathF.Sqrt(dl * dl + da * da + db * db);
    }
}

internal static class OkLab
{
    static readonly float[] Linear = BuildLinear();

    static float[] BuildLinear()
    {
        var table = new float[256];
        for (var i = 0; i < table.Length; i++)
        {
            var c = i / 255f;
            table[i] = c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        }
        return table;
    }

    public static Lab From(byte red, byte green, byte blue)
    {
        var (r, g, b) = (Linear[red], Linear[green], Linear[blue]);
        var l = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
        var m = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
        var s = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);
        return new Lab(
            0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
            1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
            0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s
        );
    }

    public static Lab At(byte[] rgb, int pixel) =>
        From(rgb[pixel * 3], rgb[pixel * 3 + 1], rgb[pixel * 3 + 2]);

    /// <summary>The colour as a web hex string, clipped to sRGB.</summary>
    public static string Hex(Lab colour)
    {
        var (red, green, blue) = ToRgb(colour);
        return $"#{red:x2}{green:x2}{blue:x2}";
    }

    /// <summary>The colour in sRGB, clipped to it.</summary>
    public static (byte R, byte G, byte B) ToRgb(Lab colour)
    {
        var l = Cube(colour.L + 0.3963377774f * colour.A + 0.2158037573f * colour.B);
        var m = Cube(colour.L - 0.1055613458f * colour.A - 0.0638541728f * colour.B);
        var s = Cube(colour.L - 0.0894841775f * colour.A - 1.2914855480f * colour.B);
        return (
            Encode(4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s),
            Encode(-1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s),
            Encode(-0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s)
        );
    }

    static float Cube(float value) => value * value * value;

    static byte Encode(float linear)
    {
        var c = Math.Clamp(linear, 0, 1);
        var encoded = c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f;
        return (byte)MathF.Round(encoded * 255);
    }
}
