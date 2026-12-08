using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Tralys.Ui.CodeGen;

static class SymbolText
{
    public static readonly SymbolDisplayFormat FqnNullable =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions
                | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
        );

    public static string Fq(this ISymbol symbol) =>
        symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    public static string FqNullable(this ITypeSymbol type) => type.ToDisplayString(FqnNullable);

    public static ITypeSymbol? NullableOf(this ITypeSymbol type) =>
        type
            is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T
            } nullable
            ? nullable.TypeArguments[0]
            : null;

    // A tuple's IEquatable<> names no elements, so it never matches a named tuple; its equality is its elements'.
    public static IEnumerable<ITypeSymbol>? TupleElementTypes(this ITypeSymbol type) =>
        type is INamedTypeSymbol { IsTupleType: true } tuple
            ? tuple.TupleElements.Select(e => e.Type)
            : null;

    // By metadata name, which a type parameter's name is no part of.
    public static bool IsDefinition(this ITypeSymbol type, string metadataName)
    {
        var definition = type.OriginalDefinition;
        var name = definition.ContainingNamespace is { IsGlobalNamespace: false } ns
            ? ns.ToDisplayString() + "." + definition.MetadataName
            : definition.MetadataName;
        return definition.ContainingType is null && name == metadataName;
    }

    public static AttributeData? Attribute(this ISymbol symbol, string metadataName)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass?.IsDefinition(metadataName) == true)
                return attribute;
        }
        return null;
    }

    public static bool HasAttribute(this ISymbol symbol, string metadataName) =>
        symbol.Attribute(metadataName) is not null;

    public static bool DerivesFrom(this INamedTypeSymbol type, string metadataName)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
        {
            if (t.IsDefinition(metadataName))
                return true;
        }
        return false;
    }

    public static INamedTypeSymbol? NotPartial(this INamedTypeSymbol type)
    {
        INamedTypeSymbol? outermost = null;
        for (var t = type; t is not null; t = t.ContainingType)
        {
            if (
                !t.DeclaringSyntaxReferences.Any(r =>
                    r.GetSyntax() is MemberDeclarationSyntax declaration
                    && declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
                )
            )
                outermost = t;
        }
        return outermost;
    }

    public static INamedTypeSymbol? FileLocal(this INamedTypeSymbol type)
    {
        for (var t = type; t is not null; t = t.ContainingType)
        {
            if (t.IsFileLocal)
                return t;
        }
        return null;
    }

    public static ITypeSymbol? BoxedOnCompare(this ITypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Struct)
            return null;
        if (type.NullableOf() is { } inner)
            return inner.BoxedOnCompare();
        if (type.TupleElementTypes() is { } elements)
            return elements.Select(BoxedOnCompare).FirstOrDefault(boxed => boxed is not null);
        if (
            !type.AllInterfaces.Any(i =>
                i.IsDefinition("System.IEquatable`1")
                && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], type)
            )
        )
            return type;
        if (!HasGeneratedEquals(type))
            return null;
        // A record struct's generated Equals compares each field through EqualityComparer<T>.Default.
        return type.GetMembers()
            .OfType<IFieldSymbol>()
            .Where(f => !f.IsStatic && !f.IsConst)
            .Select(f => f.Type.BoxedOnCompare())
            .FirstOrDefault(boxed => boxed is not null);
    }

    static bool HasGeneratedEquals(ITypeSymbol type) =>
        type.GetMembers("Equals")
            .OfType<IMethodSymbol>()
            .Any(m =>
                m.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, type)
                && (
                    m.IsImplicitlyDeclared
                    || m.HasAttribute("System.Runtime.CompilerServices.CompilerGeneratedAttribute")
                )
            );

    public static ImmutableArray<string> EnumMemberNames(this INamedTypeSymbol type) =>
        [
            .. type.GetMembers()
                .OfType<IFieldSymbol>()
                .Where(f => f.HasConstantValue)
                .OrderBy(f => Convert.ToInt64(f.ConstantValue, CultureInfo.InvariantCulture))
                .Select(f => f.Name),
        ];
}
