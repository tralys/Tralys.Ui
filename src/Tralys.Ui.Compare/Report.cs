using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Tralys.Ui.Compare;

/// <summary>A difference found on one route of one form, and whether an accepted entry covers it.</summary>
internal readonly record struct Judgement(
    string Form,
    string Route,
    Finding Finding,
    FindingState State
);

/// <summary>Compares every route, writes the report beside its images, and prints what it found.</summary>
internal static class Report
{
    public const int WorklistCap = 60;

    const string KnownFileName = "ui-known-differences.json";

    sealed record Instance(RouteResult Route, int RouteIndex, Finding Finding);

    readonly record struct Judged(Finding Finding, int RouteIndex, string Fingerprint);

    public static int Run(
        string output,
        List<RoutePair> routes,
        RunOptions options,
        string? knownPath,
        bool all
    )
    {
        Directory.CreateDirectory(Path.Combine(output, "img"));
        Directory.CreateDirectory(Path.Combine(output, "boxes"));
        knownPath = Path.GetFullPath(knownPath ?? Path.Combine(output, "..", KnownFileName));
        var known = KnownDifferences.Load(knownPath);

        var results = new ConcurrentBag<(int Index, RouteResult Result)>();
        Parallel.For(
            0,
            routes.Count,
            i =>
            {
                var result = RouteCompare.Run(routes[i], options);
                WriteRouteFiles(output, i, result);
                results.Add((i, result));
            }
        );

        List<RouteResult> ordered =
        [
            .. results.OrderBy(static r => r.Index).Select(static r => r.Result),
        ];
        var instances = Instances(ordered);
        var judged = instances
            .Select(instance =>
            {
                var route = $"{instance.Route.Pair.Form}/{instance.Route.Pair.Route}";
                var fingerprint = instance.Finding.Fingerprint(route);
                var (state, reason) = known.Judge(
                    route,
                    instance.Finding.Class.Key(),
                    instance.Finding.Element,
                    instance.Finding.Aspect.Key(),
                    instance.Finding.Arm,
                    fingerprint
                );
                return (
                    Instance: instance,
                    Route: route,
                    Fingerprint: fingerprint,
                    State: state,
                    Reason: reason
                );
            })
            .ToList();

        var open = judged.Count(static j => j.State is not FindingState.Accepted);
        var blocking = judged.Count(static j =>
            j.State is not FindingState.Accepted && !j.Instance.Finding.Class.StartsCollapsed()
        );

        Summarize(ordered, known);
        var (worklist, totals) = Worklist(
            judged.ConvertAll(static j => new Judgement(
                j.Instance.Route.Pair.Form,
                j.Route,
                j.Instance.Finding,
                j.State
            )),
            [.. ordered.Select(static r => r.Pair.Form).Distinct(StringComparer.Ordinal)],
            all ? int.MaxValue : WorklistCap
        );
        foreach (var line in worklist.Concat(totals))
            Console.WriteLine(line);

        var causes = Causes.Fold(judged.ConvertAll(static j => j.Instance.Finding));
        File.WriteAllText(
            Path.Combine(output, "data.js"),
            "const uiCompare = "
                + DataJson(
                    ordered,
                    judged.ConvertAll(static j => new Judged(
                        j.Instance.Finding,
                        j.Instance.RouteIndex,
                        j.Fingerprint
                    )),
                    causes,
                    known,
                    options,
                    knownPath
                )
                + ";\n"
        );
        File.WriteAllText(Path.Combine(output, "index.html"), Html(options));
        File.WriteAllText(
            Path.Combine(output, "summary.json"),
            JsonSerializer.Serialize(
                new Dictionary<string, int>
                {
                    ["routes"] = ordered.Count,
                    ["findings"] = judged.Count,
                    ["open"] = open,
                    ["blocking"] = blocking,
                },
                SummaryJson.Default.DictionaryStringInt32
            )
        );

        Console.WriteLine(Path.GetFullPath(Path.Combine(output, "index.html")));
        return blocking == 0 ? 0 : 1;
    }

    static List<Instance> Instances(List<RouteResult> routes)
    {
        var all = new List<Instance>();
        for (var i = 0; i < routes.Count; i++)
        {
            var route = routes[i];
            foreach (var finding in route.Findings)
                all.Add(new Instance(route, i, finding));
        }

        all.Sort(
            static (x, y) =>
                x.Finding.Class != y.Finding.Class
                    ? x.Finding.Class.CompareTo(y.Finding.Class)
                    : y.Finding.Magnitude.CompareTo(x.Finding.Magnitude)
        );
        return all;
    }

    static void WriteRouteFiles(string output, int index, RouteResult result)
    {
        if (result.Findings.Count == 0)
            return;

        if (result.Frames is { } frames)
        {
            frames.A?.SavePng(ImagePath(output, index, "a"));
            frames.B?.SavePng(ImagePath(output, index, "b"));
            if (frames.Heat is { } heat)
                new Frame(frames.Width, frames.Height, heat).SavePng(
                    ImagePath(output, index, "heat")
                );
        }

        if (result.LayoutA is { } a && result.LayoutB is { } b)
            File.WriteAllText(
                Path.Combine(output, "boxes", $"{index}.js"),
                new StringBuilder("uiCompareBoxes(")
                    .Append(index)
                    .Append(',')
                    .Append(BoxesJson(a))
                    .Append(',')
                    .Append(BoxesJson(b))
                    .Append(");\n")
                    .ToString()
            );
    }

    static string ImagePath(string output, int index, string kind) =>
        Path.Combine(output, "img", $"{index}.{kind}.png");

    static string BoxesJson(CaptureLayout layout)
    {
        var json = new StringBuilder("[");
        foreach (var node in layout.Root.Drawn())
        {
            if (json.Length > 1)
                json.Append(',');
            json.Append('[');
            AppendBox(json, node.Visible)
                .Append(',')
                .Append(JsonSerializer.Serialize(node.Path, SummaryJson.Default.String));
            if (node.Box != node.Visible)
                AppendBox(json.Append(','), node.Box);
            json.Append(']');
        }
        return json.Append(']').ToString();
    }

    static StringBuilder AppendBox(StringBuilder json, Box box) =>
        json.Append(Format.Units(box.X))
            .Append(',')
            .Append(Format.Units(box.Y))
            .Append(',')
            .Append(Format.Units(box.Width))
            .Append(',')
            .Append(Format.Units(box.Height));

    /// <summary>One line per open blocking cause, most severe first and at most <paramref name="cap"/> of them, and
    /// one per class and form with its open count, the folded classes counted there alone.</summary>
    public static (List<string> Causes, List<string> Totals) Worklist(
        List<Judgement> judged,
        IReadOnlyList<string> forms,
        int cap
    )
    {
        var blocking = judged.FindAll(static j =>
            j.State is not FindingState.Accepted && !j.Finding.Class.StartsCollapsed()
        );
        var causes = Causes
            .Fold(blocking.ConvertAll(static j => j.Finding))
            .OrderByDescending(static c => c.Strength)
            .ThenBy(static c => c.Class)
            .ThenByDescending(static c => c.Members.Count)
            .ToList();

        var lines = new List<string>();
        foreach (var cause in causes.Take(cap))
        {
            var lead = blocking[
                cause.Members.MaxBy(m =>
                    (blocking[m].Finding.Strength, blocking[m].Finding.Magnitude)
                )
            ];
            var others =
                cause
                    .Members.Select(m => blocking[m].Route)
                    .Distinct(StringComparer.Ordinal)
                    .Count() - 1;
            var spread = others == 0 ? "" : $" +{Plural(others, "route")}";
            lines.Add(
                $"{cause.Class.Key()} {lead.Route}{spread} {Causes.Node(lead.Finding)} — {lead.Finding.Brief}"
            );
        }
        if (causes.Count > cap)
            lines.Add($"… {causes.Count - cap} more, --all lists them");

        var totals = new List<string>();
        foreach (var form in forms)
        foreach (var diffClass in Enum.GetValues<DiffClass>())
        {
            var inClass = judged.FindAll(j => j.Form == form && j.Finding.Class == diffClass);
            var accepted = inClass.Count(static j => j.State is FindingState.Accepted);
            var reopened = inClass.Count(static j => j.State is FindingState.Reopened);
            var line = new StringBuilder(
                $"{form} {diffClass.Key(), -8} {inClass.Count - accepted, 5} open"
            );
            if (diffClass.StartsCollapsed())
                line.Append(", folded");
            else
                line.Append(" in ")
                    .Append(
                        Plural(
                            causes.Count(c =>
                                c.Class == diffClass
                                && c.Members.Exists(m => blocking[m].Form == form)
                            ),
                            "cause"
                        )
                    );
            if (accepted > 0)
                line.Append($", {accepted} accepted");
            if (reopened > 0)
                line.Append($", {reopened} reopened");
            totals.Add(line.ToString());
        }
        return (lines, totals);
    }

    static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    static void Summarize(List<RouteResult> routes, KnownDifferences known)
    {
        int drawn = routes.Sum(static r => r.DrawnA + r.DrawnB),
            matched = 0;
        foreach (var route in routes)
            matched += (int)Math.Round(route.ViewSpaceMatch * (route.DrawnA + route.DrawnB));

        var scored = routes.Count(static r => r.LayoutA is not null && r.LayoutB is not null);
        Console.WriteLine(
            $"view-space: {(drawn == 0 ? 100 : 100.0 * matched / drawn):0.0}% of {drawn} drawn boxes have a box within {Tolerances.LayoutLimit:0} in the other arm, text a text's"
        );
        Console.WriteLine(
            $"routes: {routes.Count}, compared {scored}, pixels scored {routes.Count(static r => r.PixelsScored)}, input scored {routes.Count(static r => r.InputScored)}"
        );
        foreach (var stale in known.Unmatched())
            Console.WriteLine(
                $"accepted but not found: {stale.Route} {stale.Class} {stale.Element} {stale.Aspect}"
            );
        var noted = routes.Where(static r => r.Note is not null).ToList();
        foreach (var group in noted.GroupBy(static r => r.Note))
            Console.WriteLine(
                $"note: {group.Key}: {group.Count()} routes, such as {group.First().Pair.Route}"
            );
    }

    static string DataJson(
        List<RouteResult> routes,
        List<Judged> judged,
        List<Cause> causes,
        KnownDifferences known,
        RunOptions options,
        string knownPath
    )
    {
        var paths = new Dictionary<string, int>(StringComparer.Ordinal);
        int Intern(string path)
        {
            if (!paths.TryGetValue(path, out var id))
                paths[path] = id = paths.Count;
            return id;
        }

        var positions = new Dictionary<int, int>();
        for (var i = 0; i < routes.Count; i++)
            if (routes[i].Findings.Count > 0)
                positions[i] = positions.Count;

        var causeOf = new int[judged.Count];
        for (var c = 0; c < causes.Count; c++)
            foreach (var member in causes[c].Members)
                causeOf[member] = c;

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            var now = DateTime.Now;
            writer.WriteString(
                "runId",
                now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
            );
            writer.WriteString(
                "stamp",
                now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            );
            writer.WriteString("armA", options.ArmA);
            writer.WriteString("armB", options.ArmB);
            writer.WriteString("knownPath", knownPath);
            writer.WriteNumber("routeCount", routes.Count);
            writer.WriteNumber("viewSpace", Math.Round(ViewSpaceMatch(routes), 4));
            writer.WriteNumber("layoutLimit", Tolerances.LayoutLimit);
            writer.WriteNumber("heatFull", RouteCompare.HeatFull);

            writer.WriteStartArray("forms");
            foreach (
                var form in routes.Select(static r => r.Pair.Form).Distinct(StringComparer.Ordinal)
            )
                writer.WriteStringValue(form);
            writer.WriteEndArray();

            writer.WriteStartArray("known");
            foreach (var entry in known.Entries)
            {
                writer.WriteStartObject();
                writer.WriteString("route", entry.Route);
                writer.WriteString("class", entry.Class);
                writer.WriteString("element", entry.Element);
                writer.WriteString("aspect", entry.Aspect);
                if (entry.Arm is not null)
                    writer.WriteString("arm", entry.Arm);
                writer.WriteString("fingerprint", entry.Fingerprint);
                writer.WriteString("reason", entry.Reason);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("routes");
            foreach (var (index, _) in positions.OrderBy(static p => p.Value))
                WriteRoute(writer, routes[index], index);
            writer.WriteEndArray();

            writer.WriteStartArray("causes");
            foreach (var cause in causes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", cause.Id);
                writer.WriteString("class", cause.Class.Key());
                writer.WriteBoolean("noise", cause.Class.StartsCollapsed());
                writer.WriteString("strength", cause.Strength.ToString().ToLowerInvariant());
                writer.WriteString("subject", cause.Subject);
                writer.WriteString("what", cause.What);
                if (cause.Why.Length > 0)
                    writer.WriteString("why", cause.Why);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("findings");
            for (var i = 0; i < judged.Count; i++)
            {
                var (finding, index, fingerprint) = judged[i];
                writer.WriteStartObject();
                writer.WriteNumber("route", positions[index]);
                writer.WriteNumber("cause", causeOf[i]);
                writer.WriteNumber("element", Intern(finding.Element));
                writer.WriteString("aspect", finding.Aspect.Key());
                writer.WriteString("type", finding.ElementType);
                if (finding.PathA is not null)
                    writer.WriteNumber("pathA", Intern(finding.PathA));
                if (finding.PathB is not null)
                    writer.WriteNumber("pathB", Intern(finding.PathB));
                if (finding.Arm is not null)
                    writer.WriteString("arm", finding.Arm);
                writer.WriteString("summary", finding.Summary);
                writer.WriteString("strength", finding.Strength.ToString().ToLowerInvariant());
                writer.WriteNumber("magnitude", Math.Min(finding.Magnitude, 1e12));
                if (finding.Followers > 0)
                    writer.WriteNumber("followers", finding.Followers);
                WriteBox(writer, "boxA", finding.BoxA);
                WriteBox(writer, "boxB", finding.BoxB);
                if (finding.ColourA is { } colourA && finding.ColourB is { } colourB)
                {
                    writer.WriteString("colourA", OkLab.Hex(colourA));
                    writer.WriteString("colourB", OkLab.Hex(colourB));
                }
                if (finding.Cells is { } cells)
                {
                    writer.WriteStartArray("cells");
                    foreach (var (x, y, secondTakes) in cells)
                    {
                        writer.WriteNumberValue(x);
                        writer.WriteNumberValue(y);
                        writer.WriteNumberValue(secondTakes ? 1 : 0);
                    }
                    writer.WriteEndArray();
                }
                writer.WriteStartObject("scores");
                foreach (var (name, value) in finding.Scores)
                    writer.WriteNumber(name, Math.Round(value, 5));
                writer.WriteEndObject();
                writer.WriteString("fingerprint", fingerprint);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("paths");
            foreach (var path in paths.Keys)
                writer.WriteStringValue(path);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    static void WriteRoute(Utf8JsonWriter writer, RouteResult route, int index)
    {
        var frames = route.Frames;
        writer.WriteStartObject();
        writer.WriteNumber("index", index);
        writer.WriteString("name", $"{route.Pair.Form}/{route.Pair.Route}");
        writer.WriteString("form", route.Pair.Form);
        writer.WriteString("route", route.Pair.Route);
        writer.WriteNumber("viewSpace", Math.Round(route.ViewSpaceMatch, 4));
        writer.WriteBoolean("hasA", frames?.A is not null);
        writer.WriteBoolean("hasB", frames?.B is not null);
        writer.WriteBoolean("hasHeat", frames?.Heat is not null);
        writer.WriteBoolean("hasBoxes", route.LayoutA is not null && route.LayoutB is not null);
        if (route.Note is not null)
            writer.WriteString("note", route.Note);
        var scale = frames?.Scale ?? route.LayoutA?.Scale ?? 1;
        writer.WriteNumber(
            "w",
            frames?.Width ?? (int)MathF.Round((route.LayoutA?.ViewWidth ?? 320) * scale)
        );
        writer.WriteNumber(
            "h",
            frames?.Height ?? (int)MathF.Round((route.LayoutA?.ViewHeight ?? 180) * scale)
        );
        writer.WriteNumber("scale", scale);
        writer.WriteNumber("ax", frames?.OffsetAx ?? 0);
        writer.WriteNumber("ay", frames?.OffsetAy ?? 0);
        writer.WriteNumber("bx", frames?.OffsetBx ?? 0);
        writer.WriteNumber("by", frames?.OffsetBy ?? 0);
        if (route.LayoutA is { Consume: { Length: > 0 } rows } layout)
        {
            writer.WriteNumber("viewW", layout.ViewWidth);
            writer.WriteNumber("viewH", layout.ViewHeight);
            writer.WriteNumber("gridW", rows[0].Length);
            writer.WriteNumber("gridH", rows.Length);
        }
        writer.WriteEndObject();
    }

    static void WriteBox(Utf8JsonWriter writer, string name, Box? box)
    {
        if (box is not { } b)
            return;
        writer.WriteStartArray(name);
        writer.WriteNumberValue(b.X);
        writer.WriteNumberValue(b.Y);
        writer.WriteNumberValue(b.Width);
        writer.WriteNumberValue(b.Height);
        writer.WriteEndArray();
    }

    static double ViewSpaceMatch(List<RouteResult> routes)
    {
        int drawn = routes.Sum(static r => r.DrawnA + r.DrawnB);
        return drawn == 0
            ? 1
            : routes.Sum(static r => r.ViewSpaceMatch * (r.DrawnA + r.DrawnB)) / drawn;
    }

    static string Html(RunOptions options) =>
        Resource("ReportPage.html")
            .Replace(
                "{{title}}",
                $"ui-compare: {WebUtility.HtmlEncode(options.ArmA)} against {WebUtility.HtmlEncode(options.ArmB)}",
                StringComparison.Ordinal
            )
            .Replace("{{css}}", Resource("ReportPage.css"), StringComparison.Ordinal)
            .Replace("{{js}}", Resource("ReportPage.js"), StringComparison.Ordinal);

    static string Resource(string name)
    {
        using var stream =
            Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, int>))]
[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
internal sealed partial class SummaryJson : System.Text.Json.Serialization.JsonSerializerContext;
