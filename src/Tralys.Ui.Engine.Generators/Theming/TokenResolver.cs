using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Generators.Theming;

sealed class ResolverModifier
{
    public Dictionary<string, List<string>> Contexts { get; } = new(StringComparer.Ordinal);

    public string? Default { get; set; }
}

/// <summary>A group of an app's own tokens the resolver declares, compiled to a typed read of its own.</summary>
sealed class GroupDeclaration(string path, string type, bool invariant)
{
    public string Path { get; } = path;

    public string Type { get; } = type;

    /// <summary>The group's values may not change with the theme, so it compiles to one table rather than a slot of
    /// each theme.</summary>
    public bool Invariant { get; } = invariant;
}

sealed class TokenResolver
{
    const string Version = "2025.10";

    readonly List<(bool IsSet, string Name)> _order = [];

    public Dictionary<string, List<string>> Sets { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, ResolverModifier> Modifiers { get; } = new(StringComparer.Ordinal);

    public List<GroupDeclaration> Groups { get; } = [];

    public double? Rem { get; private set; }

    public static TokenResolver? Read(string content, out string? error)
    {
        var resolver = new TokenResolver();
        if (!Json.TryParseObject(content, out var root, out var parseError))
        {
            error = parseError;
            return null;
        }

        if (!root.TryGetValue("version", out var version) || version as string != Version)
        {
            error = $"its version must be \"{Version}\"";
            return null;
        }

        var ours = TokenReader.Vendor(root, out var malformed);
        if (malformed is not null)
        {
            error = $"its {malformed} is not an object";
            return null;
        }
        if (ours is not null)
        {
            if (ours.TryGetValue("rem", out var rem))
            {
                if (rem is not double px || px <= 0)
                {
                    error =
                        $"its $extensions.{TokenReader.VendorKey}.rem is not a positive number of px";
                    return null;
                }
                resolver.Rem = px;
            }

            if (
                ours.TryGetValue("groups", out var groups)
                && groups is not Dictionary<string, object?>
            )
            {
                error = $"its $extensions.{TokenReader.VendorKey}.groups is not an object";
                return null;
            }
            foreach (
                var pair in groups as Dictionary<string, object?>
                    ?? new Dictionary<string, object?>()
            )
            {
                if (
                    pair.Value is not Dictionary<string, object?> body
                    || !body.TryGetValue("type", out var type)
                    || type is not string { Length: > 0 } name
                )
                {
                    error = $"the token group '{pair.Key}' names no type";
                    return null;
                }
                if (body.TryGetValue("invariant", out var invariant) && invariant is not bool)
                {
                    error =
                        $"the token group '{pair.Key}' has an invariant that is not true or false";
                    return null;
                }
                resolver.Groups.Add(new GroupDeclaration(pair.Key, name, invariant is true));
            }
        }

        if (root.TryGetValue("sets", out var sets) && sets is Dictionary<string, object?> setMap)
        {
            foreach (var pair in setMap)
            {
                if (
                    pair.Value is not Dictionary<string, object?> body
                    || !body.TryGetValue("sources", out var declared)
                )
                {
                    error = $"set '{pair.Key}' declares no sources";
                    return null;
                }

                if (Sources(declared, out error) is not { } sources)
                {
                    error = $"set '{pair.Key}': {error}";
                    return null;
                }
                resolver.Sets[pair.Key] = sources;
            }
        }

        if (
            root.TryGetValue("modifiers", out var modifiers)
            && modifiers is Dictionary<string, object?> modifierMap
        )
        {
            foreach (var pair in modifierMap)
            {
                if (
                    pair.Value is not Dictionary<string, object?> body
                    || !body.TryGetValue("contexts", out var contexts)
                    || contexts is not Dictionary<string, object?> contextMap
                )
                {
                    error = $"modifier '{pair.Key}' declares no contexts";
                    return null;
                }

                var modifier = new ResolverModifier
                {
                    Default = body.TryGetValue("default", out var fallback)
                        ? fallback as string
                        : null,
                };
                foreach (var context in contextMap)
                {
                    if (Sources(context.Value, out error) is not { } sources)
                    {
                        error = $"modifier '{pair.Key}', context '{context.Key}': {error}";
                        return null;
                    }
                    modifier.Contexts[context.Key] = sources;
                }
                resolver.Modifiers[pair.Key] = modifier;
            }
        }

        if (
            !root.TryGetValue("resolutionOrder", out var order)
            || order is not List<object?> entries
        )
        {
            error = "it declares no resolutionOrder";
            return null;
        }

        foreach (var entry in entries)
        {
            if (
                entry is not Dictionary<string, object?> map
                || !map.TryGetValue("$ref", out var pointer)
                || pointer is not string text
            )
            {
                error = "a resolutionOrder entry must be a { \"$ref\": \"#/sets/...\" } object";
                return null;
            }

            if (text.StartsWith("#/sets/", StringComparison.Ordinal))
                resolver._order.Add((true, text.Substring("#/sets/".Length)));
            else if (text.StartsWith("#/modifiers/", StringComparison.Ordinal))
                resolver._order.Add((false, text.Substring("#/modifiers/".Length)));
            else
            {
                error = $"resolutionOrder entry '{text}' names neither a set nor a modifier";
                return null;
            }
        }

        if (resolver.Unordered(true, resolver.Sets.Keys) is { } unorderedSet)
        {
            error =
                $"resolutionOrder does not name the set '{unorderedSet}', so its sources are never read";
            return null;
        }
        if (resolver.Unordered(false, resolver.Modifiers.Keys) is { } unorderedModifier)
        {
            error =
                $"resolutionOrder does not name the modifier '{unorderedModifier}', so its contexts are never read";
            return null;
        }

        error = null;
        return resolver;
    }

    string? Unordered(bool isSet, IEnumerable<string> declared) =>
        declared.FirstOrDefault(name => !_order.Contains((isSet, name)));

    public List<string>? Order(Dictionary<string, string?> inputs, out string? error)
    {
        var files = new List<string>();
        foreach (var (isSet, name) in _order)
        {
            if (isSet)
            {
                if (!Sets.TryGetValue(name, out var sources))
                {
                    error = $"resolutionOrder names the set '{name}', which is not declared";
                    return null;
                }
                files.AddRange(sources);
                continue;
            }

            if (!Modifiers.TryGetValue(name, out var modifier))
            {
                error = $"resolutionOrder names the modifier '{name}', which is not declared";
                return null;
            }

            var context = inputs.TryGetValue(name, out var chosen) ? chosen : modifier.Default;
            if (context is null)
            {
                error = $"the '{name}' modifier has no default";
                return null;
            }
            if (!modifier.Contexts.TryGetValue(context, out var selected))
            {
                error = $"the '{name}' modifier has no '{context}' context";
                return null;
            }
            files.AddRange(selected);
        }

        error = null;
        return files;
    }

    static List<string>? Sources(object? value, out string? error)
    {
        error = null;
        if (value is not List<object?> items)
        {
            error = "a sources array was expected";
            return null;
        }

        var sources = new List<string>();
        foreach (var item in items)
        {
            if (
                item is Dictionary<string, object?> map
                && map.TryGetValue("$ref", out var reference)
                && reference is string path
            )
            {
                sources.Add(path);
                continue;
            }
            error = "only a { \"$ref\": \"file.tokens.json\" } source is supported";
            return null;
        }
        return sources;
    }
}
