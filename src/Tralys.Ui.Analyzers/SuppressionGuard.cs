using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Rejects every attempt to silence a correctness rule of these analyzers (TRL0002): a
/// <c>[SuppressMessage]</c> or <c>[UnconditionalSuppressMessage]</c> naming one, a <c>#pragma warning disable</c> naming
/// one, and a <c>NoWarn</c>, <c>.editorconfig</c> or global config severity for one. A correctness rule is
/// <c>NotConfigurable</c>, so of these only the attributes would silence it; they silence an analyzer's diagnostics
/// whatever their tags, but not a generator's, so the guard runs as a generator.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class SuppressionGuard : IIncrementalGenerator
{
    internal static readonly ImmutableHashSet<string> Guarded = CorrectnessRules();

    static readonly DiagnosticDescriptor Suppressed = Descriptors.Correctness(
        "TRL0002",
        "A suppression names a rule that cannot be suppressed",
        "{0} names {1}, which cannot be suppressed; fix what it reports"
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var attributes = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is AttributeSyntax { ArgumentList.Arguments.Count: >= 2 },
            static (c, token) => OfAttribute((AttributeSyntax)c.Node, c.SemanticModel, token)
        );
        context.RegisterSourceOutput(
            attributes,
            static (output, found) =>
            {
                if (found is { } suppression)
                    Report(output, suppression);
            }
        );

        var pragmas = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is CompilationUnitSyntax,
            static (c, _) => OfPragmas((CompilationUnitSyntax)c.Node)
        );
        context.RegisterSourceOutput(pragmas, Report);

        var configured = context.CompilationProvider.Select(OfOptions);
        context.RegisterSourceOutput(configured, Report);
    }

    static ImmutableHashSet<string> CorrectnessRules()
    {
        var ids = ImmutableHashSet.CreateBuilder<string>();
        foreach (var type in typeof(SuppressionGuard).Assembly.GetTypes())
        {
            if (
                type.IsAbstract
                || !typeof(DiagnosticAnalyzer).IsAssignableFrom(type)
                || type.GetCustomAttributes(typeof(DiagnosticAnalyzerAttribute), false).Length == 0
                || Activator.CreateInstance(type) is not DiagnosticAnalyzer analyzer
            )
                continue;
            foreach (var rule in analyzer.SupportedDiagnostics)
                if (rule.CustomTags.Contains(Descriptors.CorrectnessTag))
                    ids.Add(rule.Id);
        }
        return ids.ToImmutable();
    }

    static Suppression? OfAttribute(
        AttributeSyntax attribute,
        SemanticModel model,
        CancellationToken token
    )
    {
        if (
            attribute.ArgumentList is not { Arguments: { Count: >= 2 } arguments }
            || model.GetSymbolInfo(attribute, token).Symbol?.ContainingType is not { } type
            || !Suppresses(type)
            || model.GetConstantValue(arguments[1].Expression, token).Value is not string checkId
        )
            return null;

        var colon = checkId.IndexOf(':');
        var id = (colon < 0 ? checkId : checkId.Substring(0, colon)).Trim();
        return Guarded.Contains(id)
            ? new Suppression($"[{type.Name}]", id, LocationInfo.From(attribute.GetLocation()))
            : null;
    }

    static bool Suppresses(INamedTypeSymbol attribute) =>
        attribute.IsDefinition("System.Diagnostics.CodeAnalysis.SuppressMessageAttribute")
        || attribute.IsDefinition(
            "System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessageAttribute"
        );

    static EquatableArray<Suppression> OfPragmas(CompilationUnitSyntax root)
    {
        var found = ImmutableArray.CreateBuilder<Suppression>();
        for (
            var directive = root.GetFirstDirective();
            directive is not null;
            directive = directive.GetNextDirective()
        )
        {
            if (
                directive is not PragmaWarningDirectiveTriviaSyntax pragma
                || !pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword)
            )
                continue;
            foreach (var code in pragma.ErrorCodes)
                if (
                    code is IdentifierNameSyntax { Identifier.ValueText: var id }
                    && Guarded.Contains(id)
                )
                    found.Add(
                        new Suppression(
                            "'#pragma warning disable'",
                            id,
                            LocationInfo.From(code.GetLocation())
                        )
                    );
        }
        return new(found.ToImmutable());
    }

    static EquatableArray<Suppression> OfOptions(Compilation compilation, CancellationToken token)
    {
        var options = compilation.Options;
        var found = ImmutableArray.CreateBuilder<Suppression>();
        foreach (var id in Guarded)
        {
            if (
                options.SpecificDiagnosticOptions.TryGetValue(id, out var project)
                && Lowers(project)
            )
                found.Add(new Suppression("NoWarn or a ruleset", id, null));
            if (options.SyntaxTreeOptionsProvider is not { } provider)
                continue;
            if (provider.TryGetGlobalDiagnosticValue(id, token, out var global) && Lowers(global))
                found.Add(new Suppression("A global config severity", id, null));
            foreach (var tree in compilation.SyntaxTrees)
                if (provider.TryGetDiagnosticValue(tree, id, token, out var local) && Lowers(local))
                {
                    found.Add(
                        new Suppression(
                            "An .editorconfig severity",
                            id,
                            new LocationInfo(tree.FilePath, default, default)
                        )
                    );
                    break;
                }
        }
        found.Sort(static (a, b) => string.CompareOrdinal(a.How + a.Id, b.How + b.Id));
        return new(found.ToImmutable());
    }

    static bool Lowers(ReportDiagnostic severity) =>
        severity is not (ReportDiagnostic.Default or ReportDiagnostic.Error);

    static void Report(SourceProductionContext output, EquatableArray<Suppression> found)
    {
        foreach (var suppression in found.Items)
            Report(output, suppression);
    }

    static void Report(SourceProductionContext output, Suppression suppression) =>
        output.ReportDiagnostic(
            Diagnostic.Create(
                Suppressed,
                suppression.Location?.ToLocation() ?? Location.None,
                suppression.How,
                suppression.Id
            )
        );

    readonly record struct Suppression(string How, string Id, LocationInfo? Location);
}
