using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Keeps a pooled object, a <c>UiModel</c> above all, from outliving the mount it serves: a callback over
/// it is built on each access, never kept (TRL3017); nothing pools it by hand (TRL3018); a model comes only from
/// <c>ui.Model</c> (TRL3019); it subscribes in <c>Mounted</c>, not its constructor (TRL3020); and a tick is posted
/// as a <c>Callback</c>, which checks its generation, rather than with it as the state (TRL3021).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PooledModelAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Kept = Descriptors.Correctness(
        "TRL3017",
        "A pooled type keeps a callback over itself",
        "'{0}' keeps a callback over itself, which serves whatever it is reused for next; build it on each access, as a property"
    );

    static readonly DiagnosticDescriptor HandPooled = Descriptors.Correctness(
        "TRL3018",
        "A pooled type is pooled by hand",
        "'{0}' keeps '{1}' in a static, as a pool of its own; take it from ui.Model, which pools it"
    );

    static readonly DiagnosticDescriptor Made = Descriptors.Correctness(
        "TRL3019",
        "A UiModel is made outside ui.Model",
        "'{0}' is a UiModel, which only ui.Model makes; take it from ui.Model<{0}>()"
    );

    static readonly DiagnosticDescriptor Subscribed = Descriptors.Correctness(
        "TRL3020",
        "A UiModel subscribes in its constructor",
        "'{0}' subscribes in its constructor, which runs once for every mount it will serve; subscribe in Mounted and undo it in Unmounted"
    );

    static readonly DiagnosticDescriptor Posted = Descriptors.Correctness(
        "TRL3021",
        "A pooled object is posted as a tick's state",
        "'{0}' is pooled, so a tick posted with it serves whatever it is reused for next; post Callback.Of(…) instead"
    );

    static readonly string[] Holders =
    [
        "Tralys.Ui.Callback",
        "Tralys.Ui.Callback`1",
        "Tralys.Ui.Handler`1",
        "Tralys.Ui.Slot",
        "Tralys.Ui.Slot`1",
    ];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Kept, HandPooled, Made, Subscribed, Posted];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var compilation = start.Compilation;
            if (
                compilation.GetTypeByMetadataName("Tralys.Ui.Pooled") is not { } pooled
                || compilation.GetTypeByMetadataName("Tralys.Ui.UiModel") is not { } model
                || compilation.GetTypeByMetadataName("Tralys.Ui.Ui") is not { } ui
            )
                return;
            var holders = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(
                SymbolEqualityComparer.Default
            );
            foreach (var name in Holders)
                if (compilation.GetTypeByMetadataName(name) is { } holder)
                    holders.Add(holder);
            var dispatchers = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(
                SymbolEqualityComparer.Default
            );
            foreach (var name in (string[])["Tralys.Ui.Dispatcher", "Tralys.Ui.Mvvm.IUiDispatcher"])
                if (compilation.GetTypeByMetadataName(name) is { } dispatcher)
                    dispatchers.Add(dispatcher);
            var types = new Types(
                pooled,
                model,
                ui,
                holders.ToImmutable(),
                dispatchers.ToImmutable()
            );
            start.RegisterOperationAction(c => Invoked(c, types), OperationKind.Invocation);
            start.RegisterOperationAction(
                c => Created(c, types),
                OperationKind.ObjectCreation,
                OperationKind.TypeParameterObjectCreation
            );
            start.RegisterOperationAction(c => EventAdded(c, types), OperationKind.EventAssignment);
            start.RegisterSymbolAction(c => FieldDeclared(c, types), SymbolKind.Field);
        });
    }

    sealed record Types(
        INamedTypeSymbol Pooled,
        INamedTypeSymbol Model,
        INamedTypeSymbol Ui,
        ImmutableHashSet<INamedTypeSymbol> Holders,
        ImmutableHashSet<INamedTypeSymbol> Dispatchers
    );

    static void Invoked(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.ContainingType?.OriginalDefinition is not { } owner)
            return;
        if (method.Name == "Of" && types.Holders.Contains(owner))
            CallbackMade(context, invocation, types);
        else if (
            method.Name == "Post"
            && method.TypeArguments.Length == 1
            && IsDispatcher(owner, types)
        )
            TickPosted(context, invocation, types);
        else if (method.Name == "Subscribe" && InModelSetup(context, types) is { } model)
            context.ReportDiagnostic(
                Diagnostic.Create(Subscribed, invocation.Syntax.GetLocation(), model.Name)
            );
    }

    static void CallbackMade(
        OperationAnalysisContext context,
        IInvocationOperation invocation,
        Types types
    )
    {
        if (context.ContainingSymbol.ContainingType is not { } type || !Derives(type, types.Pooled))
            return;
        var overSelf = false;
        foreach (var argument in invocation.Arguments)
            if (Unwrap(argument.Value) is IInstanceReferenceOperation)
                overSelf = true;
        if (!overSelf)
            return;
        if (!InSetup(context) && !StoredInField(invocation))
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(Kept, invocation.Syntax.GetLocation(), type.Name)
        );
    }

    static void TickPosted(
        OperationAnalysisContext context,
        IInvocationOperation invocation,
        Types types
    )
    {
        var state = invocation.TargetMethod.TypeArguments[0];
        if (!Derives(state, types.Pooled))
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(Posted, invocation.Syntax.GetLocation(), state.Name)
        );
    }

    static void Created(OperationAnalysisContext context, Types types)
    {
        var type = context.Operation.Type;
        if (type is null || !Derives(type, types.Model))
            return;
        if (
            SymbolEqualityComparer.Default.Equals(context.ContainingSymbol.ContainingType, types.Ui)
        )
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(Made, context.Operation.Syntax.GetLocation(), type.Name)
        );
    }

    static void EventAdded(OperationAnalysisContext context, Types types)
    {
        if (
            ((IEventAssignmentOperation)context.Operation).Adds
            && InModelSetup(context, types) is { } model
        )
            context.ReportDiagnostic(
                Diagnostic.Create(Subscribed, context.Operation.Syntax.GetLocation(), model.Name)
            );
    }

    static void FieldDeclared(SymbolAnalysisContext context, Types types)
    {
        var field = (IFieldSymbol)context.Symbol;
        if (!field.IsStatic || PooledIn(field.Type, types.Pooled) is not { } kept)
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(HandPooled, field.Locations[0], field.ContainingType.Name, kept.Name)
        );
    }

    static ITypeSymbol? PooledIn(ITypeSymbol type, INamedTypeSymbol pooled)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return Concrete(array.ElementType, pooled) ?? PooledIn(array.ElementType, pooled);
            case INamedTypeSymbol { IsGenericType: true } named:
                foreach (var argument in named.TypeArguments)
                    if ((Concrete(argument, pooled) ?? PooledIn(argument, pooled)) is { } found)
                        return found;
                return null;
            default:
                return null;
        }
    }

    static ITypeSymbol? Concrete(ITypeSymbol type, INamedTypeSymbol pooled) =>
        type is not ITypeParameterSymbol && Derives(type, pooled) ? type : null;

    static INamedTypeSymbol? InModelSetup(OperationAnalysisContext context, Types types) =>
        InSetup(context)
        && context.ContainingSymbol.ContainingType is { } type
        && Derives(type, types.Model)
            ? type
            : null;

    static bool InSetup(OperationAnalysisContext context) =>
        context.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor }
        || context.ContainingSymbol is IFieldSymbol
        || context.ContainingSymbol is IPropertySymbol && InInitializer(context.Operation);

    static bool InInitializer(IOperation operation)
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
            if (at is IPropertyInitializerOperation or IFieldInitializerOperation)
                return true;
        return false;
    }

    static bool StoredInField(IOperation operation)
    {
        var at = operation.Parent;
        while (at is IConversionOperation)
            at = at.Parent;
        return at is ISimpleAssignmentOperation { Target: IFieldReferenceOperation };
    }

    static IOperation Unwrap(IOperation operation)
    {
        while (operation is IConversionOperation conversion)
            operation = conversion.Operand;
        return operation;
    }

    static bool IsDispatcher(INamedTypeSymbol owner, Types types)
    {
        if (types.Dispatchers.Contains(owner))
            return true;
        foreach (var implemented in owner.AllInterfaces)
            if (types.Dispatchers.Contains(implemented.OriginalDefinition))
                return true;
        return false;
    }

    static bool Derives(ITypeSymbol type, INamedTypeSymbol baseType)
    {
        if (type is ITypeParameterSymbol parameter)
        {
            foreach (var constraint in parameter.ConstraintTypes)
                if (Derives(constraint, baseType))
                    return true;
            return false;
        }
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
            if (SymbolEqualityComparer.Default.Equals(at.OriginalDefinition, baseType))
                return true;
        return false;
    }
}
