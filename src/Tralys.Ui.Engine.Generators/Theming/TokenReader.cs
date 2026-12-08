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

    public uint? Argb { get; set; }

    public double? Alpha { get; set; }

    public string? AlphaOf { get; set; }
}

// A colour composed from another by $ref is an alias with an alpha of its own; a plain alias has none.
sealed class Token(string path, TokenKind kind)
{
    public string Path { get; } = path;

    public TokenKind Kind { get; } = kind;

    public string? Alias { get; set; }

    public uint? Argb { get; set; }

    public double? Alpha { get; set; }

    public string? AlphaOf { get; set; }

    // Seconds for a duration, whichever unit it was written in.
    public double Number { get; set; }

    public string? Family { get; set; }

    public double[]? Bezier { get; set; }

    public List<GradientStop>? Stops { get; set; }

    // Degrees clockwise from pointing up, as CSS's linear-gradient takes it.
    public double? Angle { get; set; }

    public string? Description { get; set; }
}

static class TokenReader
{
    /// <summary>The key of Tralys.Ui's own members in a <c>$extensions</c> object.</summary>
    public const string VendorKey = "io.github.tralys";

    static readonly HashSet<string> DtcgTypes = new(StringComparer.Ordinal)
    {
        "color",
        "dimension",
        "fontFamily",
        "fontWeight",
        "duration",
        "cubicBezier",
        "number",
        "strokeStyle",
        "border",
        "transition",
        "shadow",
        "gradient",
        "typography",
    };

    const string RootToken = "$root";

    const string OwnToken = "default";

    public static List<Token> Read(string content, List<string> errors, string file)
    {
        var tokens = new List<Token>();
        if (!Json.TryParseObject(content, out var root, out var error))
            errors.Add($"{file}: {error}");
        else
            Walk(root, "", null, tokens, errors, file);
        return tokens;
    }

    // $extensions is an object, so walking it as a group would read its members as tokens.
    static void Walk(
        Dictionary<string, object?> node,
        string prefix,
        string? inheritedType,
        List<Token> tokens,
        List<string> errors,
        string file
    )
    {
        var type = node.TryGetValue("$type", out var declared) ? declared as string : inheritedType;
        if (node.ContainsKey("$extends"))
            errors.Add(
                $"{file}: {(prefix.Length == 0 ? "its root" : $"'{prefix}'")} $extends a group, which the token compiler does not read; give it the tokens it would take instead"
            );
        if (node.TryGetValue("$value", out var value))
        {
            if (type is null || !DtcgTypes.Contains(type))
            {
                errors.Add(
                    $"{file}: '{prefix}' has $type '{type ?? "(none)"}', which is not a DTCG type"
                );
                return;
            }
            var token = Token(prefix, type, value, errors, file);
            token.Description = node.TryGetValue("$description", out var description)
                ? description as string
                : null;
            if (
                token.Kind == TokenKind.Gradient
                && Vendor(node) is { } ours
                && ours.TryGetValue("angle", out var angle)
            )
            {
                if (angle is double degrees)
                    token.Angle = degrees;
                else
                    errors.Add($"{file}: '{prefix}' has an angle that is not a number of degrees");
            }
            tokens.Add(token);
            return;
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
                Walk(child, path, type, tokens, errors, file);
            else if (!child.ContainsKey("$value"))
                errors.Add($"{file}: '{prefix}' has a {RootToken} that is no token");
            else if (node.ContainsKey(OwnToken))
                errors.Add(
                    $"{file}: '{prefix}' has both a {RootToken} and a {OwnToken} token, which are one token"
                );
            else
                Walk(child, path, type, tokens, errors, file);
        }
    }

    static string Rooted(string path) =>
        path == RootToken ? OwnToken
        : path.EndsWith("." + RootToken, StringComparison.Ordinal)
            ? path.Substring(0, path.Length - RootToken.Length) + OwnToken
        : path;

    static Token Token(string path, string type, object? value, List<string> errors, string file)
    {
        var kind = type switch
        {
            "color" => TokenKind.Color,
            "dimension" => TokenKind.Dimension,
            "duration" => TokenKind.Duration,
            "cubicBezier" => TokenKind.CubicBezier,
            "fontFamily" => TokenKind.FontFamily,
            "fontWeight" => TokenKind.FontWeight,
            "gradient" => TokenKind.Gradient,
            _ => TokenKind.Other,
        };
        var token = new Token(path, kind);
        if (kind == TokenKind.Other)
            return token;

        if (Alias(value) is { } alias)
        {
            token.Alias = alias;
            return token;
        }

        var problem = kind switch
        {
            TokenKind.Color => ReadColor(token, value),
            TokenKind.Dimension => ReadDimension(token, value),
            TokenKind.Duration => ReadDuration(token, value),
            TokenKind.CubicBezier => ReadBezier(token, value),
            TokenKind.FontFamily => ReadFamily(token, value),
            TokenKind.Gradient => ReadGradient(token, value),
            _ => ReadWeight(token, value),
        };
        if (problem is not null)
            errors.Add($"{file}: '{path}' {problem}");
        return token;
    }

    /// <summary>The <see cref="VendorKey"/> member of <paramref name="node"/>'s <c>$extensions</c>, when it has
    /// one.</summary>
    public static Dictionary<string, object?>? Vendor(Dictionary<string, object?> node) =>
        node.TryGetValue("$extensions", out var extensions)
        && extensions is Dictionary<string, object?> map
        && map.TryGetValue(VendorKey, out var vendor)
            ? vendor as Dictionary<string, object?>
            : null;

    static string? ReadGradient(Token token, object? value)
    {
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
                if (ReadColor(probe, color) is { } problem)
                    return $"has a stop whose color {problem}";
                entry.Alias = probe.Alias;
                entry.Argb = probe.Argb;
                entry.Alpha = probe.Alpha;
                entry.AlphaOf = probe.AlphaOf;
            }
            read.Add(entry);
        }
        token.Stops = read;
        return null;
    }

    static string? Alias(object? value) =>
        value is string { Length: > 2 } text && text[0] == '{' && text[text.Length - 1] == '}'
            ? Rooted(text.Substring(1, text.Length - 2))
            : null;

    static string? ReadColor(Token token, object? value)
    {
        if (value is not Dictionary<string, object?> map)
            return "has a $value that is neither an alias nor a colour object";

        if (!map.TryGetValue("alpha", out var alpha))
            token.Alpha = 1;
        else if (alpha is double a)
            token.Alpha = a;
        else if (Pointer(alpha, "alpha") is { } alphaOf)
            token.AlphaOf = alphaOf;
        else
            return "has an alpha that is neither a number nor a $ref to another colour's alpha";

        if (map.TryGetValue("hex", out var hex) && hex is string text)
        {
            if (!HexColor.TryParse(text.AsSpan(), out var argb))
                return $"has hex '{text}', which is not #RGB, #ARGB, #RRGGBB or #AARRGGBB";
            token.Argb = argb;
            return null;
        }

        if (
            Pointer(hex, "hex") is { } hexOf
            && map.TryGetValue("components", out var components)
            && Pointer(components, "components") is { } componentsOf
        )
        {
            if (hexOf != componentsOf)
                return "composes its hex and components from different tokens";
            token.Alias = hexOf;
            return null;
        }

        return "has no hex member";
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

    static string? ReadDimension(Token token, object? value)
    {
        if (
            value is not Dictionary<string, object?> map
            || !map.TryGetValue("value", out var number)
            || number is not double d
        )
            return "has no numeric value member";
        if (!map.TryGetValue("unit", out var unit) || unit as string != "px")
            return "is not in px";
        token.Number = d;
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
        if (
            value is not double weight
            || weight < 1
            || weight > 999
            || weight != Math.Floor(weight)
        )
            return "is not a weight from 1 to 999";
        token.Number = weight;
        return null;
    }
}
