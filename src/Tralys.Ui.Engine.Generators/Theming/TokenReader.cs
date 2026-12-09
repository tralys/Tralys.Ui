using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Generators.Theming;

enum TokenKind
{
    Color,
    Dimension,
    Duration,
    CubicBezier,
    FontFamily,
    FontWeight,
    Gradient,
    Other,
}

sealed class GradientStop(double position)
{
    public double Position { get; } = position;

    public string? Alias { get; set; }

    public uint? Rgb { get; set; }

    public double? Alpha { get; set; }

    public string? AlphaOf { get; set; }
}

// A colour composed from another by $ref is an alias with an alpha of its own; a plain alias has none.
sealed class Token(string path, TokenKind kind)
{
    public string Path { get; } = path;

    public TokenKind Kind { get; } = kind;

    public string? Alias { get; set; }

    public uint? Rgb { get; set; }

    public double? Alpha { get; set; }

    public string? AlphaOf { get; set; }

    // Seconds for a duration, whichever unit it was written in; a dimension's is in its Unit.
    public double Number { get; set; }

    public string? Unit { get; set; }

    public string? Family { get; set; }

    public double[]? Bezier { get; set; }

    public List<GradientStop>? Stops { get; set; }

    // Degrees clockwise from pointing up, as CSS's linear-gradient takes it.
    public double? Angle { get; set; }

    public string? Description { get; set; }

    // An alias of it, or the alpha it takes, does not resolve, and why is already reported.
    public bool Broken { get; set; }
}

// Read only once a context's files merge: its type may come from another file's group, or from what it aliases.
sealed class DeclaredToken(string path, string file, Dictionary<string, object?> node)
{
    public string Path { get; } = path;

    public string File { get; } = file;

    public Dictionary<string, object?> Node { get; } = node;
}

sealed class TokenDocument(string file)
{
    public string File { get; } = file;

    public List<DeclaredToken> Tokens { get; } = [];

    public List<(string Path, string? Type)> Groups { get; } = [];

    public List<(string Path, string Target)> Extends { get; } = [];
}

static class TokenReader
{
    /// <summary>The key of Tralys.Ui's own members in a <c>$extensions</c> object.</summary>
    public const string VendorKey = "io.github.tralys";

    const string RootToken = "$root";

    const string OwnToken = "default";

    static readonly HashSet<string> ColorSpaces = new(StringComparer.Ordinal)
    {
        "srgb",
        "srgb-linear",
        "hsl",
        "hwb",
        "lab",
        "lch",
        "oklab",
        "oklch",
        "display-p3",
        "a98-rgb",
        "prophoto-rgb",
        "rec2020",
        "xyz-d65",
        "xyz-d50",
    };

    static readonly Dictionary<string, int> NamedWeights = new(StringComparer.Ordinal)
    {
        ["thin"] = 100,
        ["hairline"] = 100,
        ["extra-light"] = 200,
        ["ultra-light"] = 200,
        ["light"] = 300,
        ["normal"] = 400,
        ["regular"] = 400,
        ["book"] = 400,
        ["medium"] = 500,
        ["semi-bold"] = 600,
        ["demi-bold"] = 600,
        ["bold"] = 700,
        ["extra-bold"] = 800,
        ["ultra-bold"] = 800,
        ["black"] = 900,
        ["heavy"] = 900,
        ["extra-black"] = 950,
        ["ultra-black"] = 950,
    };

    public static TokenDocument Read(string content, List<string> errors, string file)
    {
        var document = new TokenDocument(file);
        if (!Json.TryParseObject(content, out var root, out var error))
            errors.Add($"{file}: {error}");
        else
            Walk(root, "", document, errors);
        return document;
    }

    // $extensions is an object, so walking it as a group would read its members as tokens.
    static void Walk(
        Dictionary<string, object?> node,
        string prefix,
        TokenDocument document,
        List<string> errors
    )
    {
        var where = prefix.Length == 0 ? "its root" : $"'{prefix}'";
        Vendor(node, out var malformed);
        if (malformed is not null)
            errors.Add($"{document.File}: {where} has an {malformed} that is not an object");

        if (node.ContainsKey("$value"))
        {
            document.Tokens.Add(new DeclaredToken(prefix, document.File, node));
            return;
        }

        string? type = null;
        if (node.TryGetValue("$type", out var declared))
        {
            type = declared as string;
            if (type is null)
                errors.Add($"{document.File}: {where} has a $type that is not a string");
        }
        document.Groups.Add((prefix, type));
        if (node.TryGetValue("$extends", out var extends))
        {
            if (Reference(extends) is { } target)
                document.Extends.Add((prefix, target));
            else
                errors.Add(
                    $"{document.File}: {where} has an $extends that is neither a {{group}} nor a {{\"$ref\": \"#/group\"}} reference"
                );
        }

        foreach (var pair in node)
        {
            if (pair.Key.Length > 0 && pair.Key[0] == '$' && pair.Key != RootToken)
                continue;
            if (pair.Value is not Dictionary<string, object?> child)
                continue;

            var key = pair.Key == RootToken ? OwnToken : pair.Key;
            var path = prefix.Length == 0 ? key : prefix + "." + key;
            if (pair.Key != RootToken)
                Walk(child, path, document, errors);
            else if (!child.ContainsKey("$value"))
                errors.Add($"{document.File}: '{prefix}' has a {RootToken} that is no token");
            else if (node.ContainsKey(OwnToken))
                errors.Add(
                    $"{document.File}: '{prefix}' has both a {RootToken} and a {OwnToken} token, which are one token"
                );
            else
                Walk(child, path, document, errors);
        }
    }

    static string Rooted(string path) =>
        path == RootToken ? OwnToken
        : path.EndsWith("." + RootToken, StringComparison.Ordinal)
            ? path.Substring(0, path.Length - RootToken.Length) + OwnToken
        : path;

    static string? Reference(object? value)
    {
        if (Alias(value) is { } alias)
            return alias;
        return
            value is Dictionary<string, object?> reference
            && reference.Count == 1
            && reference.TryGetValue("$ref", out var target)
            && target is string { Length: > 2 } pointer
            && pointer.StartsWith("#/", StringComparison.Ordinal)
            ? Rooted(pointer.Substring(2).Replace('/', '.'))
            : null;
    }

    public static TokenKind? Kind(string type) =>
        type switch
        {
            "color" => TokenKind.Color,
            "dimension" => TokenKind.Dimension,
            "duration" => TokenKind.Duration,
            "cubicBezier" => TokenKind.CubicBezier,
            "fontFamily" => TokenKind.FontFamily,
            "fontWeight" => TokenKind.FontWeight,
            "gradient" => TokenKind.Gradient,
            "number" or "strokeStyle" or "border" or "transition" or "shadow" or "typography" =>
                TokenKind.Other,
            _ => null,
        };

    public static string Lower(TokenKind kind) =>
        kind switch
        {
            TokenKind.Color => "colour",
            TokenKind.CubicBezier => "cubic bezier",
            TokenKind.FontFamily => "font family",
            TokenKind.FontWeight => "font weight",
            TokenKind.Other => "token of a type the compiler does not read",
            _ => kind.ToString().ToLowerInvariant(),
        };

    public static Token Read(
        DeclaredToken declared,
        TokenKind kind,
        double? rem,
        List<string> errors,
        List<string> stale
    )
    {
        var node = declared.Node;
        var token = new Token(declared.Path, kind)
        {
            Description = node.TryGetValue("$description", out var description)
                ? description as string
                : null,
        };
        if (
            kind == TokenKind.Gradient
            && Vendor(node, out _) is { } ours
            && ours.TryGetValue("angle", out var angle)
        )
        {
            if (angle is double degrees)
                token.Angle = degrees;
            else
                errors.Add(
                    $"{declared.File}: '{declared.Path}' has an angle that is not a number of degrees"
                );
        }
        if (kind == TokenKind.Other)
            return token;

        var value = node["$value"];
        if (Alias(value) is { } alias)
        {
            token.Alias = alias;
            return token;
        }

        string? disagreement = null;
        var problem = kind switch
        {
            TokenKind.Color => ReadColor(token, value, out disagreement),
            TokenKind.Dimension => ReadDimension(token, value, rem),
            TokenKind.Duration => ReadDuration(token, value),
            TokenKind.CubicBezier => ReadBezier(token, value),
            TokenKind.FontFamily => ReadFamily(token, value),
            TokenKind.Gradient => ReadGradient(token, value, out disagreement),
            _ => ReadWeight(token, value),
        };
        if (problem is not null)
            errors.Add($"{declared.File}: '{declared.Path}' {problem}");
        if (disagreement is not null)
            stale.Add($"{declared.File}: '{declared.Path}' {disagreement}");
        return token;
    }

    /// <summary>The <see cref="VendorKey"/> member of <paramref name="node"/>'s <c>$extensions</c>, when it has
    /// one; <paramref name="malformed"/> names <c>$extensions</c> or that member when it is there but no
    /// object.</summary>
    public static Dictionary<string, object?>? Vendor(
        Dictionary<string, object?> node,
        out string? malformed
    )
    {
        malformed = null;
        if (!node.TryGetValue("$extensions", out var extensions))
            return null;
        if (extensions is not Dictionary<string, object?> map)
        {
            malformed = "$extensions";
            return null;
        }
        if (!map.TryGetValue(VendorKey, out var vendor))
            return null;
        if (vendor is Dictionary<string, object?> ours)
            return ours;
        malformed = $"$extensions.{VendorKey}";
        return null;
    }

    static string? ReadGradient(Token token, object? value, out string? disagreement)
    {
        disagreement = null;
        if (value is not List<object?> { Count: > 0 } stops)
            return "is not an array of stops";

        var read = new List<GradientStop>(stops.Count);
        foreach (var item in stops)
        {
            if (
                item is not Dictionary<string, object?> stop
                || !stop.TryGetValue("position", out var at)
                || at is not double position
                || position < 0
                || position > 1
            )
                return "has a stop without a position from 0 to 1";
            if (!stop.TryGetValue("color", out var color))
                return "has a stop without a color";

            var entry = new GradientStop(position);
            if (Alias(color) is { } alias)
                entry.Alias = alias;
            else
            {
                var probe = new Token(token.Path, TokenKind.Color);
                if (ReadColor(probe, color, out var stale) is { } problem)
                    return $"has a stop whose color {problem}";
                if (stale is not null)
                    disagreement ??= $"has a stop whose color {stale}";
                entry.Alias = probe.Alias;
                entry.Rgb = probe.Rgb;
                entry.Alpha = probe.Alpha;
                entry.AlphaOf = probe.AlphaOf;
            }
            read.Add(entry);
        }
        token.Stops = read;
        return null;
    }

    public static string? Alias(object? value) =>
        value is string { Length: > 2 } text && text[0] == '{' && text[text.Length - 1] == '}'
            ? Rooted(text.Substring(1, text.Length - 2))
            : null;

    static string? ReadColor(Token token, object? value, out string? disagreement)
    {
        disagreement = null;
        if (value is not Dictionary<string, object?> map)
            return "has a $value that is neither an alias nor a colour object";

        if (!map.TryGetValue("alpha", out var alpha))
            token.Alpha = 1;
        else if (alpha is double a)
        {
            if (a < 0 || a > 1)
                return "has an alpha outside 0 to 1";
            token.Alpha = a;
        }
        else if (Pointer(alpha, "alpha") is { } alphaOf)
            token.AlphaOf = alphaOf;
        else
            return "has an alpha that is neither a number nor a $ref to another colour's alpha";

        map.TryGetValue("components", out var components);
        map.TryGetValue("hex", out var hex);
        if (Pointer(components, "components") is { } componentsOf)
        {
            if (hex is not null && Pointer(hex, "hex") != componentsOf)
                return "composes its components by $ref, but not its hex from the same token";
            token.Alias = componentsOf;
            return null;
        }
        if (Pointer(hex, "hex") is not null)
            return "composes its hex by $ref, but not its components";
        if (components is not List<object?> list)
            return "has components that are neither an array nor a $ref to another colour's components";
        if (!map.TryGetValue("colorSpace", out var declared) || declared is not string space)
            return "has no colorSpace";
        if (!ColorSpaces.Contains(space))
            return $"has colorSpace '{space}', which is not a DTCG colour space";

        uint? fallback = null;
        if (hex is not null)
        {
            if (
                hex is not string text
                || text.Length != 7
                || !HexColor.TryParse(text.AsSpan(), out var argb)
            )
                return hex is string { Length: 9 } wide && wide[0] == '#'
                    ? $"has hex '{wide}', which is not #RRGGBB; give its alpha as alpha"
                    : $"has hex '{hex}', which is not #RRGGBB";
            fallback = argb & 0xFFFFFF;
        }

        if (space != "srgb")
        {
            if (fallback is null)
                return $"is in the '{space}' colour space, which the compiler reads only through a hex";
            token.Rgb = fallback;
            return null;
        }

        if (list.Count != 3)
            return "has srgb components that are not three";
        uint rgb = 0;
        foreach (var component in list)
        {
            double channel;
            if (component is double number)
                channel = number;
            else if (component is "none")
                channel = 0;
            else
                return "has an srgb component that is neither a number nor none";
            if (channel < 0 || channel > 1)
                return "has an srgb component outside 0 to 1";
            rgb = (rgb << 8) | (uint)Math.Round(channel * 255, MidpointRounding.AwayFromZero);
        }
        token.Rgb = rgb;
        if (fallback is { } given && given != rgb)
            disagreement =
                $"has hex '{hex}', but its srgb components are #{rgb:X6}, which it takes";
        return null;
    }

    static string? Pointer(object? value, string member)
    {
        var suffix = "/$value/" + member;
        if (
            value is not Dictionary<string, object?> reference
            || !reference.TryGetValue("$ref", out var target)
            || target is not string pointer
            || !pointer.StartsWith("#/", StringComparison.Ordinal)
            || !pointer.EndsWith(suffix, StringComparison.Ordinal)
            || pointer.Length <= 2 + suffix.Length
        )
            return null;

        return Rooted(pointer.Substring(2, pointer.Length - 2 - suffix.Length).Replace('/', '.'));
    }

    static string? ReadDimension(Token token, object? value, double? rem)
    {
        if (
            value is not Dictionary<string, object?> map
            || !map.TryGetValue("value", out var number)
            || number is not double d
        )
            return "has no numeric value member";

        var unit = map.TryGetValue("unit", out var declared) ? declared as string : null;
        if (unit is not ("px" or "rem"))
            return "is in neither px nor rem";
        if (unit == "rem" && rem is null)
            return $"is in rem, which the compiler converts to px only by the resolver's $extensions.{VendorKey}.rem";
        token.Number = d;
        token.Unit = unit;
        return null;
    }

    static string? ReadDuration(Token token, object? value)
    {
        if (
            value is not Dictionary<string, object?> map
            || !map.TryGetValue("value", out var number)
            || number is not double d
        )
            return "has no numeric value member";

        switch (map.TryGetValue("unit", out var unit) ? unit as string : null)
        {
            case "ms":
                token.Number = d / 1000;
                return null;
            case "s":
                token.Number = d;
                return null;
            default:
                return "is in neither ms nor s";
        }
    }

    static string? ReadBezier(Token token, object? value)
    {
        if (value is not List<object?> { Count: 4 } points)
            return "is not an array of four numbers";

        var bezier = new double[4];
        for (var i = 0; i < 4; i++)
        {
            if (points[i] is not double d)
                return "is not an array of four numbers";
            bezier[i] = d;
        }
        if (bezier[0] < 0 || bezier[0] > 1 || bezier[2] < 0 || bezier[2] > 1)
            return "has an x outside 0 to 1";
        if (bezier[1] < 0 || bezier[1] > 1 || bezier[3] < 0 || bezier[3] > 1)
            return "has a y outside 0 to 1";
        token.Bezier = bezier;
        return null;
    }

    static string? ReadFamily(Token token, object? value)
    {
        if (value is not string { Length: > 0 } family)
            return "is not a single family name";
        token.Family = family;
        return null;
    }

    static string? ReadWeight(Token token, object? value)
    {
        if (value is string name)
        {
            if (!NamedWeights.TryGetValue(name, out var named))
                return $"has weight '{name}', which DTCG does not name";
            token.Number = named;
            return null;
        }
        if (
            value is not double weight
            || weight < 1
            || weight > 1000
            || weight != Math.Floor(weight)
        )
            return "is not a weight from 1 to 1000 or a DTCG weight name";
        token.Number = weight;
        return null;
    }
}
