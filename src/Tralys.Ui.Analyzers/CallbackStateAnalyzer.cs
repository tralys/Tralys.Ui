using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Holds the state of a <c>Callback</c>, <c>Handler</c> or <c>Slot</c>, and the parameter a command is bound
/// to with <c>With</c>, to the shapes the callback can keep: a class, a ui handle, or a value of at most 8 bytes that
/// holds no references; a callback with two states takes only a class or a ui handle in each (TRL3016). A state whose
/// type is an open type parameter is left to the runtime check.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CallbackStateAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor Unkeepable = Descriptors.Correctness(
        "TRL3016",
        "A callback's state is a shape it cannot keep",
        "'{0}' {1}; pass a class or a ui handle instead"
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
    [Unkeepable];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (UiCore.From(start.Compilation) is not { } core)
                return;
            var holders = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(
                SymbolEqualityComparer.Default
            );
            foreach (var name in Holders)
                if (start.Compilation.GetTypeByMetadataName(name) is { } holder)
                    holders.Add(holder);
            var commands = start.Compilation.GetTypeByMetadataName("Tralys.Ui.CommandExtensions");
            var held = holders.ToImmutable();
            start.RegisterOperationAction(
                c => Analyze(c, core, held, commands),
                OperationKind.Invocation
            );
        });
    }

    static void Analyze(
        OperationAnalysisContext context,
        UiCore core,
        ImmutableHashSet<INamedTypeSymbol> holders,
        INamedTypeSymbol? commands
    )
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        var owner = method.ContainingType?.OriginalDefinition;
        if (owner is null)
            return;
        int states;
        if (method.Name == "Of" && holders.Contains(owner) && method.TypeParameters.Length > 0)
            states = method.Parameters.Length >= 3 && IsDelegate(method.Parameters[2].Type) ? 2 : 1;
        else if (method.Name == "With" && SymbolEqualityComparer.Default.Equals(owner, commands))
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
        if (core.HandleSource(type) is not null)
            return null;
        if (!single)
            return "is a value, and a callback with two states keeps only classes and ui handles";
        if (!type.IsUnmanagedType)
            return "is a value that holds references, which a callback can't keep inline";
        return LayoutOf(type) is { Size: > sizeof(long) }
            ? "is a value of more than 8 bytes, which a callback can't keep inline"
            : null;
    }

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
        if (
            type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying }
        )
            return LayoutOf(underlying);
        if (
            type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named
            || named
                .GetAttributes()
                .Any(a =>
                    a.AttributeClass?.ToDisplayString()
                    == "System.Runtime.InteropServices.StructLayoutAttribute"
                )
        )
            return null;
        var size = 0;
        var align = 1;
        foreach (var field in named.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst)
                continue;
            if (field.IsFixedSizeBuffer || LayoutOf(field.Type) is not { } part)
                return null;
            size = (size + part.Align - 1) / part.Align * part.Align + part.Size;
            align = Math.Max(align, part.Align);
        }
        return (size == 0 ? 1 : (size + align - 1) / align * align, align);
    }
}
