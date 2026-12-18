using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

static class FramePaths
{
    public static bool IsCold(ISymbol symbol) =>
        symbol.HasAttribute(MetadataNames.ColdPathAttribute)
        || symbol is IMethodSymbol { AssociatedSymbol: { } associated }
            && associated.HasAttribute(MetadataNames.ColdPathAttribute);

    public static bool OnFramePath(ISymbol symbol)
    {
        for (var s = symbol; s is not null and not INamespaceSymbol; s = s.ContainingSymbol)
        {
            if (IsCold(s))
                return false;
            if (
                MarkedOrInherited(s)
                || s is IMethodSymbol { AssociatedSymbol: { } associated }
                    && MarkedOrInherited(associated)
            )
                return true;
        }
        return false;
    }

    public static bool IsCarrier(IAnonymousFunctionOperation lambda) =>
        lambda.Parent is IDelegateCreationOperation { Type: INamedTypeSymbol type }
            && Marked(type.OriginalDefinition)
        || UiCore.ArgumentOf(lambda) is { Parameter: { } parameter } && Marked(parameter);

    public static bool IsRoot(IOperation operation) =>
        operation switch
        {
            IAnonymousFunctionOperation lambda => IsCarrier(lambda),
            ILocalFunctionOperation local => Marked(local.Symbol) && !IsCold(local.Symbol),
            _ => false,
        };

    public static bool Marked(ISymbol symbol)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (
                attribute.AttributeClass is { } type
                && (
                    type.IsDefinition(MetadataNames.FramePathAttribute)
                    || type.OriginalDefinition.HasAttribute(MetadataNames.FramePathAttribute)
                )
            )
                return true;
        }
        return false;
    }

    // A marked attribute class roots what carries it, not its own members.
    static bool MarkedOrInherited(ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol type && type.DerivesFrom("System.Attribute"))
            return false;
        for (var s = symbol; s is not null; s = Overridden(s))
        {
            if (Marked(s) || Implemented(s).Any(Marked))
                return true;
        }
        return false;
    }

    static ISymbol? Overridden(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol method => method.OverriddenMethod,
            IPropertySymbol property => property.OverriddenProperty,
            _ => null,
        };

    static IEnumerable<ISymbol> Implemented(ISymbol symbol)
    {
        ImmutableArray<ISymbol> explicitly;
        switch (symbol)
        {
            case IMethodSymbol method:
                explicitly = method.ExplicitInterfaceImplementations.CastArray<ISymbol>();
                break;
            case IPropertySymbol property:
                explicitly = property.ExplicitInterfaceImplementations.CastArray<ISymbol>();
                break;
            default:
                yield break;
        }
        foreach (var member in explicitly)
            yield return member;

        var type = symbol.ContainingType;
        foreach (var contract in type.AllInterfaces)
        {
            foreach (var member in contract.GetMembers(symbol.Name))
            {
                if (
                    SymbolEqualityComparer.Default.Equals(
                        type.FindImplementationForInterfaceMember(member),
                        symbol
                    )
                )
                    yield return member;
            }
        }
    }
}
