using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>In a packable assembly that can reach the user-code seam, calls what an app's code does only through it, so
/// a throw in it goes to <c>OnFault</c> instead of unwinding the framework mid-change: a <c>[UserCode]</c> method or
/// accessor, however the code calls it, or a delegate returning nothing that a field, property, event, local or captured
/// primary-constructor parameter holds, alone, in an array or an inline array, or that a method group over a
/// <c>[UserCode]</c> method makes, and seen through a cast, <c>Unsafe.As</c>, <c>?.</c>, an assignment, a delegate made
/// from it, as <c>new Action(d)</c>, the method group <c>d.Invoke</c>, either side of <c>+</c> or the left of <c>-</c>
/// make, or any operand of <c>??</c>, <c>?:</c> or a <c>switch</c> expression, is called inside a <c>try</c> whose catch
/// claims its fault with <c>UserCode.Claim</c>, inside a lambda <c>UserCode.Run</c> takes, or in render code, which the
/// render's own seam covers (TRL3023); a call in a lambda or local function is judged by that function alone, since it
/// may run after the code around it. Such a delegate handed, as an argument, an operand, the value set or the receiver
/// of an extension block member, to a method, accessor, operator or conversion of the same compilation that calls that
/// parameter outside the seam, directly or through the members it hands it on to, is reported where it is handed over,
/// naming those members: a call is what the frame path counts as one, and only calls reach, so a lambda or a delegate
/// carries none, and a call through an interface or a virtual member reaches only that member's own body. Every method,
/// accessor or operator, of whatever kind, that an app can implement or override carries <c>[UserCode]</c> on it, its
/// property or its event, as TRL3023 holds a call to any of them to the seam, or <c>[Trusted]</c> on it, its property,
/// its event or its type, for one the framework calls raw by design (TRL3024); an override of <c>object</c>'s own
/// members is trusted.</summary>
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
        "'{0}' is an app's to implement or override; mark it [UserCode], [Trusted] if the framework calls it raw by design, or make it sealed or internal"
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
            var calls = new Calls(compilation);
            var reach = new Reach(compilation.Assembly, types);
            start.RegisterOperationBlockAction(c => Analyze(c, calls, reach, types));
            start.RegisterSymbolAction(
                c => Declared(c, types),
                SymbolKind.Method,
                SymbolKind.Event
            );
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

    static void Analyze(
        OperationBlockAnalysisContext context,
        Calls calls,
        Reach reach,
        Types types
    )
    {
        var container = context.OwningSymbol;
        var pending = new Stack<IOperation>(context.OperationBlocks);
        while (pending.Count > 0)
        {
            var operation = pending.Pop();
            if (operation is IAttributeOperation or INameOfOperation)
                continue;
            foreach (var child in operation.ChildOperations)
                pending.Push(child);
            ISymbol? function = null;
            var reported = false;
            foreach (var call in calls.Of(operation))
            {
                if (function is null)
                {
                    if (Guarded(operation, container, types))
                        break;
                    function = Reach.Function(operation, container);
                }
                if (!reported && User(call, container, types) is { } user)
                {
                    reported = true;
                    context.ReportDiagnostic(
                        Diagnostic.Create(
                            Unguarded,
                            operation.Syntax.GetLocation(),
                            user.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)
                        )
                    );
                }
                reach.Add(function, call, operation, container);
            }
        }
    }

    static ISymbol? User(Call call, ISymbol container, Types types)
    {
        if (call.Method.MethodKind != MethodKind.DelegateInvoke)
            return IsUserCode(call.Method, types) ? call.Method : null;
        return call.Method.ReturnsVoid ? HeldIn(call.Receiver, container, types) : null;
    }

    static ISymbol? HeldIn(IOperation? target, ISymbol container, Types types)
    {
        foreach (var holder in Holders(target, types))
            if (Held(holder, container, types) is { } held)
                return held;
        return null;
    }

    // A parameter's delegate is its caller's unless a primary constructor keeps it; a static readonly field's is ours.
    static ISymbol? Held(IOperation holder, ISymbol container, Types types) =>
        holder switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } } => null,
            IFieldReferenceOperation f => f.Field,
            IPropertyReferenceOperation p => p.Property,
            IEventReferenceOperation e => e.Event,
            ILocalReferenceOperation l => l.Local,
            IParameterReferenceOperation p when Captured(p.Parameter, container) => p.Parameter,
            IMethodReferenceOperation m when IsUserCode(m.Method, types) => m.Method,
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
                case IDelegateCreationOperation creation:
                    target = creation.Target;
                    break;
                case IMethodReferenceOperation
                {
                    Method.MethodKind: MethodKind.DelegateInvoke
                } invoke:
                    target = invoke.Instance;
                    break;
                case ISimpleAssignmentOperation assignment:
                    target = assignment.Value;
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
                case ICoalesceAssignmentOperation coalesce:
                    return Holders(coalesce.Target, types).Concat(Holders(coalesce.Value, types));
                case IBinaryOperation
                {
                    OperatorMethod: null,
                    Type.TypeKind: TypeKind.Delegate
                } combined:
                    return Combined(
                        combined.OperatorKind,
                        combined.LeftOperand,
                        combined.RightOperand,
                        types
                    );
                case ICompoundAssignmentOperation
                {
                    OperatorMethod: null,
                    Type.TypeKind: TypeKind.Delegate,
                } combined:
                    return Combined(combined.OperatorKind, combined.Target, combined.Value, types);
                case IConditionalOperation choice:
                    return Holders(choice.WhenTrue, types).Concat(Holders(choice.WhenFalse, types));
                case ISwitchExpressionOperation choice:
                    return choice.Arms.SelectMany(arm => Holders(arm.Value, types));
                default:
                    return [target];
            }
        }
    }

    // A delegate less another still runs the first's own.
    static IEnumerable<IOperation> Combined(
        BinaryOperatorKind kind,
        IOperation left,
        IOperation right,
        Types types
    ) =>
        kind == BinaryOperatorKind.Subtract
            ? Holders(left, types)
            : Holders(left, types).Concat(Holders(right, types));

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
        // A field-like event's accessors are implicit and share one mark, so the event stands for both.
        var method = context.Symbol switch
        {
            IMethodSymbol { IsImplicitlyDeclared: false } declared => declared,
            IEventSymbol { AddMethod: { IsImplicitlyDeclared: true } add } => add,
            _ => null,
        };
        if (
            method is null
            || !Visible(method)
            || !Overridable(method)
            || IsUserCode(method, types)
            || Trusts(method, types)
            || context.Symbol.Locations.FirstOrDefault(l => l.IsInSource) is not { } location
        )
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(
                Unmarked,
                location,
                context.Symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)
            )
        );
    }

    static bool Trusts(IMethodSymbol method, Types types)
    {
        for (var over = method; over is not null; over = over.OverriddenMethod)
            if (over.ContainingType.SpecialType == SpecialType.System_Object)
                return true;
        if (
            Has(method, types.Trusted)
            || method.AssociatedSymbol is { } owner && Has(owner, types.Trusted)
        )
            return true;
        for (var at = method.ContainingType; at is not null; at = at.BaseType)
            if (Has(at, types.Trusted))
                return true;
        return false;
    }

    static bool Overridable(IMethodSymbol method) =>
        (method.IsAbstract || method.IsVirtual && !method.IsSealed)
        && Derivable(method.ContainingType);

    static bool Derivable(INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Interface
        || type.InstanceConstructors.Any(constructor => Visible(constructor));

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
