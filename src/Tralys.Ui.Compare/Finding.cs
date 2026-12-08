using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Tralys.Ui.Compare;

/// <summary>How plainly a difference shows to the eye. It orders the report's worklist and gates nothing.</summary>
internal enum Strength
{
    Faint,
    Visible,
    Strong,
}

/// <summary>Triage order: what a reader should look at first comes first.</summary>
internal enum DiffClass
{
    Missing,
    Layout,
    NonText,
    Input,
    Text,
    Within1,
    AaOnly,
}

/// <summary>What was measured to differ. One element can differ in several at once, each accepted on its own.</summary>
internal enum Aspect
{
    Capture,
    Route,
    Presence,
    Box,
    TextString,
    TextDrawn,
    Pixels,
    Input,
}

internal static class Aspects
{
    public static string Key(this Aspect a) =>
        a switch
        {
            Aspect.Capture => "capture",
            Aspect.Route => "route",
            Aspect.Presence => "presence",
            Aspect.Box => "box",
            Aspect.TextString => "text-string",
            Aspect.TextDrawn => "text-drawn",
            Aspect.Pixels => "pixels",
            Aspect.Input => "input",
            _ => throw new ArgumentOutOfRangeException(nameof(a)),
        };
}

internal static class DiffClasses
{
    public static string Key(this DiffClass c) =>
        c switch
        {
            DiffClass.Missing => "missing",
            DiffClass.Layout => "layout",
            DiffClass.NonText => "non-text",
            DiffClass.Input => "input",
            DiffClass.Text => "text",
            DiffClass.Within1 => "within-1",
            DiffClass.AaOnly => "aa-only",
            _ => throw new ArgumentOutOfRangeException(nameof(c)),
        };

    public static string Label(this DiffClass c) =>
        c switch
        {
            DiffClass.Missing => "Missing / unported",
            DiffClass.Layout => "Layout",
            DiffClass.NonText => "Non-text",
            DiffClass.Input => "Input",
            DiffClass.Text => "Text",
            DiffClass.Within1 => "Layout within 1",
            DiffClass.AaOnly => "AA-only / driver noise",
            _ => throw new ArgumentOutOfRangeException(nameof(c)),
        };

    /// <summary>Whether a class starts folded away in the report, with its count still shown.</summary>
    public static bool StartsCollapsed(this DiffClass c) => c >= DiffClass.Within1;
}

internal sealed class Finding
{
    public required DiffClass Class { get; init; }

    public required Aspect Aspect { get; init; }

    /// <summary>The path that identifies this difference in its route: the first arm's, or the second's when only it
    /// has the element.</summary>
    public required string Element { get; init; }

    public required string ElementType { get; init; }
    public string? PathA { get; init; }
    public string? PathB { get; init; }

    /// <summary>"b" when <see cref="Element"/> names an element only the second arm has, which keeps it apart from a
    /// first-arm element at the same path; null otherwise.</summary>
    public string? Arm => PathA is null && PathB is not null ? "b" : null;

    /// <summary>What differs here, with its amounts.</summary>
    public required string Summary { get; init; }

    /// <summary>What differs without the amounts, where they would split one fix: identical ones on the same part fold
    /// into one cause. The summary stands in when there is none.</summary>
    public string? Headline { get; init; }

    public string Grouped => Headline ?? Summary;

    /// <summary>What differs in a few words with its amounts, as the second arm has it: the run's printed line.</summary>
    public required string Brief { get; init; }

    public Strength Strength { get; init; } = Strength.Visible;

    /// <summary>The measured values: what makes this entry reopen when they change.</summary>
    public required string Measure { get; init; }

    /// <summary>The element's pixels in the first arm's frame, or its view units with no frame.</summary>
    public Box? BoxA { get; init; }

    public Box? BoxB { get; init; }
    public float Dx { get; init; }
    public float Dy { get; init; }
    public float Dw { get; init; }
    public float Dh { get; init; }
    public string Cause { get; set; } = "";
    public double Magnitude { get; init; }
    public Dictionary<string, double> Scores { get; init; } = [];
    public int Followers { get; set; }

    /// <summary>The pointer cells the arms disagree on, as x, y and whether the second arm takes it.</summary>
    public List<(int X, int Y, bool SecondTakes)>? Cells { get; init; }

    /// <summary>The colour that differs in each arm: the ink for text, otherwise the mean over the pixels that differ.</summary>
    public Lab? ColourA { get; init; }

    public Lab? ColourB { get; init; }

    public string Signature(string subject) => Hash($"{Class.Key()}|{subject}|{Grouped}|{Cause}");

    public string Fingerprint(string route) => Hash($"{route}|{Class.Key()}|{Element}|{Measure}");

    static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}

internal static class Format
{
    public static string Units(float value)
    {
        var rounded = MathF.Round(value, 2);
        return (rounded == 0 ? 0 : rounded).ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string Signed(float value)
    {
        var text = Units(value);
        return value > 0 && text != "0" ? "+" + text : text;
    }

    public static string Score(double value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string Pixels(float value) =>
        MathF
            .Abs(value)
            .ToString(MathF.Abs(value) >= 3 ? "0" : "0.#", CultureInfo.InvariantCulture);
}

/// <summary>What a difference is called on the report, and how plainly it shows.</summary>
internal static class Words
{
    const float VisibleBox = 3;
    const float StrongBox = 10;
    const double VisibleColour = 0.08;
    const double StrongColour = 0.25;
    const double StrongArea = 100;
    const double LargeArea = 1000;
    const double SmallestArea = 16;
    const double VisibleInk = 0.12;
    const double VisibleShape = 0.8;
    const int StrongCells = 32;
    const float SmallestShift = 0.003f;

    public static string Box(float dx, float dy, float dw, float dh)
    {
        var parts = new List<string>();
        Direction(parts, dx, "right", "left");
        Direction(parts, dy, "lower", "higher");
        Direction(parts, dw, "wider", "narrower");
        Direction(parts, dh, "taller", "shorter");
        return parts.Count == 0 ? "Box differs" : Sentence(string.Join(", ", parts));
    }

    public static string TextShown(string first, string second) =>
        $"Says \"{second}\" instead of \"{first}\"";

    public static string BoxBrief(float dx, float dy, float dw, float dh)
    {
        var parts = new List<string>(2);
        if (Format.Units(dx) != "0" || Format.Units(dy) != "0")
            parts.Add($"moved {Format.Signed(dx)},{Format.Signed(dy)}");
        if (Format.Units(dw) != "0" || Format.Units(dh) != "0")
            parts.Add($"resized {Format.Signed(dw)},{Format.Signed(dh)}");
        return parts.Count == 0 ? "box differs" : string.Join("; ", parts);
    }

    public static string TextShownBrief(string first, string second) =>
        $"says {Quote(second)} not {Quote(first)}";

    public static string TextDrawnBrief(
        TextResult score,
        float? offBy,
        bool background,
        bool ink,
        bool shape
    )
    {
        if (score.InkMissing)
            return "text on one side only";

        var clauses = new List<string>();
        if (offBy is { } off)
            clauses.Add($"text {Format.Pixels(off)} px off");
        if (ink)
            clauses.Add(Tint("ink", score.InkDeltaE, score.InkA, score.InkB));
        if (shape)
            clauses.Add("letter shapes differ");
        if (background)
            clauses.Add(
                Tint("background", score.BackgroundDeltaE, score.BackgroundA, score.BackgroundB)
            );
        return clauses.Count == 0 ? "text differs" : string.Join("; ", clauses);
    }

    public static string PaintBrief(double worst, int area, Lab first, Lab second) =>
        $"{Tint("paint", worst, first, second)} over {area} px";

    public static string PointerBrief(int cells, int secondTakes) =>
        secondTakes == cells ? $"takes the pointer on {cells} cells"
        : secondTakes == 0 ? $"lets the pointer through on {cells} cells"
        : $"takes the pointer differently on {cells} cells";

    public static string TextDrawn(
        TextResult score,
        float? offBy,
        bool background,
        bool ink,
        bool shape,
        string arm
    )
    {
        if (score.InkMissing)
            return "Text is drawn on one side only";

        var clauses = new List<string>();
        if (offBy is { } off)
            clauses.Add($"text sits {Format.Pixels(off)} px off");
        if (ink)
            clauses.Add(
                Shift(OfDistance(score.InkDeltaE), score.InkA, score.InkB) is { } change
                    ? $"{arm} text is {change}"
                    : "text colour differs"
            );
        if (shape)
            clauses.Add("letter shapes differ");
        if (background)
            clauses.Add(
                Shift(OfDistance(score.BackgroundDeltaE), score.BackgroundA, score.BackgroundB)
                    is { } change
                    ? $"background is {change}"
                    : "background differs"
            );
        return clauses.Count == 0 ? "Text differs" : Sentence(string.Join("; ", clauses));
    }

    public static string TextHeadline(
        TextResult score,
        bool off,
        bool background,
        bool ink,
        string arm
    )
    {
        if (score.InkMissing)
            return "Text is drawn on one side only";
        if (off)
            return "Text sits off";
        if (ink)
            return Shift(Strength.Visible, score.InkA, score.InkB) is { } change
                ? $"{arm} text is {change}"
                : "Text colour differs";
        if (background)
            return Shift(Strength.Visible, score.BackgroundA, score.BackgroundB) is { } change
                ? $"Background is {change}"
                : "Background differs";
        return "Letter shapes differ";
    }

    public static string ColourHeadline(Lab first, Lab second, string arm) =>
        Shift(Strength.Visible, first, second) is { } change
            ? $"{arm} is {change}"
            : $"{arm} draws it differently";

    public static string Colour(Strength strength, double area, Lab first, Lab second, string arm)
    {
        var over = area >= LargeArea ? " over a large area" : "";
        return Shift(strength, first, second) is { } change
            ? $"{arm} is {change}{over}"
            : $"{arm} draws it differently{over}";
    }

    public static Strength OfBox(float largest, string cause) =>
        largest < VisibleBox ? Strength.Faint
        : largest < StrongBox || cause.Length > 0 ? Strength.Visible
        : Strength.Strong;

    public static Strength OfColour(double worst, double area) =>
        worst < VisibleColour || area < SmallestArea ? Strength.Faint
        : worst >= StrongColour && area >= StrongArea ? Strength.Strong
        : Strength.Visible;

    public static Strength OfText(
        bool inkMissing,
        float offBy,
        bool background,
        double inkDeltaE,
        double blurSsim
    ) =>
        inkMissing || offBy >= VisibleBox ? Strength.Strong
        : background || offBy > 0 || inkDeltaE >= VisibleInk || blurSsim < VisibleShape
            ? Strength.Visible
        : Strength.Faint;

    public static Strength OfCells(int cells) =>
        cells < StrongCells ? Strength.Visible : Strength.Strong;

    static Strength OfDistance(double deltaE) =>
        deltaE < VisibleColour ? Strength.Faint
        : deltaE < StrongColour ? Strength.Visible
        : Strength.Strong;

    static string? Shift(Strength strength, Lab first, Lab second)
    {
        var adverb = strength switch
        {
            Strength.Faint => "slightly ",
            Strength.Strong => "much ",
            _ => "",
        };
        var lightness = second.L - first.L;
        var chroma = Chroma(second) - Chroma(first);
        if (MathF.Abs(lightness) >= SmallestShift && MathF.Abs(lightness) >= MathF.Abs(chroma))
            return adverb + (lightness > 0 ? "lighter" : "darker");
        if (MathF.Abs(chroma) >= SmallestShift)
            return adverb + (chroma > 0 ? "more saturated" : "less saturated");
        return first.DeltaE(second) >= SmallestShift ? "a different hue" : null;
    }

    static float Chroma(Lab colour) => MathF.Sqrt(colour.A * colour.A + colour.B * colour.B);

    static string Tint(string what, double deltaE, Lab first, Lab second)
    {
        var amount = deltaE.ToString("0.00", CultureInfo.InvariantCulture);
        return Shift(Strength.Visible, first, second) is { } change
            ? $"{what} {change}, ΔE {amount}"
            : $"{what} ΔE {amount}";
    }

    static string Quote(string text)
    {
        const int Longest = 24;
        var line = text.ReplaceLineEndings(" ");
        return $"\"{(line.Length > Longest ? line[..(Longest - 1)] + "…" : line)}\"";
    }

    static void Direction(List<string> parts, float value, string more, string less)
    {
        if (Format.Units(value) != "0")
            parts.Add($"{Format.Pixels(value)} px {(value > 0 ? more : less)}");
    }

    static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
