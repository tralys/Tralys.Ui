using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Checks the types hooks keep. A <c>State&lt;T&gt;</c>, a canvas's or custom layout's state and a
/// <c>Remember</c> or <c>Effect</c> dep are compared on every render, so each is <c>IEquatable&lt;T&gt;</c>, an enum
/// or a class (TRL3012). A <c>ui.Remember</c> in a row slot's render keeps an <c>IResettable</c>, which a recycled row resets
/// instead of rebuilding (TRL3011, a warning). Outside the assemblies Tralys.Ui shares its internals with, nothing
/// keeps a pooled object, a <c>Node</c> or a <c>UiModel</c>, past the frame it was found in: no field, auto-property,
/// hook value or dep holds one, since the framework reuses it once it unmounts (TRL3022). A kept value or dep holds
/// formatted text only as a bare <c>TextValue</c>, the one shape a hook copies out of the frame's text (TRL3026).
/// Each hook marks the type parameters it keeps, compares or resets with <c>[Held]</c>, which these read.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HookArgumentAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unresettable = Descriptors.Hint(
        "TRL3011",
        "A row slot remembers what it can't reset",
        "'{0}' isn't IResettable, so a recycled row disposes and rebuilds it, which allocates"
    );

    static readonly DiagnosticDescriptor Unequatable = Descriptors.Correctness(
        "TRL3012",
        "A hook keeps a value it can only compare by boxing",
        "'{0}' is compared on every render; make it IEquatable<{0}>, an enum or a class, since comparing it otherwise boxes"
    );

    static readonly DiagnosticDescriptor Outlives = Descriptors.Correctness(
        "TRL3022",
        "A pooled object is kept past its frame",
        "'{0}' keeps a '{1}', which the framework reuses once it unmounts, so this follows it into its next use; keep node.Handle for a node, and what a model holds rather than the model"
    );

    static readonly DiagnosticDescriptor NestedText = Descriptors.Correctness(
        "TRL3026",
        "A hook keeps text it can't copy",
        "'{0}' holds a TextValue inside it, which points into the frame's text until the hook copies it, and a hook copies only a bare TextValue; keep a string there, or pass the text as a value of its own"
    );

    const int Kept = 1;
    const int Compared = 2;
    const int Reset = 4;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unresettable, Unequatable, Outlives, NestedText];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (UiCore.From(start.Compilation) is not { } core)
                return;
            var pooled = start.Compilation.GetTypeByMetadataName("Tralys.Ui.Pooled");
            if (pooled is not null && Shares(pooled.ContainingAssembly, start.Compilation.Assembly))
                pooled = null;
            var text = start.Compilation.GetTypeByMetadataName("Tralys.Ui.TextValue");
            start.RegisterOperationAction(
                c => Analyze(c, core, pooled, text),
                OperationKind.Invocation
            );
            if (pooled is not null)
                start.RegisterSymbolAction(c => Declared(c, pooled), SymbolKind.NamedType);
        });
    }

    static void Analyze(
        OperationAnalysisContext context,
        UiCore core,
        INamedTypeSymbol? pooled,
        INamedTypeSymbol? text
    )
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!core.OnUi(invocation) || method.TypeArguments.IsEmpty)
            return;

        var parameters = method.OriginalDefinition.TypeParameters;
        var outlives = false;
        for (var i = 0; i < parameters.Length; i++)
        {
            var holding = HoldingOf(parameters[i]);
            if (holding == 0)
                continue;
            var type = method.TypeArguments[i];
            var at = invocation.Syntax.GetLocation();
            if ((holding & Compared) != 0 && !Comparable(type, core))
                context.ReportDiagnostic(
                    Diagnostic.Create(Unequatable, at, type.ToDisplayString())
                );
            if (
                (holding & Kept) != 0
                && !outlives
                && pooled is not null
                && PooledIn(type, pooled) is { } found
            )
            {
                outlives = true;
                context.ReportDiagnostic(
                    Diagnostic.Create(Outlives, at, "ui." + method.Name, found.Name)
                );
            }
            if (
                (holding & Kept) != 0
                && text is not null
                && Holds(type, text, (holding & Compared) != 0, [])
            )
                context.ReportDiagnostic(Diagnostic.Create(NestedText, at, type.ToDisplayString()));
            if (
                (holding & Reset) != 0
                && type is not ITypeParameterSymbol
                && !Resettable(type, core)
                && InRowSlot(invocation, core)
            )
                context.ReportDiagnostic(
                    Diagnostic.Create(Unresettable, at, type.ToDisplayString())
                );
        }
    }

    static int HoldingOf(ITypeParameterSymbol parameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString() == "Tralys.Ui.HeldAttribute"
                && attribute.ConstructorArguments.Length == 1
                && attribute.ConstructorArguments[0].Value is { } value
            )
                return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        return 0;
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

    static void Declared(SymbolAnalysisContext context, INamedTypeSymbol pooled)
    {
        foreach (var member in ((INamedTypeSymbol)context.Symbol).GetMembers())
        {
            if (
                member is not IFieldSymbol field
                || field.IsConst
                || PooledIn(field.Type, pooled) is not { } found
            )
                continue;
            var named = field.AssociatedSymbol ?? field;
            if (named.Locations.FirstOrDefault(l => l.IsInSource) is not { } location)
                continue;
            context.ReportDiagnostic(Diagnostic.Create(Outlives, location, named.Name, found.Name));
        }
    }

    static ITypeSymbol? PooledIn(ITypeSymbol type, INamedTypeSymbol pooled)
    {
        if (type is ITypeParameterSymbol)
            return null;
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
            if (SymbolEqualityComparer.Default.Equals(at, pooled))
                return type;
        switch (type)
        {
            case IArrayTypeSymbol array:
                return PooledIn(array.ElementType, pooled);
            case INamedTypeSymbol { TypeKind: TypeKind.Delegate }:
                return null;
            case INamedTypeSymbol { IsGenericType: true } generic:
                foreach (var argument in generic.TypeArguments)
                    if (PooledIn(argument, pooled) is { } found)
                        return found;
                return null;
            default:
                return null;
        }
    }

    static bool Shares(IAssemblySymbol owner, IAssemblySymbol assembly) =>
        SymbolEqualityComparer.Default.Equals(owner, assembly) || owner.GivesAccessTo(assembly);

    static bool Comparable(ITypeSymbol type, UiCore core) =>
        type.IsReferenceType
        || type is ITypeParameterSymbol
        || type.TypeKind == TypeKind.Enum
        || (
            type.TupleElementTypes() is { } elements
                ? elements.All(e => Comparable(e, core))
                : core.IsEquatable(type)
        )
        || type.NullableOf() is { } inner && Comparable(inner, core);

    static bool Resettable(ITypeSymbol type, UiCore core) =>
        core.Resettable is null
        || SymbolEqualityComparer.Default.Equals(type, core.Resettable)
        || type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, core.Resettable));

    // A row slot is the lambda a Slot<TItem> is made of; a lambda nested inside it renders elsewhere.
    static bool InRowSlot(IOperation operation, UiCore core)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ILocalFunctionOperation)
                return false;
            if (parent is not IAnonymousFunctionOperation lambda)
                continue;
            var use = lambda.Parent?.Parent;
            while (use is IConversionOperation)
                use = use.Parent;
            return use is IArgumentOperation { Parent: IInvocationOperation of }
                && of.TargetMethod.Name == "Of"
                && SymbolEqualityComparer.Default.Equals(
                    of.TargetMethod.ContainingType.OriginalDefinition,
                    core.Slot
                );
        }
        return false;
    }
}
