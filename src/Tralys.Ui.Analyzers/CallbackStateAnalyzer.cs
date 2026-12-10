using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Holds the state of a <c>Callback</c>, <c>Handler</c>, <c>AsyncCallback</c>, <c>Query</c> or <c>Slot</c>,
/// and the parameter a command is bound to with <c>With</c>, to the shapes the callback can keep: a class, a ui handle,
/// or a value it can tell is at most 8 bytes and holds no references; a callback with two states takes only a class or
/// a ui handle in each (TRL3016). A struct of explicit or automatic layout, or one a reference assembly shows only
/// through a placeholder field, has a size it can't tell, apart from the few such BCL structs it knows. A state whose
/// type is an open type parameter, or is built on one, is left to the runtime check.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CallbackStateAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unkeepable = Descriptors.Correctness(
        "TRL3016",
        "A callback's state is a shape it cannot keep",
        "'{0}' {1}; pass a class or a ui handle instead"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [Unkeepable];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (UiCore.From(start.Compilation) is not { } core)
                return;
            start.RegisterOperationAction(c => Analyze(c, core), OperationKind.Invocation);
        });
    }

    static void Analyze(OperationAnalysisContext context, UiCore core)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        var owner = method.ContainingType?.OriginalDefinition;
        if (owner is null)
            return;
        int states;
        if (core.IsHolderFactory(method) && method.TypeParameters.Length > 0)
            states = method.Parameters.Length >= 3 && IsDelegate(method.Parameters[2].Type) ? 2 : 1;
        else if (
            method.Name == "With"
            && SymbolEqualityComparer.Default.Equals(owner, core.CommandExtensions)
        )
            states = 1;
        else
            return;

        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter is not { } parameter)
                continue;
            var index = parameter.Ordinal - (method.IsExtensionMethod && states == 1 ? 1 : 0);
            if (index < 0 || index >= states)
                continue;
            if (Problem(parameter.Type, core, single: states == 1) is { } problem)
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        Unkeepable,
                        argument.Syntax.GetLocation(),
                        parameter.Type.ToDisplayString(
                            SymbolDisplayFormat.MinimallyQualifiedFormat
                        ),
                        problem
                    )
                );
        }
    }

    static bool IsDelegate(ITypeSymbol type) => type.TypeKind == TypeKind.Delegate;

    static string? Problem(ITypeSymbol type, UiCore core, bool single)
    {
        if (type.TypeKind == TypeKind.TypeParameter || type.IsReferenceType)
            return null;
        if (core.IsHandle(type))
            return null;
        if (!single)
            return "is a value, and a callback with two states keeps only classes and ui handles";
        if (IsOpen(type))
            return null;
        if (!type.IsUnmanagedType)
            return "is a value that holds references, which a callback can't keep inline";
        return LayoutOf(type) switch
        {
            null =>
                "is a value whose size can't be told from its declaration, and a callback keeps inline only a value it knows is at most 8 bytes",
            { Size: > sizeof(long) } =>
                "is a value of more than 8 bytes, which a callback can't keep inline",
            _ => null,
        };
    }

    static bool IsOpen(ITypeSymbol type) =>
        type is ITypeParameterSymbol
        || type is INamedTypeSymbol named
            && (
                named.TypeArguments.Any(IsOpen)
                || named.ContainingType is { } outer && IsOpen(outer)
            );

    const string StructLayout = "System.Runtime.InteropServices.StructLayoutAttribute";
    const string InlineArray = "System.Runtime.CompilerServices.InlineArrayAttribute";
    const string ReferenceAssembly = "System.Runtime.CompilerServices.ReferenceAssemblyAttribute";

    // A reference assembly gives these a placeholder field; their run-time layout on 64 bits.
    static readonly (string Name, int Size, int Align)[] Hidden =
    [
        ("System.DateTime", 8, 8),
        ("System.TimeSpan", 8, 8),
        ("System.TimeOnly", 8, 8),
        ("System.DateOnly", 4, 4),
        ("System.Index", 4, 4),
        ("System.Range", 8, 4),
        ("System.Half", 2, 2),
        ("System.Text.Rune", 4, 4),
    ];

    static (int Size, int Align)? LayoutOf(ITypeSymbol type)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte:
                return (1, 1);
            case SpecialType.System_Char or SpecialType.System_Int16 or SpecialType.System_UInt16:
                return (2, 2);
            case SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Single:
                return (4, 4);
            case SpecialType.System_Int64
            or SpecialType.System_UInt64
            or SpecialType.System_Double
            or SpecialType.System_IntPtr
            or SpecialType.System_UIntPtr:
                return (8, 8);
            case SpecialType.System_Decimal:
                return (16, 8);
        }
        switch (type)
        {
            case IPointerTypeSymbol or IFunctionPointerTypeSymbol:
                return (8, 8);
            case INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying }:
                return LayoutOf(underlying);
            case not INamedTypeSymbol { TypeKind: TypeKind.Struct }:
                return null;
        }
        var named = (INamedTypeSymbol)type;
        if (named.NullableOf() is { } inner)
            return Sequential([(1, 1), LayoutOf(inner)]);
        if (named.IsDefinition("System.Collections.Generic.KeyValuePair`2"))
            return Sequential([LayoutOf(named.TypeArguments[0]), LayoutOf(named.TypeArguments[1])]);
        foreach (var (name, size, align) in Hidden)
        {
            if (named.IsDefinition(name))
                return (size, align);
        }

        if (Declared(named) is not { Kind: LayoutKind.Sequential } declared)
            return null;
        var fields = new List<(int Size, int Align)?>();
        foreach (var field in named.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst)
                continue;
            if (IsPlaceholder(field))
                return null;
            fields.Add(
                field is { IsFixedSizeBuffer: true, Type: IPointerTypeSymbol buffer }
                    ? Repeated(LayoutOf(buffer.PointedAtType), field.FixedSize)
                    : LayoutOf(field.Type)
            );
        }
        if (
            named.Attribute(InlineArray) is { ConstructorArguments: { Length: 1 } arguments }
            && arguments[0].Value is int count
        )
            return fields.Count == 1 ? Repeated(fields[0], count) : null;
        return Sequential(fields, declared.Size, declared.Pack);
    }

    // StructLayout is a pseudo-attribute: a type read from metadata never shows it among its attributes.
    static (LayoutKind Kind, int Size, int Pack)? Declared(INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        if (
            definition.MetadataToken != 0
            && definition.ContainingModule?.GetMetadata() is { } module
            && MetadataTokens.EntityHandle(definition.MetadataToken)
                is { Kind: HandleKind.TypeDefinition } handle
        )
        {
            var row = module.GetMetadataReader().GetTypeDefinition((TypeDefinitionHandle)handle);
            var layout = row.GetLayout();
            var kind = (row.Attributes & TypeAttributes.LayoutMask) switch
            {
                TypeAttributes.SequentialLayout => LayoutKind.Sequential,
                TypeAttributes.ExplicitLayout => LayoutKind.Explicit,
                _ => LayoutKind.Auto,
            };
            return (kind, layout.Size, layout.PackingSize);
        }
        if (definition.Attribute(StructLayout) is not { } attribute)
            return (LayoutKind.Sequential, 0, 0);
        if (attribute.ConstructorArguments.Length != 1)
            return null;
        var size = 0;
        var pack = 0;
        foreach (var argument in attribute.NamedArguments)
        {
            switch (argument)
            {
                case { Key: "Size", Value.Value: int given }:
                    size = given;
                    break;
                case { Key: "Pack", Value.Value: int given }:
                    pack = given;
                    break;
            }
        }
        return (
            (LayoutKind)
                Convert.ToInt32(
                    attribute.ConstructorArguments[0].Value,
                    CultureInfo.InvariantCulture
                ),
            size,
            pack
        );
    }

    static bool IsPlaceholder(IFieldSymbol field) =>
        field
            is { DeclaredAccessibility: Accessibility.Private, Name: "_dummy" or "_dummyPrimitive" }
        && field.ContainingAssembly.HasAttribute(ReferenceAssembly);

    static (int Size, int Align)? Repeated((int Size, int Align)? element, int count) =>
        element is { } known ? (known.Size * count, known.Align) : null;

    static (int Size, int Align)? Sequential(
        List<(int Size, int Align)?> fields,
        int least = 0,
        int pack = 0
    )
    {
        var size = 0;
        var align = 1;
        foreach (var field in fields)
        {
            if (field is not { } part)
                return null;
            var at = pack > 0 ? Math.Min(part.Align, pack) : part.Align;
            size = (size + at - 1) / at * at + part.Size;
            align = Math.Max(align, at);
        }
        // An explicit Size past the fields is the size as given, not rounded up to the alignment.
        return (Math.Max((size + align - 1) / align * align, Math.Max(least, 1)), align);
    }
}
