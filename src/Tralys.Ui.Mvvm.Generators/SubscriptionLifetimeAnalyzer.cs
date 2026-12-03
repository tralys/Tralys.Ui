using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Mvvm.Generators;

/// <summary>Keeps a disposable <c>ObservableObject</c> from outliving what it listens to: the <c>IDisposable</c> a
/// <c>Subscribe</c> or <c>Watch</c> returns is kept, not dropped (TRL3301), and every event it subscribes to on another
/// object is unsubscribed somewhere in the type (TRL3302). An event of its own, a <c>PropertyChanged</c> or
/// <c>CollectionChanged</c>, or the <c>ObservableText</c> it creates in its own property lives as long as it does.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SubscriptionLifetimeAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Discarded = Descriptors.Correctness(
        "TRL3301",
        "A subscription's IDisposable is dropped",
        "'{0}' returns the IDisposable that ends the subscription, and it is dropped; keep it and dispose it in Dispose(), or hand it to whatever disposes this object"
    );

    static readonly DiagnosticDescriptor Unbalanced = Descriptors.Correctness(
        "TRL3302",
        "An event is subscribed and never unsubscribed",
        "'{0}' is subscribed but never unsubscribed, so its source keeps this object alive after Dispose(); add the matching '-=' to Dispose()"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Discarded, Unbalanced];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (
                start.Compilation.GetTypeByMetadataName(MetadataNames.ObservableObject)
                is not { } observable
            )
                return;
            var disposable = start.Compilation.GetSpecialType(SpecialType.System_IDisposable);
            var text = start.Compilation.GetTypeByMetadataName(MetadataNames.ObservableText);

            start.RegisterSyntaxNodeAction(
                node => AnalyzeDiscard(node, observable, disposable),
                SyntaxKind.ExpressionStatement
            );
            start.RegisterSymbolStartAction(
                symbol => AnalyzeEvents(symbol, observable, text, disposable),
                SymbolKind.NamedType
            );
        });
    }

    static void AnalyzeDiscard(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol observable,
        INamedTypeSymbol disposable
    )
    {
        var statement = (ExpressionStatementSyntax)context.Node;
        if (
            statement.Expression is not InvocationExpressionSyntax invocation
            || NameOf(invocation) is not ("Subscribe" or "Watch")
            || statement.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration
            || context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken)
                is not { } owner
            || !IsDisposableObservable(owner, observable, disposable)
            || context.SemanticModel.GetTypeInfo(invocation, context.CancellationToken).Type
                is not { } returned
            || !IsDisposable(returned, disposable)
        )
            return;

        context.ReportDiagnostic(
            Diagnostic.Create(Discarded, invocation.GetLocation(), NameOf(invocation))
        );
    }

    static void AnalyzeEvents(
        SymbolStartAnalysisContext context,
        INamedTypeSymbol observable,
        INamedTypeSymbol? text,
        INamedTypeSymbol disposable
    )
    {
        if (
            context.Symbol is not INamedTypeSymbol type
            || !IsDisposableObservable(type, observable, disposable)
        )
            return;

        var gate = new object();
        var added = new List<(IEventSymbol Event, Location Location)>();
        var removed = new HashSet<IEventSymbol>(SymbolEqualityComparer.Default);

        context.RegisterOperationAction(
            operation =>
            {
                var assignment = (IEventAssignmentOperation)operation.Operation;
                if (
                    assignment.EventReference is not IEventReferenceOperation reference
                    || reference.Event.Name is "CollectionChanged" or "PropertyChanged"
                    || reference.Event.ContainingType is { } source && Inherits(type, source)
                    || IsOwnText(reference, type, text)
                )
                    return;

                lock (gate)
                {
                    if (assignment.Adds)
                        added.Add((reference.Event, assignment.Syntax.GetLocation()));
                    else
                        removed.Add(reference.Event);
                }
            },
            OperationKind.EventAssignment
        );

        context.RegisterSymbolEndAction(end =>
        {
            foreach (var (evt, location) in added)
                if (!removed.Contains(evt))
                    end.ReportDiagnostic(Diagnostic.Create(Unbalanced, location, evt.Name));
        });
    }

    static bool IsOwnText(
        IEventReferenceOperation reference,
        INamedTypeSymbol type,
        INamedTypeSymbol? text
    ) =>
        text is not null
        && SymbolEqualityComparer.Default.Equals(reference.Event.ContainingType, text)
        && reference.Instance
            is IPropertyReferenceOperation
            {
                Instance: IInstanceReferenceOperation,
                Property: { SetMethod: null } property,
            }
        && Inherits(type, property.ContainingType)
        && property.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax()
                is PropertyDeclarationSyntax
                {
                    Initializer.Value: BaseObjectCreationExpressionSyntax
                }
        );

    static string? NameOf(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.Text,
            IdentifierNameSyntax identifier => identifier.Identifier.Text,
            _ => null,
        };

    static bool IsDisposableObservable(
        INamedTypeSymbol type,
        INamedTypeSymbol observable,
        INamedTypeSymbol disposable
    ) => Inherits(type, observable) && IsDisposable(type, disposable);

    static bool IsDisposable(ITypeSymbol type, INamedTypeSymbol disposable) =>
        SymbolEqualityComparer.Default.Equals(type, disposable)
        || type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, disposable));

    static bool Inherits(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        return false;
    }
}
