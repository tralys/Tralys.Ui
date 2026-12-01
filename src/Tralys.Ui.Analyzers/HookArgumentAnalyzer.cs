using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Checks the types hooks keep. A <c>State&lt;T&gt;</c>, a canvas's or custom layout's state and a
/// <c>Remember</c> or <c>Effect</c> dep are compared on every render, so each is <c>IEquatable&lt;T&gt;</c>, an enum
/// or a class (TRL3012). A kept value or dep holds formatted text only as a bare <c>TextValue</c>, the one shape a
/// hook copies out of the frame's text (TRL3026). Each hook marks the type parameters it keeps or compares with
/// <c>[Held]</c>, which these read.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HookArgumentAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unequatable = Descriptors.Correctness(
        "TRL3012",
        "A hook keeps a value it can only compare by boxing",
        "'{0}' is compared on every render; make '{1}' IEquatable<{1}>, an enum or a class, since comparing it otherwise boxes"
    );

    static readonly DiagnosticDescriptor NestedText = Descriptors.Correctness(
        "TRL3026",
        "A hook keeps text it can't copy",
        "'{0}' holds a TextValue inside it, which points into the frame's text until the hook copies it, and a hook copies only a bare TextValue; keep a string there, or pass the text as a value of its own"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unequatable, NestedText];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (UiCore.From(start.Compilation) is not { } core)
                return;
            start.RegisterOperationAction(c => Analyze(c, core), OperationKind.Invocation);
        });
    }

    static void Analyze(OperationAnalysisContext context, UiCore core)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!core.OnUi(invocation) || method.TypeArguments.IsEmpty)
            return;

        var parameters = method.OriginalDefinition.TypeParameters;
        for (var i = 0; i < parameters.Length; i++)
        {
            var holding = UiCore.HoldingOf(parameters[i]);
            if (holding == 0)
                continue;
            var type = method.TypeArguments[i];
            var at = invocation.Syntax.GetLocation();
            var compared = (holding & UiCore.Compared) != 0;
            if (compared && type.BoxedOnCompare() is { } boxed)
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        Unequatable,
                        at,
                        type.ToDisplayString(),
                        boxed.ToDisplayString()
                    )
                );
            if (
                (holding & UiCore.Kept) != 0
                && core.TextValue is { } text
                && Holds(type, text, compared, [])
            )
                context.ReportDiagnostic(Diagnostic.Create(NestedText, at, type.ToDisplayString()));
        }
    }

    // A bare TextValue is the hook's to copy; one inside a struct, or inside a record the hook compares, is not.
    static bool Holds(
        ITypeSymbol type,
        INamedTypeSymbol text,
        bool compared,
        HashSet<ITypeSymbol> seen
    )
    {
        if (SymbolEqualityComparer.Default.Equals(type, text))
            return false;
        return Contains(type, text, compared, seen);
    }

    static bool Contains(
        ITypeSymbol type,
        INamedTypeSymbol text,
        bool compared,
        HashSet<ITypeSymbol> seen
    )
    {
        if (SymbolEqualityComparer.Default.Equals(type, text))
            return true;
        if (
            type is not INamedTypeSymbol named
            || type is ITypeParameterSymbol
            || (type.IsReferenceType && !(compared && named.IsRecord))
            || type.SpecialType != SpecialType.None
            || !seen.Add(type)
        )
            return false;
        foreach (var member in named.GetMembers())
            if (
                member is IFieldSymbol { IsStatic: false, IsConst: false } field
                && Contains(field.Type, text, compared, seen)
            )
                return true;
        return false;
    }
}
