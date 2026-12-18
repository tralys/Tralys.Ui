using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Internal.Generators;

/// <summary>Writes a primitive's public <c>ui.*</c> call beside its <c>[Primitive]</c> core, a static method taking
/// <c>Ui ui, in Placement place</c>, its own parameters, then <c>UiKey key, string file, int line</c>. The call takes the
/// core's own parameters as the core declares them, then the placement's members as a component's call takes them, then
/// the call site, and hands the core the placement those members build. It carries the core's documentation. A core
/// shaped otherwise, outside a partial static class, or with an own parameter named as a placement member fails the
/// build (TRL4205).</summary>
[Generator(LanguageNames.CSharp)]
public sealed class PrimitiveCallGenerator : IIncrementalGenerator
{
    static readonly DiagnosticDescriptor Misshapen = Descriptors.Correctness(
        "TRL4205",
        "A primitive core is not shaped as its call needs",
        "'{0}' {1}"
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var cores = context.SyntaxProvider.ForAttributeWithMetadataName(
            MetadataNames.PrimitiveAttribute,
            static (node, _) => node is MethodDeclarationSyntax,
            static (ctx, _) =>
                Read(
                    (IMethodSymbol)ctx.TargetSymbol,
                    (MethodDeclarationSyntax)ctx.TargetNode,
                    ctx.SemanticModel.Compilation
                )
        );
        context.RegisterSourceOutput(cores, static (spc, core) => Emit(spc, core));
    }

    static Core Read(
        IMethodSymbol method,
        MethodDeclarationSyntax declaration,
        Compilation compilation
    )
    {
        if (Misfit(method) is { } misfit)
            return default(Core) with
            {
                Problem = new Problem(
                    Misshapen,
                    LocationInfo.From(method.Locations.FirstOrDefault()),
                    method.Name,
                    misfit
                ),
            };

        var type = method.ContainingType;
        var all = method.Parameters;
        var own = all.Skip(2).Take(all.Length - 5).ToList();
        var syntax = declaration.ParameterList.Parameters;
        return new Core(
            Output.HintName($"{Owner.From(type).Key}.{method.Name}.{Ordinal(method)}", "Call.g.cs"),
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            new([
                .. declaration
                    .SyntaxTree.GetCompilationUnitRoot()
                    .Usings.Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None))
                    .Select(u => u.ToString()),
            ]),
            new([
                .. declaration
                    .Ancestors()
                    .OfType<BaseNamespaceDeclarationSyntax>()
                    .Reverse()
                    .SelectMany(n => n.Usings)
                    .Select(u => u.ToString()),
            ]),
            Literals.Identifier(type.Name),
            type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            Docs(declaration),
            declaration.ReturnType.ToString(),
            Literals.Identifier(method.Name),
            declaration.TypeParameterList?.ToString() ?? "",
            method.TypeParameters.IsEmpty
                ? ""
                : "<"
                    + string.Join(
                        ", ",
                        method.TypeParameters.Select(p => Literals.Identifier(p.Name))
                    )
                    + ">",
            new([.. declaration.ConstraintClauses.Select(c => c.ToString())]),
            new([.. syntax.Skip(2).Take(own.Count).Select(p => p.ToString())]),
            new([.. own.Select(Argument)]),
            new([.. UiShapes.Members((INamedTypeSymbol)all[1].Type).Select(CallArg.Of)]),
            FramePathMark.Declared(compilation),
            null
        );
    }

    static string? Misfit(IMethodSymbol method)
    {
        if (
            method.ContainingType is not { IsStatic: true, ContainingType: null, Arity: 0 } type
            || type.NotPartial() is not null
        )
            return "sits outside a partial, top-level, non-generic static class, so its call can't be written beside it";

        var p = method.Parameters;
        if (
            p.Length < 5
            || !Takes(p[0], "ui", MetadataNames.Ui)
            || !Takes(p[1], "place", MetadataNames.Placement)
            || p[1].RefKind != RefKind.In
            || !Takes(p[p.Length - 3], "key", MetadataNames.UiKey)
            || p[p.Length - 2] is not { Name: "file", Type.SpecialType: SpecialType.System_String }
            || p[p.Length - 1] is not { Name: "line", Type.SpecialType: SpecialType.System_Int32 }
        )
            return "doesn't take 'Ui ui, in Placement place' first and 'UiKey key, string file, int line' last";

        var reserved = UiShapes.ReservedNames((INamedTypeSymbol)p[1].Type);
        for (var i = 2; i < p.Length - 3; i++)
        {
            if (reserved.Contains(p[i].Name))
                return $"takes '{p[i].Name}', the name its call gives a placement member";
        }
        return null;
    }

    static bool Takes(IParameterSymbol parameter, string name, string type) =>
        parameter.Name == name && parameter.Type.IsDefinition(type);

    static int Ordinal(IMethodSymbol method)
    {
        var ordinal = 0;
        foreach (var member in method.ContainingType.GetMembers(method.Name))
        {
            if (SymbolEqualityComparer.Default.Equals(member, method))
                break;
            if (member.HasAttribute(MetadataNames.PrimitiveAttribute))
                ordinal++;
        }
        return ordinal;
    }

    static EquatableArray<string> Docs(MethodDeclarationSyntax declaration)
    {
        var lines = new List<string>();
        foreach (var trivia in declaration.GetLeadingTrivia())
        {
            if (
                !trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
                && !trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia)
            )
                continue;
            foreach (var line in trivia.ToFullString().Split('\n'))
            {
                var text = line.Trim();
                if (text.Length > 0)
                    lines.Add(text);
            }
        }
        return new([.. lines]);
    }

    static string Argument(IParameterSymbol parameter)
    {
        var name = Literals.Identifier(parameter.Name);
        var modifier = parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In or RefKind.RefReadOnlyParameter => "in ",
            _ => "",
        };
        return $"{name}: {modifier}{name}";
    }

    static void Emit(SourceProductionContext context, Core core)
    {
        if (core.Problem is { } problem)
        {
            problem.Report(context);
            return;
        }

        var w = new CodeWriter();
        Output.Header(w);
        foreach (var directive in core.Usings.Items)
            w.Line(directive);
        if (!core.Usings.Items.IsEmpty)
            w.Line();
        Output.Namespace(w, core.Namespace);
        foreach (var directive in core.NamespaceUsings.Items)
            w.Line(directive);
        if (!core.NamespaceUsings.Items.IsEmpty)
            w.Line();

        using (w.Block($"static partial class {core.TypeName}"))
        {
            foreach (var line in core.Docs.Items)
                w.Line(line);
            if (core.FramePath)
                w.Line(FramePathMark.Attribute);
            w.Line($"{core.Access} static {core.Returns} {core.Name}{core.TypeParameters}(");
            using (w.Indented())
            {
                w.Line("this global::Tralys.Ui.Ui ui,");
                foreach (var parameter in core.Parameters.Items)
                    w.Line(parameter + ",");
                foreach (var arg in core.Placement.Items)
                    w.Line($"{arg.Type} {arg.Parameter} = {arg.Default},");
                w.Line("global::Tralys.Ui.UiKey key = default,");
                w.Line(
                    "[global::System.Runtime.CompilerServices.CallerFilePath] string file = \"\","
                );
                w.Line("[global::System.Runtime.CompilerServices.CallerLineNumber] int line = 0");
            }
            var constraints = core.Constraints.Items;
            w.Line(constraints.IsEmpty ? ") =>" : ")");
            using (w.Indented())
            {
                for (var i = 0; i < constraints.Length; i++)
                    w.Line(i == constraints.Length - 1 ? constraints[i] + " =>" : constraints[i]);
                w.Line($"{core.Name}{core.TypeArguments}(");
                using (w.Indented())
                {
                    w.Line("ui: ui,");
                    w.Line("place: new global::Tralys.Ui.Placement");
                    w.Line("{");
                    using (w.Indented())
                    {
                        foreach (var arg in core.Placement.Items)
                            w.Line($"{arg.Member} = {arg.Parameter},");
                    }
                    w.Line("},");
                    foreach (var argument in core.Arguments.Items)
                        w.Line(argument + ",");
                    w.Line("key: key,");
                    w.Line("file: file,");
                    w.Line("line: line");
                }
                w.Line(");");
            }
        }
        Output.Add(context, core.HintName, w.ToString());
    }

    readonly record struct Core(
        string HintName,
        string? Namespace,
        EquatableArray<string> Usings,
        EquatableArray<string> NamespaceUsings,
        string TypeName,
        string Access,
        EquatableArray<string> Docs,
        string Returns,
        string Name,
        string TypeParameters,
        string TypeArguments,
        EquatableArray<string> Constraints,
        EquatableArray<string> Parameters,
        EquatableArray<string> Arguments,
        EquatableArray<CallArg> Placement,
        bool FramePath,
        Problem? Problem
    );
}
