using Microsoft.CodeAnalysis;

namespace Tralys.Ui.CodeGen;

readonly record struct Owner(
    string Key,
    string Fqn,
    EquatableArray<string> Declarations,
    string? Namespace,
    string? NotPartial,
    string? FileLocal,
    LocationInfo? Location
)
{
    public bool IsPartial => NotPartial is null;

    public static Owner From(INamedTypeSymbol type)
    {
        var notPartial = type.NotPartial();
        var fileLocal = type.FileLocal();
        return new Owner(
            Keyed(type),
            type.Fq(),
            DeclarationChain(type),
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            notPartial?.ToDisplayString(),
            fileLocal?.ToDisplayString(),
            LocationInfo.From((fileLocal ?? notPartial ?? type).Locations.FirstOrDefault())
        );
    }

    public List<CodeWriter.Scope> Open(CodeWriter w)
    {
        Output.Namespace(w, Namespace);
        return Nest(w, Declarations);
    }

    public static List<CodeWriter.Scope> Nest(CodeWriter w, EquatableArray<string> declarations)
    {
        var scopes = new List<CodeWriter.Scope>();
        foreach (var level in declarations.Items)
            scopes.Add(w.Block($"partial {level}"));
        return scopes;
    }

    public static void Close(List<CodeWriter.Scope> scopes)
    {
        for (var i = scopes.Count - 1; i >= 0; i--)
            scopes[i].Dispose();
    }

    // The separators are characters no identifier holds, so no two types share a key.
    static string Keyed(INamedTypeSymbol type)
    {
        var levels = new Stack<string>();
        for (var current = type; current is not null; current = current.ContainingType)
            levels.Push(current.Arity == 0 ? current.Name : current.Name + "`" + current.Arity);

        var key = string.Join("+", levels);
        for (
            var ns = type.ContainingNamespace;
            ns is { IsGlobalNamespace: false };
            ns = ns.ContainingNamespace
        )
            key = ns.Name + "." + key;

        return key;
    }

    static EquatableArray<string> DeclarationChain(INamedTypeSymbol type)
    {
        var parts = new Stack<string>();
        for (var current = type; current is not null; current = current.ContainingType)
        {
            var kind = current.TypeKind switch
            {
                TypeKind.Struct => current.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => current.IsRecord ? "record" : "class",
            };
            var parameters =
                current.Arity == 0
                    ? ""
                    : "<"
                        + string.Join(
                            ", ",
                            current.TypeParameters.Select(p => Literals.Identifier(p.Name))
                        )
                        + ">";
            parts.Push($"{kind} {Literals.Identifier(current.Name)}{parameters}");
        }

        return new EquatableArray<string>([.. parts]);
    }
}
