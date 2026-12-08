using System.Reflection;
using System.Text.Json;

namespace Tralys.Ui.Compare;

/// <summary>The worst difference repeat captures of one stack showed, as the determinism check wrote it.</summary>
internal sealed record MeasuredNoise(
    double DeltaE,
    double Ssim,
    double InkDeltaE,
    double BlurSsim,
    int ConsumeCells,
    double LayoutUnits
)
{
    public static readonly MeasuredNoise None = new(0, 1, 0, 1, 0, 0);

    public MeasuredNoise Worst(MeasuredNoise other) =>
        new(
            Math.Max(DeltaE, other.DeltaE),
            Math.Min(Ssim, other.Ssim),
            Math.Max(InkDeltaE, other.InkDeltaE),
            Math.Min(BlurSsim, other.BlurSsim),
            Math.Max(ConsumeCells, other.ConsumeCells),
            Math.Max(LayoutUnits, other.LayoutUnits)
        );
}

/// <summary>What the comparer holds a difference to: twice the worst noise measured, so A against A reports nothing and
/// no number here is chosen by hand. Past <paramref name="DeltaE"/> and its like a difference is reported at all; past
/// <paramref name="DriverDeltaE"/> and its like it is more than one stack on two drivers ever differs by.</summary>
internal sealed record Tolerances(
    double DeltaE,
    double Ssim,
    double InkDeltaE,
    double BlurSsim,
    int ConsumeCells,
    double LayoutUnits,
    double DriverDeltaE,
    double DriverSsim,
    double DriverInkDeltaE,
    double DriverBlurSsim
)
{
    /// <summary>Within this a box delta sits with the anti-aliasing; past it a delta is a layout difference.</summary>
    public const float LayoutLimit = 1f;

    /// <summary>Boxes are written rounded to 0.01, so two rounded values this close were the same value.</summary>
    public const float LayoutPrecision = 0.02f;

    /// <summary>The smallest OkLab difference an eye tells apart. Two stacks rasterising the same edge disagree on its
    /// coverage by less than this on average, which no repeat capture of one stack measures, so a difference this faint
    /// lying mostly on edges sits with the anti-aliasing.</summary>
    public const double JustNoticeableDeltaE = 0.02;

    public static readonly Tolerances Zero = From(MeasuredNoise.None, MeasuredNoise.None);

    public static Tolerances From(MeasuredNoise repeat, MeasuredNoise driver) =>
        new(
            2 * repeat.DeltaE,
            1 - 2 * (1 - repeat.Ssim),
            2 * repeat.InkDeltaE,
            1 - 2 * (1 - repeat.BlurSsim),
            2 * repeat.ConsumeCells,
            2 * repeat.LayoutUnits,
            2 * driver.DeltaE,
            1 - 2 * (1 - driver.Ssim),
            2 * driver.InkDeltaE,
            1 - 2 * (1 - driver.BlurSsim)
        );

    public static Tolerances FromEmbeddedNoise()
    {
        using var embedded = EmbeddedNoise();
        return From(
            Worst(embedded.RootElement.GetProperty("repeat")),
            Worst(embedded.RootElement.GetProperty("driver"))
        );
    }

    /// <summary>The tolerances a noise file measured, written by <c>noise --write</c>, for a host whose captures carry
    /// noise the embedded measures don't. A scope the file has not measured keeps the embedded measure.</summary>
    public static Tolerances FromNoise(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        using var embedded = EmbeddedNoise();
        return From(
            Worst(document.RootElement, embedded.RootElement, "repeat"),
            Worst(document.RootElement, embedded.RootElement, "driver")
        );
    }

    static JsonDocument EmbeddedNoise()
    {
        using var stream =
            Assembly.GetExecutingAssembly().GetManifestResourceStream("noise.json")
            ?? throw new InvalidOperationException("noise.json is not embedded");
        return JsonDocument.Parse(stream);
    }

    static MeasuredNoise Worst(JsonElement root, JsonElement embedded, string scope) =>
        Worst(
            root.TryGetProperty(scope, out var measured) ? measured : embedded.GetProperty(scope)
        );

    static MeasuredNoise Worst(JsonElement scope)
    {
        var worst = scope.GetProperty("worst");
        return new MeasuredNoise(
            worst.GetProperty("deltaE").GetDouble(),
            worst.GetProperty("ssim").GetDouble(),
            worst.GetProperty("inkDeltaE").GetDouble(),
            worst.GetProperty("blurSsim").GetDouble(),
            worst.GetProperty("consumeCells").GetInt32(),
            worst.GetProperty("layoutUnits").GetDouble()
        );
    }
}
