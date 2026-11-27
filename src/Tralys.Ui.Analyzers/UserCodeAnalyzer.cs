using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>In a packable Tralys assembly, calls what an app's code does only through the user-code seam, so a throw
/// in it goes to <c>OnFault</c> instead of unwinding the framework mid-change: a <c>[UserCode]</c> method, or a
/// delegate returning nothing that a field, property, event or local holds, is called inside a <c>try</c> whose catch claims its fault with
/// <c>UserCode.Claim</c>, inside a
/// lambda <c>UserCode.Run</c> takes, or in render code, which the render's own seam covers (TRL3023). Every method
/// returning nothing that an app can implement or override carries <c>[UserCode]</c>, or <c>[Trusted]</c> on it or its
/// type (TRL3024). A query, which returns a value, is trusted.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UserCodeAnalyzer : DiagnosticAnalyzer
{
    const string Attribute = "Tralys.Ui.UserCodeAttribute";
    const string Trust = "Tralys.Ui.TrustedAttribute";

    static readonly DiagnosticDescriptor Unguarded = Descriptors.Correctness(
        "TRL3023",
        "User code is called outside the user-code seam",
        "'{0}' is an app's code; call it inside a try whose filter is UserCode.Claim, or through UserCode.Run, so a throw in it reaches OnFault rather than unwinding the framework"
    );

    static readonly DiagnosticDescriptor Unmarked = Descriptors.Correctness(
        "TRL3024",
        "What an app implements or hands in isn't marked as user code",
        "'{0}' {1}; mark it [UserCode], or make it sealed or internal"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unguarded, Unmarked];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (
                !start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
                    "build_property.IsPackable",
                    out var packable
                ) || !string.Equals(packable, "true", StringComparison.OrdinalIgnoreCase)
            )
                return;
            var compilation = start.Compilation;
            if (
                compilation.GetTypeByMetadataName(Attribute) is not { } attribute
                || compilation.GetTypeByMetadataName("Tralys.Ui.Mvvm.UserCode") is not { } seam
            )
                return;
            var ui = compilation.GetTypeByMetadataName(UiShapes.Ui);
            var trusted = compilation.GetTypeByMetadataName(Trust);
            var held = compilation.GetTypeByMetadataName("Tralys.Ui.Mvvm.HeldFault");
            var types = new Types(attribute, seam, ui, trusted, held);
            start.RegisterOperationAction(c => Invoked(c, types), OperationKind.Invocation);
            start.RegisterSymbolAction(c => Declared(c, types), SymbolKind.Method);
        });
    }

    sealed record Types(
        INamedTypeSymbol Attribute,
        INamedTypeSymbol Seam,
        INamedTypeSymbol? Ui,
        INamedTypeSymbol? Trusted,
        INamedTypeSymbol? Held
    );

    static void Invoked(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        ISymbol? user = null;
        if (method.MethodKind == MethodKind.DelegateInvoke)
            user = method.ReturnsVoid ? HeldIn(invocation.Instance, types) : null;
        else if (IsUserCode(method, types))
            user = method;
        if (user is null || Guarded(invocation, context.ContainingSymbol, types))
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(
                Unguarded,
                invocation.Syntax.GetLocation(),
                user.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)
            )
        );
    }

    // A delegate a parameter holds goes back to the caller that handed it; one a static readonly field holds is the
    // framework's own. Any other stored delegate is one an app handed in earlier.
    static ISymbol? HeldIn(IOperation? target, Types types)
    {
        if (target is IConditionalAccessInstanceOperation)
        {
            for (var at = target.Parent; at is not null; at = at.Parent)
            {
                if (at is IConditionalAccessOperation access)
                {
                    target = access.Operation;
                    break;
                }
            }
        }
        while (target is IConversionOperation conversion)
            target = conversion.Operand;
        return target switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } } => null,
            IFieldReferenceOperation f => f.Field,
            IPropertyReferenceOperation p => p.Property,
            IEventReferenceOperation e => e.Event,
            ILocalReferenceOperation l => l.Local,
            _ => null,
        };
    }

    static bool IsUserCode(IMethodSymbol method, Types types)
    {
        if (Marked(method, types) || method.AssociatedSymbol is { } owner && Marked(owner, types))
            return true;
        for (var over = method.OverriddenMethod; over is not null; over = over.OverriddenMethod)
            if (Marked(over, types) || over.AssociatedSymbol is { } o && Marked(o, types))
                return true;
        return false;
    }

    static bool Marked(ISymbol symbol, Types types)
    {
        foreach (var attribute in symbol.GetAttributes())
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, types.Attribute))
                return true;
        return false;
    }

    static bool Guarded(IOperation operation, ISymbol container, Types types)
    {
        for (
            IOperation? at = operation, parent = operation.Parent;
            parent is not null;
            at = parent, parent = parent.Parent
        )
        {
            if (
                parent is ITryOperation tried
                && ReferenceEquals(tried.Body, at)
                && Claims(tried, types)
            )
                return true;
            if (
                parent is IAnonymousFunctionOperation lambda
                && lambda.Parent
                    is IDelegateCreationOperation
                    {
                        Parent: IArgumentOperation { Parent: IInvocationOperation run }
                    }
                && SymbolEqualityComparer.Default.Equals(
                    run.TargetMethod.ContainingType,
                    types.Seam
                )
            )
                return true;
        }
        return Renders(container, types);
    }

    static bool Claims(ITryOperation tried, Types types)
    {
        foreach (var handler in tried.Catches)
        {
            foreach (
                var call in (handler.Filter?.DescendantsAndSelf() ?? [])
                    .Concat(handler.Handler.Descendants())
                    .OfType<IInvocationOperation>()
            )
                if (Handles(call.TargetMethod, types))
                    return true;
        }
        return false;
    }

    static bool Handles(IMethodSymbol method, Types types) =>
        method.Name == "Claim"
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, types.Seam)
        || method.Name == "Hold"
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, types.Held);

    static bool Renders(ISymbol container, Types types)
    {
        if (types.Ui is null)
            return false;
        for (var at = container; at is not null; at = at.ContainingSymbol)
        {
            if (at is not IMethodSymbol method)
                break;
            foreach (var parameter in method.Parameters)
                if (SymbolEqualityComparer.Default.Equals(parameter.Type, types.Ui))
                    return true;
            if (method.MethodKind is not (MethodKind.AnonymousFunction or MethodKind.LocalFunction))
                break;
        }
        return false;
    }

    static void Declared(SymbolAnalysisContext context, Types types)
    {
        if (
            context.Symbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method
            || method.IsImplicitlyDeclared
            || !method.ReturnsVoid
            || !Visible(method)
            || !Overridable(method)
            || IsUserCode(method, types)
            || Trusts(method, types)
        )
            return;
        Report(context, method, "is an app's to implement or override");
    }

    static bool Trusts(IMethodSymbol method, Types types)
    {
        if (HasTrust(method, types))
            return true;
        for (var at = method.ContainingType; at is not null; at = at.BaseType)
            if (HasTrust(at, types))
                return true;
        return false;
    }

    static bool HasTrust(ISymbol symbol, Types types)
    {
        foreach (var attribute in symbol.GetAttributes())
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, types.Trusted))
                return true;
        return false;
    }

    static bool Overridable(ISymbol symbol) =>
        symbol.ContainingType.TypeKind == TypeKind.Interface
            && !symbol.IsStatic
            && symbol is not IFieldSymbol
        || symbol.IsAbstract
        || symbol.IsVirtual && !symbol.IsSealed;

    static bool Visible(ISymbol symbol)
    {
        for (var at = symbol; at is not null and not INamespaceSymbol; at = at.ContainingSymbol)
            if (
                at.DeclaredAccessibility
                is not (
                    Accessibility.Public
                    or Accessibility.Protected
                    or Accessibility.ProtectedOrInternal
                )
            )
                return false;
        return true;
    }

    static void Report(SymbolAnalysisContext context, ISymbol symbol, string what)
    {
        if (symbol.Locations.FirstOrDefault(l => l.IsInSource) is not { } location)
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(
                Unmarked,
                location,
                symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat),
                what
            )
        );
    }
}
