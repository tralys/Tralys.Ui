using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

public sealed partial class UserCodeAnalyzer
{
    const string KeptTitle = "An app's delegate is kept outside a seam type";

    static readonly DiagnosticDescriptor Kept = Descriptors.Correctness(
        "TRL3028",
        KeptTitle,
        "'{0}' is a delegate its caller hands over; call it, compare it or hand it on to a delegate parameter of Tralys code, and keep it only in a [Seam] type such as Callback or Query, which calls it through the user-code seam"
    );

    static readonly DiagnosticDescriptor Taken = Descriptors.Correctness(
        "TRL3028",
        KeptTitle,
        "'{0}' lets an app hand over a raw delegate that Tralys keeps; take a seam type such as Callback or Query instead"
    );

    static readonly DiagnosticDescriptor Recovered = Descriptors.Correctness(
        "TRL3029",
        "A value is turned into a delegate outside a seam type",
        "'{0}' turns a value into a delegate to call; only a [Seam] type may, since the value may be an app's delegate that has to be called through the user-code seam"
    );

    static readonly DiagnosticDescriptor Read = Descriptors.Correctness(
        "TRL3030",
        "An event's handlers are read outside the user-code seam",
        "'{0}' holds an app's handlers; hand it to UserCode.Raise, which calls each through the seam, rather than reading it"
    );

    static readonly DiagnosticDescriptor Unreached = Descriptors.Correctness(
        "TRL3031",
        "A packable library can't reach the user-code seam",
        "'{0}' is packable and references Tralys.Ui.Core but can't reach its user-code seam; add it to Core's InternalsVisibleTo so the seam's rules hold in it",
        compilationEnd: true
    );

    static void RegisterKept(CompilationStartAnalysisContext start, Types types)
    {
        if (Has(types.Assembly, types.Trusted))
            return;
        start.RegisterOperationAction(c => Handed(c, types), OperationKind.ParameterReference);
        start.RegisterOperationAction(c => Raised(c, types), OperationKind.EventReference);
        start.RegisterOperationAction(
            c => Unwrapped(c, types),
            OperationKind.Conversion,
            OperationKind.Invocation,
            OperationKind.DeclarationPattern,
            OperationKind.TypePattern,
            OperationKind.RecursivePattern
        );
        start.RegisterSymbolAction(
            c => Exposed(c, types),
            SymbolKind.Field,
            SymbolKind.Property,
            SymbolKind.Method,
            SymbolKind.NamedType
        );
    }

    static void Handed(OperationAnalysisContext context, Types types)
    {
        var reference = (IParameterReferenceOperation)context.Operation;
        if (
            reference.Parameter.Type.TypeKind != TypeKind.Delegate
            || reference.Parameter.ContainingSymbol
                is not IMethodSymbol { MethodKind: var kind } member
            || kind == MethodKind.PropertySet && Visible(member)
            || InSeam(member, types)
            || Has(member, types.Trusted)
            || InNameOf(reference)
            || !Captured(reference, context.ContainingSymbol) && Spent(reference, types)
        )
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(Kept, reference.Syntax.GetLocation(), reference.Parameter.Name)
        );
    }

    static bool Captured(IParameterReferenceOperation reference, ISymbol container)
    {
        for (var at = reference.Parent; at is not null; at = at.Parent)
        {
            switch (at)
            {
                case IAnonymousFunctionOperation lambda:
                    return !SymbolEqualityComparer.Default.Equals(
                        reference.Parameter.ContainingSymbol,
                        lambda.Symbol
                    );
                case ILocalFunctionOperation local:
                    return !SymbolEqualityComparer.Default.Equals(
                        reference.Parameter.ContainingSymbol,
                        local.Symbol
                    );
            }
        }
        return !SymbolEqualityComparer.Default.Equals(
            reference.Parameter.ContainingSymbol,
            container
        );
    }

    static bool Spent(IOperation value, Types types)
    {
        var use = Unconverted(value, out var converted);
        switch (use)
        {
            case IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals,
            }:
                return true;
            case IIsPatternOperation pattern:
                return !Declares(pattern.Pattern);
            case IArgumentOperation { Parent: IInvocationOperation { TargetMethod: var check } }
                when Checks(check):
                return true;
        }
        if (converted)
            return false;
        return use switch
        {
            IInvocationOperation call => ReferenceEquals(call.Instance, value)
                && call.TargetMethod.MethodKind == MethodKind.DelegateInvoke,
            IConditionalAccessOperation access => ReferenceEquals(access.Operation, value)
                && access.WhenNotNull
                    is IInvocationOperation
                    {
                        TargetMethod.MethodKind: MethodKind.DelegateInvoke,
                        Instance: IConditionalAccessInstanceOperation,
                    },
            ISimpleAssignmentOperation assignment => ReferenceEquals(assignment.Target, value)
                || assignment.Target is IPropertyReferenceOperation { Property: var sink }
                    && Has(sink, types.Trusted),
            IArgumentOperation argument => Forwarded(argument, types),
            _ => false,
        };
    }

    static IOperation? Unconverted(IOperation value, out bool converted)
    {
        converted = false;
        var use = value.Parent;
        while (use is IConversionOperation { IsImplicit: true })
        {
            converted = true;
            use = use.Parent;
        }
        return use;
    }

    static bool Declares(IPatternOperation pattern) =>
        pattern
            .DescendantsAndSelf()
            .Any(p =>
                p
                    is IDeclarationPatternOperation { DeclaredSymbol: not null }
                        or IRecursivePatternOperation { DeclaredSymbol: not null }
                        or IListPatternOperation { DeclaredSymbol: not null }
            );

    static bool Checks(IMethodSymbol method) =>
        method.Name is "ThrowIfNull" or "ReferenceEquals"
        && method.ContainingType.ContainingNamespace is { Name: "System" } system
        && system.ContainingNamespace.IsGlobalNamespace;

    // A delegate parameter of Tralys code is held to these rules where it is declared, unlike a type parameter's.
    static bool Forwarded(IArgumentOperation argument, Types types)
    {
        var method = argument.Parent switch
        {
            IInvocationOperation call => call.TargetMethod,
            IObjectCreationOperation creation => creation.Constructor,
            IPropertyReferenceOperation indexer => indexer.Property.GetMethod
                ?? indexer.Property.SetMethod,
            _ => null,
        };
        return method is not null
            && method.MethodKind != MethodKind.DelegateInvoke
            && argument.Parameter?.OriginalDefinition.Type.TypeKind == TypeKind.Delegate
            && (InSeam(method, types) || Analyzed(method.ContainingAssembly, types));
    }

    static bool Analyzed(IAssemblySymbol assembly, Types types)
    {
        var seam = types.Seam.ContainingAssembly;
        if (
            SymbolEqualityComparer.Default.Equals(assembly, types.Assembly)
            || SymbolEqualityComparer.Default.Equals(assembly, seam)
        )
            return true;
        foreach (var module in assembly.Modules)
        {
            foreach (var referenced in module.ReferencedAssemblySymbols)
            {
                if (SymbolEqualityComparer.Default.Equals(referenced, seam))
                    return true;
            }
        }
        return false;
    }

    static void Raised(OperationAnalysisContext context, Types types)
    {
        var reference = (IEventReferenceOperation)context.Operation;
        if (
            reference.Parent is IEventAssignmentOperation
            || reference.Parent is ISimpleAssignmentOperation set
                && ReferenceEquals(set.Target, reference)
            || reference.Event.AddMethod is not { IsImplicitlyDeclared: true }
            || InSeam(context.ContainingSymbol, types)
            || InNameOf(reference)
        )
            return;
        switch (Unconverted(reference, out _))
        {
            case IArgumentOperation { Parent: IInvocationOperation call }
                when InSeam(call.TargetMethod, types):
            case IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals,
            }:
            case IIsPatternOperation pattern when !Declares(pattern.Pattern):
                return;
        }
        context.ReportDiagnostic(
            Diagnostic.Create(Read, reference.Syntax.GetLocation(), reference.Event.Name)
        );
    }

    static void Unwrapped(OperationAnalysisContext context, Types types)
    {
        var operation = context.Operation;
        var turned = operation switch
        {
            IConversionOperation conversion => conversion.Type?.TypeKind == TypeKind.Delegate
                && conversion.Operand.Type is { TypeKind: not TypeKind.Delegate },
            IInvocationOperation call => call.TargetMethod.Name == "DynamicInvoke"
                && call.TargetMethod.ContainingType.SpecialType == SpecialType.System_Delegate
                || call.TargetMethod.Name == "As"
                    && SymbolEqualityComparer.Default.Equals(
                        call.TargetMethod.ContainingType,
                        types.Unsafe
                    )
                    && call.Type?.TypeKind == TypeKind.Delegate,
            IPatternOperation pattern => Matched(pattern)?.TypeKind == TypeKind.Delegate
                && pattern.InputType.TypeKind != TypeKind.Delegate,
            _ => false,
        };
        if (!turned || InSeam(context.ContainingSymbol, types))
            return;
        context.ReportDiagnostic(
            Diagnostic.Create(
                Recovered,
                operation.Syntax.GetLocation(),
                operation.Syntax.ToString()
            )
        );
    }

    static ITypeSymbol? Matched(IPatternOperation pattern) =>
        pattern switch
        {
            IDeclarationPatternOperation declaration => declaration.MatchedType,
            ITypePatternOperation type => type.MatchedType,
            IRecursivePatternOperation recursive => recursive.MatchedType,
            _ => null,
        };

    static void Exposed(SymbolAnalysisContext context, Types types)
    {
        var symbol = context.Symbol;
        if (InSeam(symbol, types) || Has(symbol, types.Trusted))
            return;
        if (symbol is INamedTypeSymbol { IsRecord: true } record)
        {
            foreach (var constructor in record.InstanceConstructors)
            {
                foreach (var parameter in constructor.Parameters)
                {
                    if (
                        parameter.Type.TypeKind == TypeKind.Delegate
                        && UiCore.OfPrimaryConstructor(parameter)
                    )
                        Report(context, Kept, parameter, parameter.Name);
                }
            }
            return;
        }
        if (!Visible(symbol))
            return;
        switch (symbol)
        {
            case IFieldSymbol { IsConst: false, IsImplicitlyDeclared: false } field
                when Carries(field.Type) && (!field.IsReadOnly || Nested(field.Type)):
                Report(context, Taken, field, field.Name);
                break;
            case IPropertySymbol property
                when Carries(property.Type)
                    && (
                        Nested(property.Type)
                        || property.SetMethod is { } set && Visible(set)
                        || property.GetMethod is { } get && Overridable(get)
                    ):
                Report(context, Taken, property, property.Name);
                break;
            case IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor } method:
                if (Overridable(method) && Carries(method.ReturnType))
                    Report(context, Taken, method, method.Name);
                foreach (var parameter in method.Parameters)
                {
                    if (
                        Nested(parameter.Type)
                        || parameter.RefKind is RefKind.Out or RefKind.Ref
                            && Carries(parameter.Type)
                            && Overridable(method)
                    )
                        Report(context, Taken, parameter, parameter.Name);
                }
                break;
        }
    }

    static bool Carries(ITypeSymbol type) => type.TypeKind == TypeKind.Delegate || Nested(type);

    // A delegate an app puts in a collection it hands over is kept as surely as one it hands over alone.
    static bool Nested(ITypeSymbol type) =>
        type switch
        {
            { TypeKind: TypeKind.Delegate } => false,
            IArrayTypeSymbol array => Carries(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.Any(Carries),
            _ => false,
        };

    static void Report(
        SymbolAnalysisContext context,
        DiagnosticDescriptor descriptor,
        ISymbol symbol,
        string name
    )
    {
        if (symbol.Locations.FirstOrDefault(l => l.IsInSource) is { } location)
            context.ReportDiagnostic(Diagnostic.Create(descriptor, location, name));
    }

    static bool InSeam(ISymbol? symbol, Types types)
    {
        if (types.Holder is null)
            return false;
        for (
            var at = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
            at is not null;
            at = at.ContainingType
        )
        {
            if (
                Has(at, types.Holder)
                || SymbolEqualityComparer.Default.Equals(at.OriginalDefinition, types.Seam)
            )
                return true;
        }
        return false;
    }

    static bool InNameOf(IOperation operation)
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is INameOfOperation)
                return true;
        }
        return false;
    }
}
