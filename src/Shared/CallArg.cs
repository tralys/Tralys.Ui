using Microsoft.CodeAnalysis;

namespace Tralys.Ui.CodeGen;

readonly record struct CallArg(
    string Member,
    string Parameter,
    string Type,
    string Default,
    bool Required
)
{
    public static CallArg Of(IPropertySymbol member)
    {
        var type = Oblivious(member.Type)
            ? member.Type.WithNullableAnnotation(NullableAnnotation.Annotated)
            : member.Type;
        return new(
            Literals.Identifier(member.Name),
            Literals.Identifier(UiShapes.Camel(member.Name)),
            type.FqNullable(),
            DefaultOf(type),
            member.IsRequired
        );
    }

    // The call is written with nullable enabled, where an oblivious type would read as non-nullable.
    public static bool Oblivious(ITypeSymbol type) =>
        type is { NullableAnnotation: NullableAnnotation.None, IsValueType: false };

    static string DefaultOf(ITypeSymbol type) =>
        type is ITypeParameterSymbol ? "default"
        : type.IsReferenceType || type.NullableOf() is not null ? "null"
        : type.SpecialType == SpecialType.System_Boolean ? "false"
        : type.SpecialType is >= SpecialType.System_SByte and <= SpecialType.System_Double ? "0"
        : "default";
}
