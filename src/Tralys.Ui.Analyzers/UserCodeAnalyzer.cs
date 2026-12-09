using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>In a packable assembly that can reach the user-code seam, calls what an app's code does only through it, so
/// a throw in it goes to <c>OnFault</c> instead of unwinding the framework mid-change: a <c>[UserCode]</c> method, or a
/// delegate returning nothing that a field, property, event, local or captured primary-constructor parameter holds,
/// alone, in an array or an inline array, and seen through a cast, <c>Unsafe.As</c>, <c>?.</c> or any operand of
/// <c>??</c>, <c>?:</c> or a <c>switch</c> expression, is called inside a <c>try</c> whose catch claims its fault with
/// <c>UserCode.Claim</c>, inside a lambda <c>UserCode.Run</c> takes, or in render code, which the render's own seam
/// covers (TRL3023); a call in a lambda or local function is judged by that function alone, since it may run after the
/// code around it. Such a delegate handed, as an argument or as the receiver of an extension block member, to a method
/// of the same compilation that calls that parameter outside the seam, directly or through the methods it hands it on
/// to, is reported where it is handed over, naming those methods: only calls reach, as on the frame path, so a lambda
/// or a delegate carries none, and a call through an interface or a virtual member reaches only that member's own
/// body. Every method returning nothing that an app can implement or override carries <c>[UserCode]</c>, or
/// <c>[Trusted]</c> on it or its type (TRL3024). A query, which returns a value, is trusted.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class UserCodeAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unguarded = Descriptors.Correctness(
        "TRL3023",
        "User code is called outside the user-code seam",
        "'{0}' is an app's code; call it inside a try whose filter is UserCode.Claim, or through UserCode.Run, so a throw in it reaches OnFault rather than unwinding the framework"
    );

    static readonly DiagnosticDescriptor Handed = Descriptors.Correctness(
        "TRL3023",
        "User code is called outside the user-code seam",
        "'{0}' is an app's code, which {1} calls; hand it over or call it inside a try whose filter is UserCode.Claim, or through UserCode.Run, so a throw in it reaches OnFault rather than unwinding the framework",
        compilationEnd: true
    );

    static readonly DiagnosticDescriptor Unmarked = Descriptors.Correctness(
        "TRL3024",
        "An app-implemented member isn't marked as user code",
        "'{0}' is an app's to implement or override; mark it [UserCode], or make it sealed or internal"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unguarded, Handed, Unmarked];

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
                compilation.GetTypeByMetadataName(MetadataNames.HeldFault),
                compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.Unsafe")
            );
            var reach = new Reach(compilation.Assembly, types);
            start.RegisterOperationAction(c => Invoked(c, types), OperationKind.Invocation);
            start.RegisterOperationAction(
                reach.Add,
                OperationKind.Invocation,
                OperationKind.ObjectCreation
            );
            start.RegisterSymbolAction(c => Declared(c, types), SymbolKind.Method);
            start.RegisterCompilationEndAction(reach.Report);
        });
    }

    sealed record Types(
        INamedTypeSymbol Attribute,
        INamedTypeSymbol Seam,
        UiCore? Core,
        INamedTypeSymbol? Trusted,
        INamedTypeSymbol? Held,
        INamedTypeSymbol? Unsafe
    );

    static void Invoked(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        ISymbol? user = null;
        if (method.MethodKind == MethodKind.DelegateInvoke)
            user = method.ReturnsVoid
                ? HeldIn(invocation.Instance, context.ContainingSymbol, types)
                : null;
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

    static ISymbol? HeldIn(IOperation? target, ISymbol container, Types types)
    {
        foreach (var holder in Holders(target, types))
            if (Held(holder, container) is { } held)
                return held;
        return null;
    }

    // A parameter's delegate is its caller's unless a primary constructor keeps it; a static readonly field's is ours.
    static ISymbol? Held(IOperation holder, ISymbol container) =>
        holder switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } } => null,
            IFieldReferenceOperation f => f.Field,
            IPropertyReferenceOperation p => p.Property,
            IEventReferenceOperation e => e.Event,
            ILocalReferenceOperation l => l.Local,
            IParameterReferenceOperation p when Captured(p.Parameter, container) => p.Parameter,
            _ => null,
        };

    static IEnumerable<IParameterSymbol> HandedIn(
        IOperation? target,
        ISymbol container,
        Types types
    )
    {
        foreach (var holder in Holders(target, types))
            if (holder is IParameterReferenceOperation p && !Captured(p.Parameter, container))
                yield return p.Parameter;
    }

    static IEnumerable<IOperation> Holders(IOperation? target, Types types)
    {
        while (true)
        {
            switch (target)
            {
                case null:
                    return [];
                case IConditionalAccessInstanceOperation instance:
                    target = Accessed(instance);
                    break;
                case IConditionalAccessOperation access:
                    target = access.WhenNotNull;
                    break;
                case IConversionOperation conversion:
                    target = conversion.Operand;
                    break;
                case IInvocationOperation { Arguments.Length: 1 } cast
                    when cast.TargetMethod.Name == "As"
                        && SymbolEqualityComparer.Default.Equals(
                            cast.TargetMethod.ContainingType,
                            types.Unsafe
                        ):
                    target = cast.Arguments[0].Value;
                    break;
                case IArrayElementReferenceOperation element:
                    target = element.ArrayReference;
                    break;
                case IInlineArrayAccessOperation element:
                    target = element.Instance;
                    break;
                case ICoalesceOperation coalesce:
                    return Holders(coalesce.Value, types).Concat(Holders(coalesce.WhenNull, types));
                case IConditionalOperation choice:
                    return Holders(choice.WhenTrue, types).Concat(Holders(choice.WhenFalse, types));
                case ISwitchExpressionOperation choice:
                    return choice.Arms.SelectMany(arm => Holders(arm.Value, types));
                default:
                    return [target];
            }
        }
    }

    static IOperation? Accessed(IConditionalAccessInstanceOperation instance)
    {
        for (
            IOperation? at = instance, parent = instance.Parent;
            parent is not null;
            at = parent, parent = parent.Parent
        )
        {
            if (parent is IConditionalAccessOperation access && access.WhenNotNull == at)
                return access.Operation;
        }
        return null;
    }

    static bool Captured(IParameterSymbol parameter, ISymbol container) =>
        container is IMethodSymbol method
        && !SymbolEqualityComparer.Default.Equals(method, parameter.ContainingSymbol)
        && UiCore.OfPrimaryConstructor(parameter);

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
