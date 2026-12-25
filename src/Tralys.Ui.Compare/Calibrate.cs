namespace Tralys.Ui.Compare;

/// <summary>Holds the comparer to a capture it can be sure of: the capture against itself must report nothing, and the
/// same capture with one known difference painted in must report that difference.</summary>
internal static class Calibrate
{
    enum Injection
    {
        Tint,
        FaintTint,
        Shift,
        Margin,
        Icon,
        Consume,
    }

    sealed record Target(string Path, Box Box);

    sealed class Tally
    {
        public int Applied;
        public int Flagged;
        public readonly Dictionary<DiffClass, int> Others = [];
        public readonly List<string> Missed = [];
    }

    const int MinimumTintPixels = 64;
    const float MinimumMargin = 4f;

    public static int Run(string dir)
    {
        var options = new RunOptions("A", "A", Tolerances.FromEmbeddedNoise());
        var tallies = Enum.GetValues<Injection>()
            .ToDictionary(static i => i, static _ => new Tally());
        var routes = Captures.Pair("calibration", dir, dir, null);
        var aaFindings = 0;
        var withPixels = 0;
        var results = new object();
        Parallel.ForEach(
            routes,
            route =>
            {
                if (route.LayoutA is not { } layoutPath)
                    return;
                var layout = LayoutFile.Read(layoutPath);
                var raw = route.ImageA is null ? null : Frame.Load(route.ImageA);
                var placed = raw is null ? null : PlacedFrame.Place(raw, layout);
                var clean = RouteCompare.Score(route, layout, layout, placed, placed, options);
                lock (results)
                {
                    aaFindings += clean.Findings.Count;
                    withPixels += placed is null ? 0 : 1;
                }

                foreach (var injection in Enum.GetValues<Injection>())
                {
                    var changed = LayoutFile.Read(layoutPath);
                    var frame = placed is null
                        ? null
                        : placed with
                        {
                            Frame = new Frame(
                                placed.Frame.Width,
                                placed.Frame.Height,
                                (byte[])placed.Frame.Rgb.Clone()
                            ),
                        };
                    var target = Inject(injection, changed, frame, options.Tolerances);
                    if (target is null)
                        continue;

                    var score = RouteCompare.Score(route, layout, changed, placed, frame, options);
                    var hit = score.Findings.Exists(finding =>
                        Counts(injection, finding.Class)
                        && (finding.BoxA ?? finding.BoxB) is { } box
                        && box.Intersects(target.Box)
                    );
                    lock (results)
                    {
                        var tally = tallies[injection];
                        tally.Applied++;
                        if (hit)
                            tally.Flagged++;
                        else
                            tally.Missed.Add(
                                $"{route.Route}: {target.Path}: {string.Join("; ", score.Findings.Select(static f => $"{f.Class} {f.Element}"))}"
                            );
                        foreach (var finding in score.Findings)
                            if (!Counts(injection, finding.Class))
                                tally.Others[finding.Class] =
                                    tally.Others.GetValueOrDefault(finding.Class) + 1;
                    }
                }
            }
        );

        Console.WriteLine(
            $"{routes.Count} routes, {withPixels} with pixels; the capture against itself: {aaFindings} findings"
        );
        var failed = aaFindings > 0;
        foreach (var (injection, tally) in tallies)
        {
            var others = string.Join(
                ", ",
                tally
                    .Others.OrderBy(static o => o.Key)
                    .Select(static o => $"{o.Key.Label()} {o.Value}")
            );
            Console.WriteLine(
                $"{injection, -9} flagged {tally.Flagged} of {tally.Applied} as {Expected(injection).Label()}{(others.Length > 0 ? $"; beside it: {others}" : "")}"
            );
            foreach (var missed in tally.Missed.Order(StringComparer.Ordinal).Take(10))
                Console.WriteLine($"  missed {missed}");

            var absentFromCapture =
                injection is Injection.Consume
                || (injection is Injection.Tint or Injection.FaintTint && withPixels == 0);
            failed |= tally.Missed.Count > 0 || (tally.Applied == 0 && !absentFromCapture);
        }

        return failed ? 1 : 0;
    }

    // A faint tint is reported whichever side of the driver bound its worst pixel lands.
    static bool Counts(Injection injection, DiffClass found) =>
        found == Expected(injection)
        || (injection is Injection.FaintTint && found is DiffClass.NonText);

    static DiffClass Expected(Injection injection) =>
        injection switch
        {
            Injection.Tint => DiffClass.NonText,
            Injection.FaintTint => DiffClass.AaOnly,
            Injection.Shift => DiffClass.Within1,
            Injection.Margin => DiffClass.Layout,
            Injection.Icon => DiffClass.Missing,
            Injection.Consume => DiffClass.Input,
            _ => throw new ArgumentOutOfRangeException(nameof(injection)),
        };

    /// <returns>The element changed, as it was; null when this route has nothing to change that way.</returns>
    static Target? Inject(
        Injection injection,
        CaptureLayout layout,
        PlacedFrame? placed,
        Tolerances tolerances
    ) =>
        injection switch
        {
            Injection.Tint => InjectTint(layout, placed, 2 * tolerances.DriverDeltaE),
            Injection.FaintTint => InjectTint(layout, placed, tolerances.DriverDeltaE / 2),
            Injection.Shift => InjectMove(layout, placed, static node => OneRight(node)),
            Injection.Margin => InjectMove(layout, placed, DropMargin),
            Injection.Icon => InjectMissing(layout, placed),
            Injection.Consume => InjectConsume(layout),
            _ => throw new ArgumentOutOfRangeException(nameof(injection)),
        };

    static Target? InjectTint(CaptureLayout layout, PlacedFrame? placed, double deltaE)
    {
        if (placed is null)
            return null;

        var frame = placed.Frame;
        var text = new bool[frame.Width * frame.Height];
        foreach (var node in layout.Root.Drawn().Where(static n => n.IsText))
            Fill(text, frame, placed.ToPixels(node.Visible), PixelScore.MaskMargin);

        var tints = new List<(int X, int Y, (byte R, byte G, byte B) Tint)>();
        foreach (var node in layout.Root.Drawn().OrderByDescending(Depth))
        {
            if (node.IsText || node.Parent is null)
                continue;

            var (left, top, right, bottom) = Clipped(placed.ToPixels(node.Visible), frame);
            // Near black a faint tint rounds back to the colour it left, which no comparer can flag.
            tints.Clear();
            for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (
                    !text[y * frame.Width + x]
                    && Tinted(frame, x, y, (float)deltaE) is var tint
                    && tint != Pixel(frame, x, y)
                )
                    tints.Add((x, y, tint));
            if (tints.Count < MinimumTintPixels)
                continue;

            foreach (var (x, y, tint) in tints)
                Write(frame, x, y, tint);
            return new Target(node.Path, node.Visible);
        }
        return null;
    }

    static readonly (float L, float A, float B)[] TintWays =
    [
        (0, 1, 0),
        (0, -1, 0),
        (0, 0, 1),
        (0, 0, -1),
        (-1, 0, 0),
        (1, 0, 0),
    ];

    // sRGB's edges clip some ways short of the distance, so the first that reaches it wins, else the farthest.
    static (byte R, byte G, byte B) Tinted(Frame frame, int x, int y, float deltaE)
    {
        var from = OkLab.At(frame.Rgb, y * frame.Width + x);
        var (best, reach) = (Pixel(frame, x, y), 0f);
        foreach (var (l, a, b) in TintWays)
        {
            var to = OkLab.ToRgb(
                new Lab(from.L + l * deltaE, from.A + a * deltaE, from.B + b * deltaE)
            );
            var moved = from.DeltaE(OkLab.From(to.R, to.G, to.B));
            if (moved > reach)
                (best, reach) = (to, moved);
            if (moved >= deltaE)
                break;
        }
        return best;
    }

    static int Depth(Node node)
    {
        var depth = 0;
        for (var up = node.Parent; up is not null; up = up.Parent)
            depth++;
        return depth;
    }

    static (float Dx, float Dy)? OneRight(Node node) => (1f, 0f);

    static (float Dx, float Dy)? DropMargin(Node node)
    {
        if (node.Parent is not { } owner)
            return null;
        var parent = owner.Box;
        var (offsetX, offsetY) = (node.Box.X - parent.X, node.Box.Y - parent.Y);
        if (offsetX >= MinimumMargin)
            return (-offsetX, 0f);
        return offsetY >= MinimumMargin ? (0f, -offsetY) : null;
    }

    static Target? InjectMove(
        CaptureLayout layout,
        PlacedFrame? placed,
        Func<Node, (float Dx, float Dy)?> move
    )
    {
        foreach (var node in layout.Root.Drawn())
        {
            if (node.Parent is null || Kinds.IsStructural(node.Type))
                continue;
            if (move(node) is not { } by)
                continue;
            if (
                placed is not null
                && !MovePixels(placed, placed.ToPixels(node.Visible), by.Dx, by.Dy)
            )
                continue;

            var target = new Target(node.Path, node.Box);
            foreach (var moved in node.Self())
                moved.Move(by.Dx, by.Dy);
            return target;
        }
        return null;
    }

    static bool MovePixels(PlacedFrame placed, Box box, float unitsX, float unitsY)
    {
        var frame = placed.Frame;
        var (dx, dy) = (
            (int)MathF.Round(unitsX * placed.Scale),
            (int)MathF.Round(unitsY * placed.Scale)
        );
        var (left, top, right, bottom) = Clipped(box, frame);
        var (w, h) = (right - left, bottom - top);
        if (w <= 0 || h <= 0)
            return false;

        var behind = Pixel(frame, Math.Max(0, left - 1), Math.Max(0, top - 1));
        if (!Draws(frame, (left, top, right, bottom), behind))
            return false;
        var cut = frame.Cut(left, top, w, h);
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
            Write(frame, x, y, behind);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var (toX, toY) = (left + x + dx, top + y + dy);
            if (toX < 0 || toY < 0 || toX >= frame.Width || toY >= frame.Height)
                continue;
            Write(frame, toX, toY, Pixel(cut, x, y));
        }
        return true;
    }

    // An icon draws as the text of its glyph, under the Icon component's step.
    static bool InIcon(Node node) =>
        node.IsText
        && node.Path.Split('/')[..^1].Any(static step => step.Split('[', '#')[0] == "Icon");

    static Target? InjectMissing(CaptureLayout layout, PlacedFrame? placed)
    {
        foreach (var node in layout.Root.Drawn())
        {
            if (!InIcon(node) || node.Parent is not { } parent)
                continue;

            if (placed is not null)
            {
                var frame = placed.Frame;
                var (left, top, right, bottom) = Clipped(placed.ToPixels(node.Visible), frame);
                if (right <= left || bottom <= top)
                    continue;

                var behind = Pixel(frame, left, top);
                if (!Draws(frame, (left, top, right, bottom), behind))
                    continue;
                for (var y = top; y < bottom; y++)
                for (var x = left; x < right; x++)
                    Write(frame, x, y, behind);
            }

            parent.Children.Remove(node);
            return new Target(node.Path, node.Box);
        }
        return null;
    }

    static Target? InjectConsume(CaptureLayout layout)
    {
        if (layout.Consume is not { Length: > 0 } rows)
            return null;

        var node = layout.Root.Drawn().FirstOrDefault(static n => n.Parent is not null);
        if (node is null)
            return null;

        var y = Math.Clamp(
            (int)((node.Visible.Y + node.Visible.Height / 2) * rows.Length / layout.ViewHeight),
            0,
            rows.Length - 1
        );
        var row = rows[y].ToCharArray();
        var x = Math.Clamp(
            (int)((node.Visible.X + node.Visible.Width / 2) * row.Length / layout.ViewWidth),
            0,
            row.Length - 1
        );
        row[x] = row[x] == '1' ? '0' : '1';
        rows[y] = new string(row);
        return new Target(node.Path, node.Box);
    }

    static (int Left, int Top, int Right, int Bottom) Clipped(Box box, Frame frame) =>
        (
            Math.Clamp((int)MathF.Round(box.X), 0, frame.Width),
            Math.Clamp((int)MathF.Round(box.Y), 0, frame.Height),
            Math.Clamp((int)MathF.Round(box.Right), 0, frame.Width),
            Math.Clamp((int)MathF.Round(box.Bottom), 0, frame.Height)
        );

    static void Fill(bool[] mask, Frame frame, Box box, int margin)
    {
        var left = Math.Max(0, (int)MathF.Floor(box.X) - margin);
        var top = Math.Max(0, (int)MathF.Floor(box.Y) - margin);
        var right = Math.Min(frame.Width, (int)MathF.Ceiling(box.Right) + margin);
        var bottom = Math.Min(frame.Height, (int)MathF.Ceiling(box.Bottom) + margin);
        if (right <= left)
            return;

        for (var y = top; y < bottom; y++)
            Array.Fill(mask, true, y * frame.Width + left, right - left);
    }

    static bool Draws(
        Frame frame,
        (int Left, int Top, int Right, int Bottom) box,
        (byte R, byte G, byte B) behind
    )
    {
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
            if (Pixel(frame, x, y) != behind)
                return true;
        return false;
    }

    static (byte R, byte G, byte B) Pixel(Frame frame, int x, int y)
    {
        var at = (y * frame.Width + x) * 3;
        return (frame.Rgb[at], frame.Rgb[at + 1], frame.Rgb[at + 2]);
    }

    static void Write(Frame frame, int x, int y, (byte R, byte G, byte B) colour)
    {
        var at = (y * frame.Width + x) * 3;
        (frame.Rgb[at], frame.Rgb[at + 1], frame.Rgb[at + 2]) = colour;
    }
}
