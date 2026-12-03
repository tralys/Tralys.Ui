using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>A component re-renders only when a value it read through an <c>[ObservableProperty]</c> getter changes, so
/// render code that reads a settable property of an <c>ObservableObject</c> that is not one renders once and goes stale
/// (TRL3027). Render code is a component's members and any method, lambda or local function that takes a <c>Ui</c>; a
/// lambda that takes none is a callback, which runs after the render and tracks nothing. A type marked
/// <c>[ObservedByHand]</c> reports its own reads.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UntrackedReadAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Untracked = Descriptors.Correctness(
        "TRL3027",
        "Render code reads a property that never re-renders it",
        "Reading '{0}.{1}' never re-renders this view: it has a setter but is not an [ObservableProperty]; make it one, make it get-only over observable state, or mark '{0}' [ObservedByHand]"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Untracked];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var compilation = start.Compilation;
            if (
                compilation.GetTypeByMetadataName(MetadataNames.ObservableObject)
                    is not { } observable
                || compilation.GetTypeByMetadataName(MetadataNames.ObservablePropertyAttribute)
                    is not { } observableProperty
                || compilation.GetTypeByMetadataName(MetadataNames.Ui) is not { } ui
            )
                return;
            var component = compilation.GetTypeByMetadataName(MetadataNames.Component);
            var byHand = compilation.GetTypeByMetadataName(MetadataNames.ObservedByHandAttribute);

            start.RegisterOperationAction(
                operation =>
                    Analyze(
                        operation,
                        (IPropertyReferenceOperation)operation.Operation,
                        observable,
                        observableProperty,
                        component,
                        byHand,
                        ui
                    ),
                OperationKind.PropertyReference
            );
        });
    }

    static void Analyze(
        OperationAnalysisContext context,
        IPropertyReferenceOperation reference,
        INamedTypeSymbol observable,
        INamedTypeSymbol observableProperty,
        INamedTypeSymbol? component,
        INamedTypeSymbol? byHand,
        INamedTypeSymbol ui
    )
    {
        var property = reference.Property;
        if (
            property.IsStatic
            || property.IsIndexer
            || property.SetMethod is not { IsInitOnly: false }
            || !Inherits(property.ContainingType, observable)
            || HasAttribute(property.ContainingType, byHand)
            || HasAttribute(property, observableProperty)
            || IsWrite(reference)
            || !InRender(reference, context.ContainingSymbol, component, ui)
        )
            return;

        context.ReportDiagnostic(
            Diagnostic.Create(
                Untracked,
                reference.Syntax.GetLocation(),
                property.ContainingType.Name,
                property.Name
            )
        );
    }

    static bool HasAttribute(ISymbol symbol, INamedTypeSymbol? attribute) =>
        attribute is not null
        && symbol
            .GetAttributes()
            .Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));

    static bool IsWrite(IPropertyReferenceOperation reference)
    {
        if (
            reference.Parent is ISimpleAssignmentOperation assignment
            && assignment.Target == reference
        )
            return true;

        for (var parent = reference.Parent; parent is not null; parent = parent.Parent)
            if (parent is INameOfOperation)
                return true;
        return false;
    }

    static bool InRender(
        IOperation operation,
        ISymbol containing,
        INamedTypeSymbol? component,
        INamedTypeSymbol ui
    )
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IAnonymousFunctionOperation lambda)
                return TakesUi(lambda.Symbol, ui);
            if (parent is ILocalFunctionOperation local && TakesUi(local.Symbol, ui))
                return true;
        }

        return containing is IMethodSymbol method && TakesUi(method, ui)
            || component is not null && IsComponent(containing.ContainingType, component);
    }

    static bool TakesUi(IMethodSymbol method, INamedTypeSymbol ui) =>
        method.Parameters.Any(p => SymbolEqualityComparer.Default.Equals(p.Type, ui));

    static bool IsComponent(INamedTypeSymbol? type, INamedTypeSymbol component)
    {
        for (var current = type?.BaseType; current is not null; current = current.BaseType)
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, component))
                return true;
        return false;
    }

    static bool Inherits(INamedTypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (var current = type?.BaseType; current is not null; current = current.BaseType)
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        return false;
    }
}
