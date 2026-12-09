using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Generators.Theming;

readonly record struct TokenFile(string Path, string Content);

// Read off the compilation, so the token compiler and the runtime never disagree on a vocabulary.
readonly record struct VocabularyEnum(string Name, EquatableArray<string> Members);

sealed class TokenSet(string resolver, Dictionary<string, string> sources)
{
    public string Resolver { get; } = resolver;

    public Dictionary<string, string> Sources { get; } = sources;
}

readonly record struct Argb(byte A, byte R, byte G, byte B)
{
    public static Argb From(uint rgb, double alpha) =>
        new((byte)Math.Round(alpha * 255), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    // Opaque whatever this colour's alpha: a state layer composes over an opaque fill.
    public Argb Under(Argb above)
    {
        var a = above.A / 255f;
        return new Argb(255, Blend(R, above.R, a), Blend(G, above.G, a), Blend(B, above.B, a));
    }

    static byte Blend(byte below, byte above, float a)
    {
        float blended = below + (above - below) * a;
        return (byte)Math.Round((double)blended);
    }
}

readonly record struct PaletteEntry(
    string Group,
    string Variant,
    string State,
    Argb Background,
    Argb Foreground,
    Argb Border
);

sealed class DensityData(string member)
{
    public string Member { get; } = member;

    public double Spacing { get; set; }

    public List<(string Size, List<(string Leaf, double Value)> Leaves)> Sizes { get; } = [];

    public List<(string Variant, double Size)> FontSizes { get; } = [];

    public List<(string Token, double Radius)> Radii { get; } = [];

    public List<(string Token, double Size)> Grips { get; } = [];
}

sealed class ThemeData(string context, string member)
{
    public string Context { get; } = context;

    public string Member { get; } = member;

    public List<(string Token, Argb Color)> Colors { get; } = [];

    public List<(string Token, Argb Color)> ComponentColors { get; } = [];

    public List<PaletteEntry> Palettes { get; } = [];

    public List<PaletteEntry> Fields { get; } = [];

    public List<(string Token, string Family)> Fonts { get; } = [];

    public List<(string Token, int Weight)> Weights { get; } = [];

    public List<DensityData> Densities { get; } = [];

    public List<(string Token, double Seconds)> Durations { get; } = [];

    public List<(string Token, double[] Curve)> Easings { get; } = [];
}

sealed class GradientData(double angle, List<(double Position, Argb Color)> stops)
{
    public double Angle { get; } = angle;

    public List<(double Position, Argb Color)> Stops { get; } = stops;
}

/// <summary>A group of the app's own tokens: its enum's members in order, and each theme's value of each, a colour or
/// a gradient; an invariant group's values are the same in every theme.</summary>
sealed class GroupData(string path, string type, bool invariant, TokenKind kind)
{
    public string Path { get; } = path;

    public string Type { get; } = type;

    public bool Invariant { get; } = invariant;

    public TokenKind Kind { get; } = kind;

    public List<(string Member, string? Description)> Members { get; } = [];

    public Dictionary<string, Argb[]> Colors { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, GradientData[]> Gradients { get; } = new(StringComparer.Ordinal);
}

sealed class TokenLayer(string label, TokenResolver resolver, Dictionary<string, string> sources)
{
    public string Label { get; } = label;

    public TokenResolver Resolver { get; } = resolver;

    public Dictionary<string, string> Sources { get; } = sources;

    public Dictionary<string, TokenDocument> Parsed { get; } = new(StringComparer.Ordinal);

    public string? Context(string modifier, string context) =>
        Resolver.Modifiers.TryGetValue(modifier, out var declared)
        && !declared.Contexts.ContainsKey(context)
            ? declared.Default
            : context;
}

sealed class ThemeModel
{
    public const string ContextsProperty = "TralysTokenContexts";

    const string ThemeModifier = "theme";
    const string DensityModifier = "density";
    const string PaletteFolder = "palettes/";
    const double NormalWeight = 400;

    static readonly string[] SizeLeaves =
    [
        "height",
        "pad-x",
        "pad-y",
        "field-pad-x",
        "gap",
        "font-size",
        "icon-size",
        "measure",
    ];

    static readonly string[] DimensionFamilies = ["size.", "text.", "radius.", "grip.", "spacing."];

    static readonly double[] Linear = [0, 0, 1, 1];

    static readonly string[] TralysFamilies =
    [
        "color",
        "font",
        "motion",
        "size",
        "text",
        "radius",
        "grip",
        "spacing",
    ];

    readonly Dictionary<string, List<string>> _vocabulary;
    readonly HashSet<string> _read = new(StringComparer.Ordinal);
    readonly Dictionary<string, (TokenKind Kind, string Where)> _kinds = new(
        StringComparer.Ordinal
    );
    readonly Dictionary<string, string> _chosen = new(StringComparer.Ordinal);
    readonly List<string> _errors;
    readonly List<string> _warnings;
    readonly List<string> _stale;
    double? _rem;

    ThemeModel(
        Dictionary<string, List<string>> vocabulary,
        List<string> errors,
        List<string> warnings,
        List<string> stale
    )
    {
        _vocabulary = vocabulary;
        _errors = errors;
        _warnings = warnings;
        _stale = stale;
    }

    public List<ThemeData> Themes { get; } = [];

    public List<GroupData> Groups { get; } = [];

    /// <summary>Colours and gradients no Tralys.Ui slot and no declared group reads, directly or through an alias.</summary>
    public List<string> Unclaimed { get; } = [];

    public List<string> Unread { get; } = [];

    public string DefaultTheme { get; private set; } = "";

    public static ThemeModel? Build(
        TokenSet app,
        TokenSet tralys,
        string contexts,
        Dictionary<string, List<string>> vocabulary,
        List<string> errors,
        List<string> warnings,
        List<string> stale
    )
    {
        var model = new ThemeModel(vocabulary, errors, warnings, stale);
        if (
            model.Layer(tralys, "Tralys.Ui's tokens: ") is not { } under
            || model.Layer(app, "") is not { } over
        )
            return null;

        model.Build([under, over], contexts);
        return errors.Count == 0 ? model : null;
    }

    TokenLayer? Layer(TokenSet set, string label)
    {
        if (TokenResolver.Read(set.Resolver, out var error) is { } resolver)
            return new TokenLayer(label, resolver, set.Sources);

        _errors.Add($"{label}the resolver: {error}");
        return null;
    }

    void Build(TokenLayer[] layers, string contexts)
    {
        if (
            Modifier(layers, ThemeModifier) is not { Default: { } defaultTheme } themes
            || Modifier(layers, DensityModifier) is not { Default: { } defaultDensity } densities
        )
            return;

        var densityContexts = new List<(string Member, string Context)>();
        foreach (var member in Members("Density"))
        {
            var context = Kebab(member);
            if (densities.Contexts.ContainsKey(context))
                densityContexts.Add((member, context));
            else
                _errors.Add(
                    $"the density modifier has no '{context}' context for Density.{member}"
                );
        }
        foreach (var context in densities.Contexts.Keys)
        {
            if (!densityContexts.Any(d => d.Context == context))
                _errors.Add(
                    $"the density modifier's '{context}' context is no member of Tralys.Ui's Density"
                );
        }
        Choose(layers, contexts);
        if (_errors.Count > 0)
            return;

        foreach (var layer in layers)
            CheckDensitySetsDimensions(layer);
        _rem = layers.Select(l => l.Resolver.Rem).LastOrDefault(r => r is not null);

        DefaultTheme = defaultTheme;
        var flats = new List<(ThemeData Theme, Dictionary<string, Token> Flat)>();
        foreach (var context in themes.Contexts.Keys)
        {
            var member = Pascal(context);
            if (
                !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(member)
                || Themes.Any(t => t.Member == member)
            )
            {
                _errors.Add(
                    $"the theme context '{context}' does not name a distinct C# identifier"
                );
                continue;
            }

            var theme = new ThemeData(context, member);
            var flat = Flatten(layers, context, defaultDensity, out var palettePaths);
            if (flat is null)
                continue;

            ReadColors(theme, flat, palettePaths);
            flats.Add((theme, flat));
            ReadPalettes(theme);
            ReadTypography(theme, flat);
            ReadMotion(theme, flat);
            foreach (var (densityMember, densityContext) in densityContexts)
            {
                var dense =
                    densityContext == defaultDensity
                        ? flat
                        : Flatten(layers, context, densityContext, out _);
                if (dense is null)
                    continue;

                theme.Densities.Add(ReadDimensions(context, densityMember, dense));
            }
            Themes.Add(theme);
        }

        if (_errors.Count == 0)
            ReadGroups(layers[layers.Length - 1].Resolver.Groups, flats);
    }

    ResolverModifier? Modifier(TokenLayer[] layers, string name)
    {
        for (var i = layers.Length - 1; i >= 0; i--)
        {
            if (!layers[i].Resolver.Modifiers.TryGetValue(name, out var modifier))
                continue;

            if (modifier.Default is null || !modifier.Contexts.ContainsKey(modifier.Default))
            {
                _errors.Add(
                    $"{layers[i].Label}the '{name}' modifier's default is not one of its contexts"
                );
                return null;
            }
            return modifier;
        }

        _errors.Add($"the resolver declares no '{name}' modifier");
        return null;
    }

    void Choose(TokenLayer[] layers, string contexts)
    {
        foreach (var entry in contexts.Split([','], StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = entry.Trim();
            if (pair.Length == 0)
                continue;

            var equals = pair.IndexOf('=');
            var name = equals < 0 ? "" : pair.Substring(0, equals).Trim();
            var context = equals < 0 ? "" : pair.Substring(equals + 1).Trim();
            var declaring = layers.LastOrDefault(l => l.Resolver.Modifiers.ContainsKey(name));
            if (name.Length == 0 || context.Length == 0)
                _errors.Add($"{ContextsProperty} entry '{pair}' is not modifier=context");
            else if (name is ThemeModifier or DensityModifier)
                _errors.Add(
                    $"{ContextsProperty} names the '{name}' modifier, whose every context the compiler compiles"
                );
            else if (_chosen.ContainsKey(name))
                _errors.Add($"{ContextsProperty} names the '{name}' modifier twice");
            else if (declaring is null)
                _errors.Add(
                    $"{ContextsProperty} names the '{name}' modifier, which the resolver does not declare"
                );
            else if (!declaring.Resolver.Modifiers[name].Contexts.ContainsKey(context))
                _errors.Add(
                    $"{declaring.Label}the '{name}' modifier has no '{context}' context, which {ContextsProperty} names"
                );
            else
                _chosen[name] = context;
        }
    }

    Dictionary<string, Token>? Flatten(
        TokenLayer[] layers,
        string theme,
        string density,
        out HashSet<string> palettePaths
    )
    {
        var merged = new MergedTokens(_errors);
        palettePaths = merged.PalettePaths;
        foreach (var layer in layers)
        {
            var inputs = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [ThemeModifier] = layer.Context(ThemeModifier, theme),
                [DensityModifier] = layer.Context(DensityModifier, density),
            };
            foreach (var chosen in _chosen)
                inputs[chosen.Key] = layer.Context(chosen.Key, chosen.Value);
            if (layer.Resolver.Order(inputs, out var error) is not { } order)
            {
                _errors.Add($"{layer.Label}the resolver: {error}");
                return null;
            }

            foreach (var source in order)
            {
                if (Parse(layer, source) is not { } document)
                {
                    _errors.Add(
                        $"{layer.Label}the resolver names '{source}', which is no token file beside it"
                    );
                    return null;
                }

                merged.Add(
                    document,
                    source.StartsWith(PaletteFolder, StringComparison.Ordinal)
                        || source.IndexOf("/" + PaletteFolder, StringComparison.Ordinal) >= 0
                );
            }
        }

        var flat = merged.Type(_rem, _stale);
        CheckDensitySetsDimensionKinds(layers, density, merged, flat);
        var where = $"in the {theme} theme at {density} density";
        foreach (var token in flat.Values)
        {
            if (!_kinds.TryGetValue(token.Path, out var first))
                _kinds[token.Path] = (token.Kind, where);
            else if (first.Kind != token.Kind)
                _errors.Add(
                    $"'{token.Path}' is a {TokenReader.Lower(first.Kind)} {first.Where} and a {TokenReader.Lower(token.Kind)} {where}"
                );
        }
        return flat;
    }

    TokenDocument? Parse(TokenLayer layer, string source)
    {
        if (layer.Parsed.TryGetValue(source, out var document))
            return document;
        if (!layer.Sources.TryGetValue(source, out var content))
            return null;
        return layer.Parsed[source] = TokenReader.Read(content, _errors, layer.Label + source);
    }

    void CheckDensitySetsDimensions(TokenLayer layer)
    {
        if (!layer.Resolver.Modifiers.TryGetValue(DensityModifier, out var densities))
            return;

        foreach (var context in densities.Contexts)
        {
            foreach (var source in context.Value)
            {
                foreach (var token in Parse(layer, source)?.Tokens ?? [])
                {
                    if (!IsDimension(token.Path))
                        _errors.Add(
                            $"{layer.Label}the {context.Key} density sets '{token.Path}'; a density sets dimensions alone"
                        );
                }
            }
        }
    }

    // Only the merge types a density's tokens: a kind may come from another file's group or from an alias.
    void CheckDensitySetsDimensionKinds(
        TokenLayer[] layers,
        string density,
        MergedTokens merged,
        Dictionary<string, Token> flat
    )
    {
        foreach (var layer in layers)
        {
            if (
                !layer.Resolver.Modifiers.TryGetValue(DensityModifier, out var densities)
                || layer.Context(DensityModifier, density) is not { } context
                || !densities.Contexts.TryGetValue(context, out var sources)
            )
                continue;

            foreach (var source in sources)
            {
                foreach (var declared in Parse(layer, source)?.Tokens ?? [])
                {
                    if (
                        IsDimension(declared.Path)
                        && merged.Holds(declared)
                        && flat.TryGetValue(declared.Path, out var token)
                        && token.Kind != TokenKind.Dimension
                    )
                        _errors.Add(
                            $"{layer.Label}the {context} density sets '{declared.Path}' as a {TokenReader.Lower(token.Kind)}; a density sets dimensions alone"
                        );
                }
            }
        }
    }

    void ReadColors(ThemeData theme, Dictionary<string, Token> flat, HashSet<string> palettePaths)
    {
        var semantic = new Dictionary<string, string>(StringComparer.Ordinal);
        var component = new Dictionary<string, string>(StringComparer.Ordinal);
        var tokens = new HashSet<string>(Members("ColorToken"), StringComparer.Ordinal);
        var components = new HashSet<string>(Members("ComponentColor"), StringComparer.Ordinal);
        foreach (var path in flat.Keys.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (flat[path].Kind != TokenKind.Color)
                continue;

            var name = SlotName(path);
            if (path.StartsWith("component.", StringComparison.Ordinal))
            {
                if (components.Contains(name))
                    Claim(component, "ComponentColor", name, path);
                continue;
            }

            var escapeHatch = path == "color.transparent";
            if (!escapeHatch && !path.StartsWith("color.", StringComparison.Ordinal))
                continue;
            if (!escapeHatch && palettePaths.Contains(path))
            {
                _read.Add(path);
                continue;
            }

            if (tokens.Contains(name))
                Claim(semantic, "ColorToken", name, path);
            else if (escapeHatch)
                _read.Add(path);
            else
                _errors.Add(
                    $"'{path}' is a semantic colour, but Tralys.Ui's ColorToken has no '{name}'; add it there or move the token out of color."
                );
        }

        foreach (var member in Members("ColorToken"))
            theme.Colors.Add((member, Color(theme, flat, semantic, "ColorToken", member)));
        foreach (var member in Members("ComponentColor"))
            theme.ComponentColors.Add(
                (member, Color(theme, flat, component, "ComponentColor", member))
            );
    }

    void ReadGroups(
        List<GroupDeclaration> declared,
        List<(ThemeData Theme, Dictionary<string, Token> Flat)> flats
    )
    {
        var components = new HashSet<string>(Members("ComponentColor"), StringComparer.Ordinal);
        for (var i = 0; i < declared.Count; i++)
        {
            var group = declared[i];
            if (!Declares(group, declared, i))
                continue;

            var prefix = group.Path + ".";
            var paths = flats
                .SelectMany(f => f.Flat.Keys)
                .Where(p => p.StartsWith(prefix, StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();
            if (paths.Count == 0)
            {
                _errors.Add($"the token group '{group.Path}' holds no token");
                continue;
            }

            var kinds = paths
                .Select(p => flats.First(f => f.Flat.ContainsKey(p)).Flat[p].Kind)
                .Distinct()
                .ToList();
            if (kinds.Count != 1 || kinds[0] is not (TokenKind.Color or TokenKind.Gradient))
            {
                _errors.Add(
                    $"the token group '{group.Path}' must hold colours alone or gradients alone"
                );
                continue;
            }

            var data = new GroupData(group.Path, group.Type, group.Invariant, kinds[0]);
            var memberPaths = new List<string>();
            var named = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                if (
                    path.StartsWith("component.", StringComparison.Ordinal)
                    && components.Contains(SlotName(path))
                )
                {
                    _errors.Add(
                        $"'{path}' is Tralys.Ui's ComponentColor.{SlotName(path)}, which the token group '{group.Path}' may not hold"
                    );
                    continue;
                }

                var member = GroupMember(path.Substring(prefix.Length));
                if (!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(member))
                {
                    _errors.Add($"'{path}' does not name a C# identifier in {group.Type}");
                    continue;
                }
                if (named.TryGetValue(member, out var other))
                {
                    _errors.Add($"'{path}' and '{other}' both name {group.Type}.{member}");
                    continue;
                }
                named[member] = path;
                memberPaths.Add(path);
                data.Members.Add(
                    (
                        member,
                        flats
                            .Select(f => f.Flat.TryGetValue(path, out var t) ? t.Description : null)
                            .FirstOrDefault(d => d is not null)
                    )
                );
            }

            foreach (var (theme, flat) in flats)
            {
                if (data.Kind == TokenKind.Color)
                    data.Colors[theme.Context] =
                    [
                        .. memberPaths.Select((p, m) => GroupColor(theme, flat, data, m, p)),
                    ];
                else
                    data.Gradients[theme.Context] =
                    [
                        .. memberPaths.Select((p, m) => GroupGradient(theme, flat, data, m, p)),
                    ];
            }
            if (group.Invariant)
                CheckInvariant(data);
            Groups.Add(data);
        }

        foreach (
            var token in flats
                .SelectMany(f => f.Flat.Values)
                .Where(t => !_read.Contains(t.Path))
                .GroupBy(t => t.Path, StringComparer.Ordinal)
                .Select(g => g.First())
                .OrderBy(t => t.Path, StringComparer.Ordinal)
        )
        {
            if (token.Kind is TokenKind.Color or TokenKind.Gradient)
                Unclaimed.Add(
                    $"no Tralys.Ui slot reads '{token.Path}', and the resolver declares no token group that holds it"
                );
            else
                Unread.Add($"no Tralys.Ui slot reads '{token.Path}'");
        }
    }

    bool Declares(GroupDeclaration group, List<GroupDeclaration> declared, int index)
    {
        if (!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(group.Type))
        {
            _errors.Add(
                $"the token group '{group.Path}' is typed '{group.Type}', which is no C# identifier"
            );
            return false;
        }
        foreach (var family in TralysFamilies)
        {
            if (Overlaps(group.Path, family))
            {
                _errors.Add(
                    $"the token group '{group.Path}' overlaps Tralys.Ui's '{family}' tokens"
                );
                return false;
            }
        }
        for (var i = 0; i < index; i++)
        {
            if (Overlaps(group.Path, declared[i].Path))
            {
                _errors.Add($"the token groups '{declared[i].Path}' and '{group.Path}' overlap");
                return false;
            }
            if (declared[i].Type == group.Type)
            {
                _errors.Add(
                    $"the token groups '{declared[i].Path}' and '{group.Path}' are both typed {group.Type}"
                );
                return false;
            }
        }
        return true;
    }

    static bool Overlaps(string a, string b) =>
        a == b
        || a.StartsWith(b + ".", StringComparison.Ordinal)
        || b.StartsWith(a + ".", StringComparison.Ordinal);

    static string GroupMember(string rest) =>
        Pascal(
            rest.EndsWith(".default", StringComparison.Ordinal)
                ? rest.Substring(0, rest.Length - ".default".Length)
                : rest
        );

    Argb GroupColor(
        ThemeData theme,
        Dictionary<string, Token> flat,
        GroupData group,
        int member,
        string path
    )
    {
        if (!flat.ContainsKey(path))
        {
            _warnings.Add(
                $"{group.Type}.{group.Members[member].Member} has no '{path}' in the {theme.Context} theme, so it is transparent"
            );
            return default;
        }
        return Resolve(flat, path, TokenKind.Color, out var alpha) is { Rgb: { } rgb }
            ? Argb.From(rgb, alpha ?? 1)
            : default;
    }

    GradientData GroupGradient(
        ThemeData theme,
        Dictionary<string, Token> flat,
        GroupData group,
        int member,
        string path
    )
    {
        if (!flat.ContainsKey(path))
        {
            _warnings.Add(
                $"{group.Type}.{group.Members[member].Member} has no '{path}' in the {theme.Context} theme, so it is transparent"
            );
            return new GradientData(180, []);
        }
        if (
            Resolve(flat, path, TokenKind.Gradient, out _, out var angle)
            is not { Stops: { } stops }
        )
            return new GradientData(180, []);

        var colors = new List<(double Position, Argb Color)>(stops.Count);
        foreach (var stop in stops)
        {
            var own = stop.AlphaOf is { } of ? AlphaOf(flat, of) : stop.Alpha;
            var color = stop.Alias is { } alias
                ? Resolve(flat, alias, TokenKind.Color, out var alpha) is { Rgb: { } rgb }
                    ? Argb.From(rgb, own ?? alpha ?? 1)
                    : default
                : Argb.From(stop.Rgb ?? 0, own ?? 1);
            colors.Add((stop.Position, color));
        }
        return new GradientData(angle ?? 180, colors);
    }

    void CheckInvariant(GroupData group)
    {
        var contexts =
            group.Kind == TokenKind.Color
                ? group.Colors.Keys.ToList()
                : group.Gradients.Keys.ToList();
        if (contexts.Count < 2)
            return;
        var first = contexts[0];
        for (var m = 0; m < group.Members.Count; m++)
        {
            foreach (var context in contexts.Skip(1))
            {
                var (a, b) =
                    group.Kind == TokenKind.Color
                        ? (Describe(group.Colors[first][m]), Describe(group.Colors[context][m]))
                        : (
                            Describe(group.Gradients[first][m]),
                            Describe(group.Gradients[context][m])
                        );
                if (a != b)
                    _errors.Add(
                        $"the invariant token group '{group.Path}' gives {group.Type}.{group.Members[m].Member} {a} in the {first} theme and {b} in the {context} theme"
                    );
            }
        }
    }

    static string Describe(Argb c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    static string Describe(GradientData g) =>
        $"{g.Angle.ToString(System.Globalization.CultureInfo.InvariantCulture)}deg "
        + string.Join(
            " ",
            g.Stops.Select(s =>
                Describe(s.Color)
                + "@"
                + s.Position.ToString(System.Globalization.CultureInfo.InvariantCulture)
            )
        );

    void Claim(Dictionary<string, string> found, string vocabulary, string name, string path)
    {
        if (found.TryGetValue(name, out var other))
            _errors.Add($"'{path}' and '{other}' both name {vocabulary}.{name}");
        else
            found[name] = path;
    }

    Argb Color(
        ThemeData theme,
        Dictionary<string, Token> flat,
        Dictionary<string, string> found,
        string vocabulary,
        string member
    )
    {
        if (!found.TryGetValue(member, out var path))
        {
            _warnings.Add(
                $"no token gives {vocabulary}.{member} in the {theme.Context} theme, so it is transparent"
            );
            return default;
        }
        return Resolve(flat, path, TokenKind.Color, out var alpha) is { Rgb: { } rgb }
            ? Argb.From(rgb, alpha ?? 1)
            : default;
    }

    Token? Resolve(
        Dictionary<string, Token> flat,
        string path,
        TokenKind kind,
        out double? alpha
    ) => Resolve(flat, path, kind, out alpha, out _);

    // The alias nearest the path that gives an alpha, or an angle, wins. Walking past a broken token could loop.
    Token? Resolve(
        Dictionary<string, Token> flat,
        string path,
        TokenKind kind,
        out double? alpha,
        out double? angle
    )
    {
        alpha = null;
        angle = null;
        var at = path;
        while (true)
        {
            if (!flat.TryGetValue(at, out var token))
            {
                _errors.Add($"'{path}' aliases '{at}', which is no token");
                return null;
            }
            if (token.Kind != kind)
            {
                _errors.Add($"'{path}' resolves to '{at}', which is no {TokenReader.Lower(kind)}");
                return null;
            }
            if (token.Broken)
                return null;
            _read.Add(at);
            alpha ??= token.AlphaOf is { } of ? AlphaOf(flat, of) : token.Alpha;
            angle ??= token.Angle;
            if (token.Alias is null)
                return token;
            at = token.Alias;
        }
    }

    double? AlphaOf(Dictionary<string, Token> flat, string of) =>
        Resolve(flat, of, TokenKind.Color, out var alpha, out _) is null ? null : alpha;

    void ReadPalettes(ThemeData theme)
    {
        var colors = theme.Colors.ToDictionary(c => c.Token, c => c.Color, StringComparer.Ordinal);

        Argb Get(string token)
        {
            if (colors.TryGetValue(token, out var color))
                return color;
            _errors.Add(
                $"Tralys.Ui's ColorToken has no '{token}', which the palettes are built from"
            );
            return default;
        }

        var states = Members("ComponentState");
        foreach (var scheme in Members("ColorScheme"))
        {
            if (Schemes.FirstOrDefault(s => s.Name == scheme) is not { Name: not null } rule)
            {
                _errors.Add($"the token compiler has no palette rule for ColorScheme.{scheme}");
                continue;
            }

            var hoverLayer = Get("StateHover");
            var pressedLayer = Get("StatePressed");
            var transparent = Get("Transparent");
            var bg = Get(rule.Bg);
            var bgHover = rule.BgHover is { } hover ? Get(hover) : bg.Under(hoverLayer);
            var bgPressed = rule.BgPressed is { } pressed ? Get(pressed) : bg.Under(pressedLayer);
            var fg = Get(rule.Fg);
            var fgHover = Get(rule.FgHover);
            var border = Get(rule.Border);
            var borderHover = Get(rule.BorderHover);
            var muted = Get(rule.BgMuted);
            var washHover = rule.BgHover is null ? hoverLayer : muted;
            var washPressed = rule.BgPressed is null ? pressedLayer : muted;
            var filledFg = Get(rule.FilledFg);
            var filledBorder = rule.FilledBorder ? border : transparent;
            var filledBorderHover = rule.FilledBorder ? borderHover : transparent;

            foreach (var variant in Members("ComponentVariant"))
            {
                (Argb, Argb, Argb)[]? looks = variant switch
                {
                    "Filled" =>
                    [
                        (bg, filledFg, filledBorder),
                        (bgHover, filledFg, filledBorderHover),
                        (bgPressed, filledFg, filledBorder),
                    ],
                    "Outlined" =>
                    [
                        (transparent, fg, border),
                        (transparent, fgHover, borderHover),
                        (washPressed, fg, borderHover),
                    ],
                    "Ghost" =>
                    [
                        (transparent, fg, transparent),
                        (hoverLayer, fg, transparent),
                        (pressedLayer, fg, transparent),
                    ],
                    "GhostOutlined" =>
                    [
                        (transparent, fg, transparent),
                        (hoverLayer, fg, borderHover),
                        (pressedLayer, fg, transparent),
                    ],
                    "Text" =>
                    [
                        (transparent, fg, transparent),
                        (washHover, fgHover, transparent),
                        (washPressed, fg, transparent),
                    ],
                    "Subtle" =>
                    [
                        (muted, fg, transparent),
                        (muted, fgHover, transparent),
                        (muted, fg, transparent),
                    ],
                    "Link" =>
                    [
                        (transparent, fg, transparent),
                        (transparent, Get(rule.LinkHover), transparent),
                        (transparent, Get(rule.LinkPressed), transparent),
                        (transparent, Get("FgDisabled"), transparent),
                    ],
                    _ => null,
                };
                if (looks is null)
                {
                    _errors.Add(
                        $"the token compiler has no palette rule for ComponentVariant.{variant}"
                    );
                    continue;
                }

                foreach (var state in states)
                {
                    var (background, foreground, outline) = state switch
                    {
                        "Hover" => looks[1],
                        "Pressed" => looks[2],
                        "Disabled" when looks.Length > 3 => looks[3],
                        _ => looks[0],
                    };
                    theme.Palettes.Add(
                        new PaletteEntry(scheme, variant, state, background, foreground, outline)
                    );
                }
            }
        }

        foreach (var variant in Members("FieldVariant"))
        {
            var flush = variant == "Flush";
            if (!flush && variant != "Default")
            {
                _errors.Add($"the token compiler has no palette rule for FieldVariant.{variant}");
                continue;
            }

            var well = flush ? Get("Transparent") : Get("BgSunken");
            foreach (var state in states)
            {
                var foreground = state == "Disabled" ? Get("FgDisabled") : Get("Fg");
                var border = state switch
                {
                    "Disabled" => Get("BorderDisabled"),
                    _ when flush => Get("Border"),
                    "Hover" => Get("BorderHover"),
                    "Focused" => Get("BorderFocus"),
                    _ => Get("Border"),
                };
                theme.Fields.Add(new PaletteEntry("", variant, state, well, foreground, border));
            }
        }
    }

    void ReadTypography(ThemeData theme, Dictionary<string, Token> flat)
    {
        var where = $" in the {theme.Context} theme";
        foreach (var (member, path) in Family(flat, "FontToken", "font.family.", where))
        {
            if (
                path is not null
                && Resolve(flat, path, TokenKind.FontFamily, out _) is { Family: { } family }
            )
                theme.Fonts.Add((member, family));
        }
        foreach (var (member, path) in Family(flat, "WeightToken", "font.weight.", where))
        {
            var weight =
                path is null ? NormalWeight
                : Resolve(flat, path, TokenKind.FontWeight, out _) is { } read ? read.Number
                : NormalWeight;
            theme.Weights.Add((member, (int)weight));
        }
    }

    void ReadMotion(ThemeData theme, Dictionary<string, Token> flat)
    {
        foreach (var path in flat.Keys)
        {
            if (
                path.StartsWith("motion.", StringComparison.Ordinal)
                && !path.StartsWith("motion.duration.", StringComparison.Ordinal)
                && !path.StartsWith("motion.easing.", StringComparison.Ordinal)
            )
                _errors.Add($"'{path}' is neither a motion.duration nor a motion.easing");
        }

        var where = $" in the {theme.Context} theme";
        foreach (var (member, path) in Family(flat, "DurationToken", "motion.duration.", where))
            theme.Durations.Add(
                (
                    member,
                    path is not null && Resolve(flat, path, TokenKind.Duration, out _) is { } read
                        ? read.Number
                        : 0
                )
            );
        foreach (var (member, path) in Family(flat, "EasingToken", "motion.easing.", where))
            theme.Easings.Add(
                (
                    member,
                    path is not null
                    && Resolve(flat, path, TokenKind.CubicBezier, out _) is { Bezier: { } curve }
                        ? curve
                        : Linear
                )
            );
    }

    DensityData ReadDimensions(string theme, string density, Dictionary<string, Token> flat)
    {
        var data = new DensityData(density);
        var where = $" under {density} in the {theme} theme";
        double Number(string path) =>
            Resolve(flat, path, TokenKind.Dimension, out _) is { } token
                ? token.Unit == "rem" && _rem is { } rem
                    ? token.Number * rem
                    : token.Number
                : 0;

        double Required(string path, string slot)
        {
            if (flat.ContainsKey(path))
                return Number(path);
            _warnings.Add($"{slot} has no '{path}'{where}, so it is 0");
            return 0;
        }

        var sizes = Members("ComponentSize");
        foreach (var path in flat.Keys)
        {
            var parts = path.Split('.');
            var known = parts[0] switch
            {
                "size" => parts.Length == 3
                    && sizes.Contains(Pascal(parts[1]))
                    && SizeLeaves.Contains(parts[2]),
                "text" => parts.Length == 3
                    && Members("TextVariant").Contains(Pascal(parts[1]))
                    && parts[2] == "font-size",
                "spacing" => path == "spacing.base",
                _ => true,
            };
            if (!known)
                _errors.Add($"'{path}' names no dimension slot of Tralys.Ui{where}");
        }

        foreach (var size in sizes)
        {
            var leaves = new List<(string Leaf, double Value)>(SizeLeaves.Length);
            foreach (var leaf in SizeLeaves)
                leaves.Add((leaf, Required($"size.{Kebab(size)}.{leaf}", $"ComponentSize.{size}")));
            data.Sizes.Add((size, leaves));
        }

        foreach (var variant in Members("TextVariant"))
            data.FontSizes.Add(
                (variant, Required($"text.{Kebab(variant)}.font-size", $"TextVariant.{variant}"))
            );

        foreach (var (member, path) in Family(flat, "RadiusToken", "radius.", where))
            data.Radii.Add((member, path is null ? 0 : Number(path)));
        foreach (var (member, path) in Family(flat, "GripToken", "grip.", where))
            data.Grips.Add((member, path is null ? 0 : Number(path)));

        data.Spacing = Required("spacing.base", "Spacing");
        return data;
    }

    List<(string Member, string? Path)> Family(
        Dictionary<string, Token> flat,
        string vocabulary,
        string prefix,
        string where
    )
    {
        var members = Members(vocabulary);
        foreach (var path in flat.Keys)
        {
            if (
                path.StartsWith(prefix, StringComparison.Ordinal)
                && !members.Contains(Pascal(path.Substring(prefix.Length)))
            )
                _errors.Add($"'{path}' names no member of Tralys.Ui's {vocabulary}");
        }

        var pairs = new List<(string, string?)>();
        foreach (var member in members)
        {
            var path = prefix + Kebab(member);
            if (flat.ContainsKey(path))
                pairs.Add((member, path));
            else
            {
                _warnings.Add($"{vocabulary}.{member} has no '{path}'{where}");
                pairs.Add((member, null));
            }
        }
        return pairs;
    }

    List<string> Members(string vocabulary) => _vocabulary[vocabulary];

    static bool IsDimension(string path)
    {
        foreach (var family in DimensionFamilies)
        {
            if (path.StartsWith(family, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    static string SlotName(string path)
    {
        var name = path.Substring(path.IndexOf('.') + 1);
        if (name.EndsWith(".default", StringComparison.Ordinal))
            name = name.Substring(0, name.Length - ".default".Length);
        return Pascal(name);
    }

    public static string Pascal(string path)
    {
        var text = new System.Text.StringBuilder();
        foreach (var segment in path.Split('.', '-'))
        {
            if (segment.Length == 0)
                continue;
            text.Append(char.ToUpperInvariant(segment[0]));
            text.Append(segment, 1, segment.Length - 1);
        }
        return text.ToString();
    }

    static string Kebab(string member)
    {
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < member.Length; i++)
        {
            if (char.IsUpper(member[i]) && i > 0)
                text.Append('-');
            text.Append(char.ToLowerInvariant(member[i]));
        }
        return text.ToString();
    }

    // A null hover or pressed fill lays the neutral state layer over the resting fill instead.
    static readonly SchemeRule[] Schemes =
    [
        new(
            "Primary",
            "BgAccent",
            "BgAccentHover",
            "BgAccentPressed",
            "FgAccent",
            "FgAccentHover",
            "BorderAccent",
            "BorderAccentHover",
            "FgFilledAccent",
            false,
            "BgAccentMuted",
            "FgAccentHover",
            "FgAccentHover"
        ),
        new(
            "Secondary",
            "BgRaised",
            null,
            null,
            "Fg",
            "FgHover",
            "Border",
            "BorderHover",
            "Fg",
            true,
            "BgMuted",
            "FgAccent",
            "FgAccentHover"
        ),
        new(
            "Danger",
            "BgDanger",
            "BgDangerHover",
            "BgDangerPressed",
            "FgDanger",
            "FgDanger",
            "BorderDanger",
            "BorderDangerHover",
            "FgFilledDanger",
            true,
            "BgDangerMuted",
            "FgDanger",
            "FgDanger"
        ),
        new(
            "Success",
            "BgSuccess",
            "BgSuccessHover",
            "BgSuccessPressed",
            "FgSuccess",
            "FgSuccess",
            "BorderSuccess",
            "BorderSuccessHover",
            "FgFilledSuccess",
            true,
            "BgSuccessMuted",
            "FgSuccess",
            "FgSuccess"
        ),
    ];

    readonly record struct SchemeRule(
        string Name,
        string Bg,
        string? BgHover,
        string? BgPressed,
        string Fg,
        string FgHover,
        string Border,
        string BorderHover,
        string FilledFg,
        bool FilledBorder,
        string BgMuted,
        string LinkHover,
        string LinkPressed
    );
}
