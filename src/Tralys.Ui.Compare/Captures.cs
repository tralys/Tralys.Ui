namespace Tralys.Ui.Compare;

/// <summary>Finds what two capture directories hold and lines their routes up.</summary>
internal static class Captures
{
    public const string LayoutExtension = LayoutDump.FileExtension;

    public static List<RoutePair> Pair(string form, string dirA, string dirB, string? filter)
    {
        var inA = Index(dirA);
        var inB = Index(dirB);
        var byFileName = inB.Keys.ToLookup(static key => key.File, StringComparer.Ordinal);
        var taken = new HashSet<(string Relative, string File)>();
        var pairs = new List<RoutePair>();
        foreach (var (key, stem) in inA.OrderBy(static p => p.Key.Relative, StringComparer.Ordinal))
        {
            var other = Counterpart(key, inB, byFileName);
            if (other is { } found)
                taken.Add(found);
            pairs.Add(Build(form, key.Relative, stem, other is { } hit ? inB[hit] : null));
        }

        foreach (var (key, stem) in inB.OrderBy(static p => p.Key.Relative, StringComparer.Ordinal))
            if (!taken.Contains(key))
                pairs.Add(Build(form, key.Relative, null, stem));

        return filter is null ? pairs : [.. pairs.Where(pair => Passes(pair.Route, filter))];
    }

    static (string Relative, string File)? Counterpart(
        (string Relative, string File) key,
        Dictionary<(string Relative, string File), string> inB,
        ILookup<string, (string Relative, string File)> byFileName
    )
    {
        if (inB.ContainsKey(key))
            return key;

        foreach (var hit in byFileName[key.File])
            return hit;
        return null;
    }

    static Dictionary<(string Relative, string File), string> Index(string dir)
    {
        var index = new Dictionary<(string, string), string>();
        foreach (
            var file in Directory.EnumerateFiles(
                dir,
                "*" + LayoutExtension,
                SearchOption.AllDirectories
            )
        )
        {
            var stem = file[..^LayoutExtension.Length];
            var relative = Path.GetRelativePath(dir, stem).Replace('\\', '/');
            index[(relative, Path.GetFileName(stem))] = stem;
        }
        return index;
    }

    static RoutePair Build(string form, string route, string? stemA, string? stemB) =>
        new(
            form,
            route,
            Window(route),
            stemA is null ? null : stemA + LayoutExtension,
            stemB is null ? null : stemB + LayoutExtension,
            Image(stemA),
            Image(stemB)
        );

    public static string? Image(string? stem)
    {
        if (stem is null)
            return null;
        foreach (var extension in (ReadOnlySpan<string>)[".png", ".tga"])
            if (File.Exists(stem + extension))
                return stem + extension;
        return null;
    }

    static string Window(string route)
    {
        var slash = route.IndexOf('/');
        if (slash >= 0)
            return route[..slash];
        var underscore = route.IndexOf('_');
        return underscore >= 0 ? route[..underscore] : route;
    }

    // As a capture's own filter reads it: commas between prefixes, and a route's segments under _ or /.
    static bool Passes(string route, string filter)
    {
        var flat = route.Replace('/', '_');
        var leaf = route[(route.LastIndexOf('/') + 1)..];
        foreach (var term in filter.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var prefix = term.Trim().TrimEnd('*').TrimEnd('/').Replace('/', '_');
            if (
                flat.StartsWith(prefix, StringComparison.Ordinal)
                || leaf.StartsWith(prefix, StringComparison.Ordinal)
            )
                return true;
        }
        return false;
    }
}
