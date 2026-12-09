namespace Tralys.Ui.Generators.Theming;

// Declared tokens are shared by every context: typing reads fresh tokens and never writes to declared ones.
sealed class MergedTokens(List<string> errors)
{
    enum Walk
    {
        Visiting,
        Resolved,
        Failed,
    }

    readonly Dictionary<string, DeclaredToken> _declared = new(StringComparer.Ordinal);
    readonly Dictionary<string, string?> _groups = new(StringComparer.Ordinal);
    readonly Dictionary<string, (string Target, string File, bool FromPalette)> _extends = new(
        StringComparer.Ordinal
    );
    readonly Dictionary<string, Walk> _extended = new(StringComparer.Ordinal);
    readonly HashSet<string> _inferring = new(StringComparer.Ordinal);
    readonly Dictionary<string, TokenKind?> _kinds = new(StringComparer.Ordinal);
    readonly Dictionary<string, Walk> _chains = new(StringComparer.Ordinal);
    readonly Dictionary<string, Walk> _alphas = new(StringComparer.Ordinal);
    readonly Dictionary<string, Token> _typed = new(StringComparer.Ordinal);

    public HashSet<string> PalettePaths { get; } = new(StringComparer.Ordinal);

    public void Add(TokenDocument document, bool fromPalette)
    {
        foreach (var token in document.Tokens)
        {
            _declared[token.Path] = token;
            if (fromPalette)
                PalettePaths.Add(token.Path);
            else
                PalettePaths.Remove(token.Path);
        }
        foreach (var (path, type) in document.Groups)
        {
            if (type is not null || !_groups.ContainsKey(path))
                _groups[path] = type;
        }
        foreach (var (path, target) in document.Extends)
            _extends[path] = (target, document.File, fromPalette);
    }

    // The declaration itself, not its path: a later file may declare the path over it.
    public bool Holds(DeclaredToken token) =>
        _declared.TryGetValue(token.Path, out var held) && ReferenceEquals(held, token);

    public Dictionary<string, Token> Type(double? rem, List<string> stale)
    {
        foreach (var group in _extends.Keys.OrderBy(p => p, StringComparer.Ordinal).ToList())
            Extend(group);

        var paths = _declared.Keys.OrderBy(p => p, StringComparer.Ordinal).ToList();
        foreach (var path in paths)
        {
            if (KindOf(path) is { } kind)
                _typed[path] = TokenReader.Read(_declared[path], kind, rem, errors, stale);
        }
        foreach (var path in paths)
        {
            if (_typed.TryGetValue(path, out var token))
                token.Broken = !Resolves(token);
        }
        return _typed;
    }

    bool Extend(string group)
    {
        if (_extended.TryGetValue(group, out var walk))
        {
            if (walk == Walk.Visiting)
                errors.Add($"{_extends[group].File}: {Where(group)} $extends groups in a cycle");
            return walk == Walk.Resolved;
        }

        _extended[group] = Walk.Visiting;
        var (target, file, fromPalette) = _extends[group];
        var resolved = false;
        if (Within(group, target) || Within(target, group))
            errors.Add($"{file}: {Where(group)} $extends '{target}', which overlaps it");
        else if (_declared.ContainsKey(target))
            errors.Add($"{file}: {Where(group)} $extends '{target}', a token rather than a group");
        else if (!_groups.ContainsKey(target))
            errors.Add($"{file}: {Where(group)} $extends '{target}', which is no group");
        else
        {
            resolved = true;
            foreach (
                var other in _extends
                    .Keys.Where(o =>
                        o != group && (Within(o, target) || Within(target, o) || Within(o, group))
                    )
                    .OrderBy(o => o, StringComparer.Ordinal)
                    .ToList()
            )
                resolved &= Extend(other);

            foreach (var (path, token) in Under(_declared, target))
            {
                var copy = group + path.Substring(target.Length);
                if (_declared.ContainsKey(copy))
                    continue;
                _declared[copy] = new DeclaredToken(copy, token.File, token.Node);
                if (fromPalette)
                    PalettePaths.Add(copy);
            }
            foreach (var (path, type) in Under(_groups, target))
            {
                var copy = group + path.Substring(target.Length);
                if (!_groups.TryGetValue(copy, out var own) || own is null)
                    _groups[copy] = type;
            }
        }
        _extended[group] = resolved ? Walk.Resolved : Walk.Failed;
        return resolved;
    }

    static List<(string Path, T Value)> Under<T>(Dictionary<string, T> map, string group) =>
        [
            .. map.Where(p => Within(p.Key, group))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => (p.Key, p.Value)),
        ];

    static bool Within(string path, string group) =>
        group.Length == 0
        || path == group
        || path.StartsWith(group + ".", StringComparison.Ordinal);

    static string Where(string group) => group.Length == 0 ? "its root" : $"'{group}'";

    TokenKind? KindOf(string path)
    {
        if (_kinds.TryGetValue(path, out var known))
            return known;

        var declared = _declared[path];
        var where = $"{declared.File}: '{path}'";
        if (!_inferring.Add(path))
        {
            errors.Add($"{where} aliases in a cycle");
            return null;
        }

        TokenKind? kind = null;
        if (declared.Node.TryGetValue("$type", out var own) && own is not string)
            errors.Add($"{where} has a $type that is not a string");
        else if ((own as string ?? GroupType(path)) is { } type)
        {
            kind = TokenReader.Kind(type);
            if (kind is null)
                errors.Add($"{where} has $type '{type}', which is not a DTCG type");
        }
        else if (TokenReader.Alias(declared.Node["$value"]) is not { } alias)
            errors.Add($"{where} has no $type, from itself, a group or an alias");
        else if (!_declared.ContainsKey(alias))
            errors.Add($"{where} {Missing("aliases", alias)}");
        else if (KindOf(alias) is { } target)
        {
            if (target == TokenKind.Other)
                errors.Add(
                    $"{where} has no $type and aliases '{alias}', whose type the compiler does not read"
                );
            else
                kind = target;
        }

        _inferring.Remove(path);
        _kinds[path] = kind;
        return kind;
    }

    string? GroupType(string path)
    {
        var group = path;
        while (group.Length > 0)
        {
            var end = group.LastIndexOf('.');
            group = end < 0 ? "" : group.Substring(0, end);
            if (_groups.TryGetValue(group, out var type) && type is not null)
                return type;
        }
        return null;
    }

    bool Resolves(Token token)
    {
        var resolves = Chain(token.Path);
        if (resolves && token.Kind == TokenKind.Color)
            resolves = Alpha(token.Path);
        foreach (var stop in token.Stops ?? [])
        {
            if (stop.Alias is { } alias)
                resolves &=
                    Target(token.Path, "has a stop that aliases", alias, TokenKind.Color)
                    && Chain(alias)
                    && (stop.Alpha is not null || stop.AlphaOf is not null || Alpha(alias));
            if (stop.AlphaOf is { } of)
                resolves &=
                    Target(token.Path, "has a stop that takes its alpha from", of, TokenKind.Color)
                    && Alpha(of);
        }
        return resolves;
    }

    bool Chain(string path)
    {
        if (_chains.TryGetValue(path, out var walk))
        {
            if (walk == Walk.Visiting)
                errors.Add($"{_declared[path].File}: '{path}' aliases in a cycle");
            return walk == Walk.Resolved;
        }

        var token = _typed[path];
        _chains[path] = Walk.Visiting;
        var resolves =
            token.Alias is not { } alias
            || (Target(path, "aliases", alias, token.Kind) && Chain(alias));
        _chains[path] = resolves ? Walk.Resolved : Walk.Failed;
        return resolves;
    }

    // Only the edges a colour's alpha comes through: an alias back to a token with its own alpha is no cycle.
    bool Alpha(string path)
    {
        if (_alphas.TryGetValue(path, out var walk))
        {
            if (walk == Walk.Visiting)
                errors.Add($"{_declared[path].File}: '{path}' takes its alpha in a cycle");
            return walk == Walk.Resolved;
        }

        var token = _typed[path];
        _alphas[path] = Walk.Visiting;
        var resolves = token switch
        {
            { AlphaOf: { } of } => Target(path, "takes its alpha from", of, TokenKind.Color)
                && Alpha(of),
            { Alpha: null, Alias: { } alias } => Chain(path) && Alpha(alias),
            _ => true,
        };
        _alphas[path] = resolves ? Walk.Resolved : Walk.Failed;
        return resolves;
    }

    bool Target(string path, string relation, string target, TokenKind kind)
    {
        if (_typed.TryGetValue(target, out var token))
        {
            if (token.Kind == kind)
                return true;
            errors.Add(
                $"{_declared[path].File}: '{path}' {relation} '{target}', which is no {TokenReader.Lower(kind)}"
            );
            return false;
        }
        if (!_declared.ContainsKey(target))
            errors.Add($"{_declared[path].File}: '{path}' {Missing(relation, target)}");
        return false;
    }

    string Missing(string relation, string target) =>
        !_groups.ContainsKey(target) ? $"{relation} '{target}', which is no token"
        : _declared.ContainsKey(target + ".default")
            ? $"{relation} the group '{target}', not a token; '{{{target}.$root}}' names its own token"
        : $"{relation} the group '{target}', which has no $root token to alias";
}
