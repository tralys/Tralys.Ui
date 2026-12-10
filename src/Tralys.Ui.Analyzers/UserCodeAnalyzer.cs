using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>In a packable library that can reach the user-code seam, calls what an app's code does only through it,
/// so a throw in it goes to <c>OnFault</c> instead of unwinding the framework mid-change. A <c>[UserCode]</c> method or
/// accessor, however the code calls it, is called inside a <c>try</c> whose catch claims its fault with
/// <c>UserCode.Claim</c>, inside a lambda <c>UserCode.Run</c> takes, or in render code, which the render's own seam
/// covers (TRL3023); a call in a lambda or local function is judged by that function alone, since it may run after the
/// code around it. Every method, accessor or operator that an app can implement or override carries
/// <c>[UserCode]</c> on it, its property or its event, or <c>[Trusted]</c> on it, its property, its event or its type,
/// for one the framework calls raw by design (TRL3024); an override of <c>object</c>'s own members is trusted. An app's
/// delegate is kept only in a <c>[Seam]</c> type, which calls it through the seam: elsewhere a delegate parameter is
/// only called, compared or handed on to a delegate parameter of Tralys code, and no member an app can set or override
/// carries a raw delegate (TRL3028); nothing turns a value back into a delegate (TRL3029); and an event's handlers are
/// read only to hand them to the seam (TRL3030). A packable library that references the seam but can't reach it is
/// reported (TRL3031).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class UserCodeAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unguarded = Descriptors.Correctness(
        "TRL3023",
        "User code is called outside the user-code seam",
        "'{0}' is an app's code; call it inside a try whose filter is UserCode.Claim, or through UserCode.Run, so a throw in it reaches OnFault rather than unwinding the framework"
    );

    static readonly DiagnosticDescriptor Unmarked = Descriptors.Correctness(
        "TRL3024",
        "An app-implemented member isn't marked as user code",
        "'{0}' is an app's to implement or override; mark it [UserCode], [Trusted] if the framework calls it raw by design, or make it sealed or internal"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unguarded, Unmarked, Kept, Taken, Recovered, Read, Unreached];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!Set(options, "build_property.IsPackable"))
                return;
            var compilation = start.Compilation;
            if (
                compilation.GetTypeByMetadataName(MetadataNames.UserCodeAttribute)
                    is not { } attribute
                || compilation.GetTypeByMetadataName(MetadataNames.UserCode) is not { } seam
            )
                return;
            if (
                !compilation.IsSymbolAccessibleWithin(attribute, compilation.Assembly)
                || !compilation.IsSymbolAccessibleWithin(seam, compilation.Assembly)
            )
            {
                if (!Set(options, "build_property.PackAsTool"))
                    start.RegisterCompilationEndAction(end =>
                        end.ReportDiagnostic(
                            Diagnostic.Create(Unreached, Location.None, compilation.AssemblyName)
                        )
                    );
                return;
            }
            var types = new Types(
                attribute,
                seam,
                UiCore.From(compilation),
                compilation.GetTypeByMetadataName(MetadataNames.TrustedAttribute),
                compilation.GetTypeByMetadataName(MetadataNames.HeldFault),
                compilation.GetTypeByMetadataName(MetadataNames.SeamAttribute),
                compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.Unsafe"),
                compilation.Assembly
            );
            var calls = new Calls(compilation);
            start.RegisterOperationBlockAction(c => Analyze(c, calls, types));
            start.RegisterSymbolAction(
                c => Declared(c, types),
                SymbolKind.Method,
                SymbolKind.Event
            );
            RegisterKept(start, types);
        });
    }

    static bool Set(AnalyzerConfigOptions options, string property) =>
        options.TryGetValue(property, out var value)
        && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    sealed record Types(
        INamedTypeSymbol Attribute,
        INamedTypeSymbol Seam,
        UiCore? Core,
        INamedTypeSymbol? Trusted,
        INamedTypeSymbol? Held,
        INamedTypeSymbol? Holder,
        INamedTypeSymbol? Unsafe,
        IAssemblySymbol Assembly
    );

    static void Analyze(OperationBlockAnalysisContext context, Calls calls, Types types)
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
            var guarded = (bool?)null;
            foreach (var call in calls.Of(operation))
            {
                if (call.Method.MethodKind == MethodKind.DelegateInvoke)
                    continue;
                if (!IsUserCode(call.Method, types))
                    continue;
                guarded ??= Guarded(operation, container, types);
                if (guarded.Value)
                    break;
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        Unguarded,
                        operation.Syntax.GetLocation(),
                        call.Method.ToDisplayString(
                            SymbolDisplayFormat.CSharpShortErrorMessageFormat
                        )
                    )
                );
                break;
            }
        }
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
