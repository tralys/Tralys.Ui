using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Keeps a pooled object, a <c>UiModel</c> above all, from outliving the mount it serves: a callback over
/// it is built on each access, never kept (TRL3017); nothing pools it by hand in a static (TRL3018); a model comes only
/// from <c>ui.Model</c> (TRL3019); it subscribes in <c>Mounted</c>, not its constructor (TRL3020); and a tick is posted
/// as a <c>Callback</c>, which checks its generation, rather than with it as the state (TRL3021). Outside the
/// assemblies Tralys.Ui shares its internals with, nothing else keeps a pooled object, a <c>Node</c> or a
/// <c>UiModel</c>, past the frame it was found in: no field, auto-property, hook value or dep holds one, since the
/// framework reuses it once it unmounts (TRL3022). A hook marks the type parameters it keeps with <c>[Held]</c>, which
/// this reads.</summary>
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

    static readonly DiagnosticDescriptor Outlives = Descriptors.Correctness(
        "TRL3022",
        "A pooled object is kept past its frame",
        "'{0}' keeps a '{1}', which the framework reuses once it unmounts, so this follows it into its next use; keep node.Handle for a node, and what a model holds rather than the model"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Kept, HandPooled, Made, Subscribed, Posted, Outlives];

    static readonly string[] CalledWith =
    [
        MetadataNames.CallbackOfT,
        MetadataNames.Handler,
        MetadataNames.SlotOfT,
        MetadataNames.CommandOfT,
    ];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (
                UiCore.From(start.Compilation) is not { } core
                || core.Pooled is not { } pooled
                || core.UiModel is not { } model
            )
                return;
            var types = new Types(
                core,
                pooled,
                model,
                !Shares(pooled.ContainingAssembly, start.Compilation.Assembly)
            );
            start.RegisterOperationAction(c => Invoked(c, types), OperationKind.Invocation);
            start.RegisterOperationAction(
                c => Created(c, types),
                OperationKind.ObjectCreation,
                OperationKind.TypeParameterObjectCreation
            );
            start.RegisterOperationAction(c => EventAdded(c, types), OperationKind.EventAssignment);
            start.RegisterSymbolAction(c => Declared(c, types), SymbolKind.NamedType);
        });
    }

    sealed record Types(
        UiCore Core,
        INamedTypeSymbol Pooled,
        INamedTypeSymbol Model,
        bool Outlives
    );

    static void Invoked(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.ContainingType?.OriginalDefinition is not { } owner)
            return;
        if (types.Core.IsHolderFactory(method))
            CallbackMade(context, invocation, types);
        else if (
            method.Name == "Post"
            && method.TypeArguments.Length == 1
            && IsDispatcher(owner, types.Core)
        )
            TickPosted(context, invocation, types);
        else if (method.Name == "Subscribe" && InModelSetup(context, types) is { } model)
            context.ReportDiagnostic(
                Diagnostic.Create(Subscribed, invocation.Syntax.GetLocation(), model.Name)
            );
        if (types.Outlives && types.Core.OnUi(invocation))
            HookKept(context, invocation, types);
    }

    static void CallbackMade(
        OperationAnalysisContext context,
        IInvocationOperation invocation,
        Types types
    )
    {
        if (
            context.ContainingSymbol.ContainingType is not { } type
            || !UiCore.Derives(type, types.Pooled)
        )
            return;
        var overSelf = false;
        foreach (var argument in invocation.Arguments)
            if (UiCore.WithoutConversions(argument.Value) is IInstanceReferenceOperation)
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
        if (!UiCore.Derives(state, types.Pooled))
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(Posted, invocation.Syntax.GetLocation(), state.Name)
        );
    }

    static void HookKept(
        OperationAnalysisContext context,
        IInvocationOperation invocation,
        Types types
    )
    {
        var method = invocation.TargetMethod;
        var parameters = method.OriginalDefinition.TypeParameters;
        for (var i = 0; i < parameters.Length; i++)
        {
            if (
                (UiCore.HoldingOf(parameters[i]) & UiCore.Kept) == 0
                || PooledIn(method.TypeArguments[i], types.Pooled, self: true) is not { } found
            )
                continue;
            context.ReportDiagnostic(
                Diagnostic.Create(
                    Outlives,
                    invocation.Syntax.GetLocation(),
                    "ui." + method.Name,
                    found.Name
                )
            );
            return;
        }
    }

    static void Created(OperationAnalysisContext context, Types types)
    {
        var type = context.Operation.Type;
        if (type is null || !UiCore.Derives(type, types.Model))
            return;
        if (
            SymbolEqualityComparer.Default.Equals(
                context.ContainingSymbol.ContainingType,
                types.Core.Ui
            )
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

    static void Declared(SymbolAnalysisContext context, Types types)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var member in type.GetMembers())
        {
            if (member is not IFieldSymbol { IsConst: false } field)
                continue;
            var named =
                (field.AssociatedSymbol as IPropertySymbol)?.PartialDefinitionPart
                ?? field.AssociatedSymbol
                ?? Captured(type, field)
                ?? field;
            if (named.Locations.FirstOrDefault(l => l.IsInSource) is not { } location)
                continue;
            if (field.IsStatic && PooledIn(field.Type, types.Pooled, self: false) is { } pool)
                context.ReportDiagnostic(
                    Diagnostic.Create(HandPooled, location, type.Name, pool.Name)
                );
            else if (types.Outlives && PooledIn(field.Type, types.Pooled, self: true) is { } found)
                context.ReportDiagnostic(
                    Diagnostic.Create(Outlives, location, named.Name, found.Name)
                );
        }
    }

    static ISymbol? Captured(INamedTypeSymbol type, IFieldSymbol field) =>
        field.IsImplicitlyDeclared && field.Locations.FirstOrDefault() is { } at
            ? type
                .InstanceConstructors.SelectMany(c => c.Parameters)
                .FirstOrDefault(p => p.Locations.Contains(at))
            : null;

    static ITypeSymbol? PooledIn(ITypeSymbol type, INamedTypeSymbol pooled, bool self)
    {
        if (type is ITypeParameterSymbol)
            return null;
        if (self && UiCore.Derives(type, pooled))
            return type;
        switch (type)
        {
            case IArrayTypeSymbol array:
                return PooledIn(array.ElementType, pooled, self: true);
            case INamedTypeSymbol { TypeKind: TypeKind.Delegate }:
                return null;
            case INamedTypeSymbol called when CalledWith.Any(name => called.IsDefinition(name)):
                return null;
            case INamedTypeSymbol { IsGenericType: true } generic:
                foreach (var argument in generic.TypeArguments)
                    if (PooledIn(argument, pooled, self: true) is { } found)
                        return found;
                return null;
            default:
                return null;
        }
    }

    static INamedTypeSymbol? InModelSetup(OperationAnalysisContext context, Types types) =>
        InSetup(context)
        && context.ContainingSymbol.ContainingType is { } type
        && UiCore.Derives(type, types.Model)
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
        return at is IAssignmentOperation { Target: var target }
            && (
                target is IFieldReferenceOperation
                || target is IPropertyReferenceOperation { Property: var property }
                    && Backed(property.OriginalDefinition)
            );
    }

    static bool Backed(IPropertySymbol property) =>
        property
            .ContainingType.GetMembers()
            .Any(member =>
                member is IFieldSymbol { AssociatedSymbol: { } owner }
                && (
                    SymbolEqualityComparer.Default.Equals(owner, property)
                    || SymbolEqualityComparer.Default.Equals(
                        owner,
                        property.PartialImplementationPart
                    )
                )
            );

    static bool IsDispatcher(INamedTypeSymbol owner, UiCore core) =>
        core.UiDispatcher is { } dispatcher
        && (
            SymbolEqualityComparer.Default.Equals(owner, dispatcher)
            || owner.AllInterfaces.Contains(dispatcher, SymbolEqualityComparer.Default)
        );

    static bool Shares(IAssemblySymbol owner, IAssemblySymbol assembly) =>
        SymbolEqualityComparer.Default.Equals(owner, assembly) || owner.GivesAccessTo(assembly);
}
