using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>In a packable assembly that can reach the user-code seam, calls what an app's code does only through it,
/// so a throw in it goes to <c>OnFault</c> instead of unwinding the framework mid-change: a <c>[UserCode]</c> method, or a
/// delegate returning nothing that a field, property, event or local holds, is called inside a <c>try</c> whose catch claims its fault with
/// <c>UserCode.Claim</c>, inside a
/// lambda <c>UserCode.Run</c> takes, or in render code, which the render's own seam covers (TRL3023); a call in a lambda
/// or local function is judged by that function alone, since it may run after the code around it. Every method
/// returning nothing that an app can implement or override carries <c>[UserCode]</c>, or <c>[Trusted]</c> on it or its
/// type (TRL3024). A query, which returns a value, is trusted.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UserCodeAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unguarded = Descriptors.Correctness(
        "TRL3023",
        "User code is called outside the user-code seam",
        "'{0}' is an app's code; call it inside a try whose filter is UserCode.Claim, or through UserCode.Run, so a throw in it reaches OnFault rather than unwinding the framework"
    );

    static readonly DiagnosticDescriptor Unmarked = Descriptors.Correctness(
        "TRL3024",
        "An app-implemented member isn't marked as user code",
        "'{0}' is an app's to implement or override; mark it [UserCode], or make it sealed or internal"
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
                compilation.GetTypeByMetadataName(MetadataNames.UserCodeAttribute)
                    is not { } attribute
                || compilation.GetTypeByMetadataName(MetadataNames.UserCode) is not { } seam
                || !compilation.IsSymbolAccessibleWithin(attribute, compilation.Assembly)
                || !compilation.IsSymbolAccessibleWithin(seam, compilation.Assembly)
            )
                return;
            var types = new Types(
                attribute,
                seam,
                UiCore.From(compilation),
                compilation.GetTypeByMetadataName(MetadataNames.TrustedAttribute),
                compilation.GetTypeByMetadataName(MetadataNames.HeldFault)
            );
            start.RegisterOperationAction(c => Invoked(c, types), OperationKind.Invocation);
            start.RegisterSymbolAction(c => Declared(c, types), SymbolKind.Method);
        });
    }

    sealed record Types(
        INamedTypeSymbol Attribute,
        INamedTypeSymbol Seam,
        UiCore? Core,
        INamedTypeSymbol? Trusted,
        INamedTypeSymbol? Held
    );

    static void Invoked(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        ISymbol? user = null;
        if (method.MethodKind == MethodKind.DelegateInvoke)
            user = method.ReturnsVoid ? HeldIn(invocation.Instance) : null;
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
    static ISymbol? HeldIn(IOperation? target)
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
        return UiCore.WithoutConversions(target) switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } } => null,
            IFieldReferenceOperation f => f.Field,
            IPropertyReferenceOperation p => p.Property,
            IEventReferenceOperation e => e.Event,
            ILocalReferenceOperation l => l.Local,
            IArrayElementReferenceOperation a => HeldIn(a.ArrayReference),
            IInlineArrayAccessOperation a => HeldIn(a.Instance),
            _ => null,
        };
    }

    static bool IsUserCode(IMethodSymbol method, Types types)
    {
        for (IMethodSymbol? over = method; over is not null; over = over.OverriddenMethod)
            if (
                Has(over, types.Attribute)
                || over.AssociatedSymbol is { } owner && Has(owner, types.Attribute)
            )
                return true;
        return false;
    }

    static bool Has(ISymbol symbol, INamedTypeSymbol? attribute)
    {
        if (attribute is null)
            return false;
        foreach (var data in symbol.GetAttributes())
            if (SymbolEqualityComparer.Default.Equals(data.AttributeClass, attribute))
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
            switch (parent)
            {
                case IAnonymousFunctionOperation lambda:
                    return UiCore.ArgumentOf(lambda) is { Parent: IInvocationOperation run }
                            && SymbolEqualityComparer.Default.Equals(
                                run.TargetMethod.ContainingType,
                                types.Seam
                            )
                        || Renders(lambda.Symbol, types.Core);
                case ILocalFunctionOperation local:
                    return Renders(local.Symbol, types.Core);
            }
        }
        return Renders(container, types.Core);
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

    static bool Renders(ISymbol container, UiCore? core) =>
        core is not null && container is IMethodSymbol method && core.TakesUi(method);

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
            || method.Locations.FirstOrDefault(l => l.IsInSource) is not { } location
        )
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(
                Unmarked,
                location,
                method.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)
            )
        );
    }

    static bool Trusts(IMethodSymbol method, Types types)
    {
        if (Has(method, types.Trusted))
            return true;
        for (var at = method.ContainingType; at is not null; at = at.BaseType)
            if (Has(at, types.Trusted))
                return true;
        return false;
    }

    static bool Overridable(IMethodSymbol method) =>
        method.ContainingType.TypeKind == TypeKind.Interface && !method.IsStatic
        || method.IsAbstract
        || method.IsVirtual && !method.IsSealed;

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
}
