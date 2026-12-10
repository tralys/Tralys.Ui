using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

sealed class UiCore
{
    public const int Kept = 1;
    public const int Compared = 2;

    const string CallerFile = "System.Runtime.CompilerServices.CallerFilePathAttribute";
    const string CallerLine = "System.Runtime.CompilerServices.CallerLineNumberAttribute";

    static readonly string[] HolderNames =
    [
        MetadataNames.Callback,
        MetadataNames.CallbackOfT,
        MetadataNames.Handler,
        MetadataNames.AsyncCallback,
        MetadataNames.AsyncCallbackOfT,
        MetadataNames.Query,
        MetadataNames.QueryOfArg,
        MetadataNames.KeyOf,
        MetadataNames.Order,
        MetadataNames.Slot,
        MetadataNames.SlotOfT,
    ];

    static readonly (string Name, string Source)[] HandleSources =
    [
        (MetadataNames.State, "ui.State"),
        (MetadataNames.NodeRef, "ui.Ref"),
        (MetadataNames.ScrollHandle, "ui.ScrollHandle"),
        (MetadataNames.NodeHandle, "node.Handle"),
        (MetadataNames.Host, "ui.Self"),
    ];

    UiCore(Compilation compilation, INamedTypeSymbol ui, INamedTypeSymbol component)
    {
        Ui = ui;
        Component = component;
        Scope = compilation.GetTypeByMetadataName(MetadataNames.Scope);
        UiKey = compilation.GetTypeByMetadataName(MetadataNames.UiKey);
        TextValue = compilation.GetTypeByMetadataName(MetadataNames.TextValue);
        LayoutAlgorithm = compilation.GetTypeByMetadataName(MetadataNames.LayoutAlgorithm);
        Pooled = compilation.GetTypeByMetadataName(MetadataNames.Pooled);
        UiModel = compilation.GetTypeByMetadataName(MetadataNames.UiModel);
        CommandExtensions = compilation.GetTypeByMetadataName(MetadataNames.CommandExtensions);
        Handle = compilation.GetTypeByMetadataName(MetadataNames.Handle);
        var holders = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(
            SymbolEqualityComparer.Default
        );
        foreach (var name in HolderNames)
            if (compilation.GetTypeByMetadataName(name) is { } holder)
                holders.Add(holder);
        Holders = holders.ToImmutable();
        var placement = compilation.GetTypeByMetadataName(MetadataNames.Placement);
        Placement = placement is null
            ? ImmutableDictionary<string, ITypeSymbol>.Empty
            : UiShapes
                .Members(placement)
                .ToImmutableDictionary(
                    p => UiShapes.Camel(p.Name),
                    p => p.Type,
                    StringComparer.Ordinal
                );
        Reserved = UiShapes.ReservedNames(placement);
    }

    public INamedTypeSymbol Ui { get; }

    public INamedTypeSymbol Component { get; }

    public INamedTypeSymbol? Scope { get; }

    public INamedTypeSymbol? UiKey { get; }

    public INamedTypeSymbol? TextValue { get; }

    public INamedTypeSymbol? LayoutAlgorithm { get; }

    public INamedTypeSymbol? Pooled { get; }

    public INamedTypeSymbol? UiModel { get; }

    public INamedTypeSymbol? CommandExtensions { get; }

    INamedTypeSymbol? Handle { get; }

    ImmutableHashSet<INamedTypeSymbol> Holders { get; }

    public bool IsHolderFactory(IMethodSymbol method) =>
        method.Name == "Of"
        && method.ContainingType?.OriginalDefinition is { } owner
        && Holders.Contains(owner);

    public bool IsHandle(ITypeSymbol? type) =>
        Handle is not null
        && type is INamedTypeSymbol named
        && named.AllInterfaces.Contains(Handle, SymbolEqualityComparer.Default);

    /// <summary>Where a handle of <paramref name="type"/> comes from, or null when it is no ui handle.</summary>
    public string? HandleSource(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol named || !IsHandle(named))
            return null;
        foreach (var (name, source) in HandleSources)
        {
            if (named.IsDefinition(name))
                return source;
        }
        return "the hook or member that makes it";
    }

    public ImmutableDictionary<string, ITypeSymbol> Placement { get; }

    // By type too: a call's own argument may share a placement member's name.
    public bool IsPlacement(IParameterSymbol parameter) =>
        Placement.TryGetValue(parameter.Name, out var type)
        && SymbolEqualityComparer.Default.Equals(parameter.Type, type);

    public ImmutableHashSet<string> Reserved { get; }

    public static UiCore? From(Compilation compilation) =>
        compilation.GetTypeByMetadataName(MetadataNames.Ui) is { } ui
        && compilation.GetTypeByMetadataName(MetadataNames.Component) is { } component
            ? new UiCore(compilation, ui, component)
            : null;

    public bool IsUi(ITypeSymbol? type) => SymbolEqualityComparer.Default.Equals(type, Ui);

    public bool TakesUi(IMethodSymbol method) =>
        Implemented(method, out _).Parameters.Any(p => IsUi(p.Type));

    public bool OnUi(IInvocationOperation invocation) =>
        invocation.TargetMethod.IsExtensionMethod
            ? invocation.TargetMethod.Parameters.Length > 0
                && IsUi(invocation.TargetMethod.Parameters[0].Type)
            : invocation.Instance is not null && IsUi(invocation.Instance.Type);

    public bool ReturnsScope(IMethodSymbol method) =>
        Scope is not null && SymbolEqualityComparer.Default.Equals(method.ReturnType, Scope);

    public bool CarriesIdentity(IInvocationOperation invocation) =>
        OnUi(invocation) && LineOf(invocation.TargetMethod) is not null;

    public bool IsHook(IMethodSymbol method) =>
        !method.IsExtensionMethod && IsUi(method.ContainingType) && !ReturnsScope(method);

    public bool IsFragment(IMethodSymbol method) =>
        !method.IsExtensionMethod && IsUi(method.ContainingType) && method.Name == "Fragment";

    // Fragment and ActionScope nodes take no part in layout, so the first node inside one is a component's root.
    public bool IsTransparent(IMethodSymbol method) =>
        !method.IsExtensionMethod
        && IsUi(method.ContainingType)
        && method.Name is "Fragment" or "ActionScope";

    public bool HasKey(IInvocationOperation invocation) =>
        invocation.Arguments.Any(a =>
            a.ArgumentKind != ArgumentKind.DefaultValue
            && SymbolEqualityComparer.Default.Equals(a.Parameter?.Type, UiKey)
        );

    public bool IsGeneratedShape(IMethodSymbol method)
    {
        var parameters = method.Parameters;
        return method.IsExtensionMethod
            && parameters.Length >= 4
            && IsUi(parameters[0].Type)
            && SymbolEqualityComparer.Default.Equals(parameters[parameters.Length - 3].Type, UiKey)
            && parameters[parameters.Length - 2].HasAttribute(CallerFile)
            && parameters[parameters.Length - 1].HasAttribute(CallerLine);
    }

    public bool IsRender(IMethodSymbol method)
    {
        for (var m = method.OverriddenMethod; m is not null; m = m.OverriddenMethod)
        {
            if (
                m.Name == "Render"
                && SymbolEqualityComparer.Default.Equals(
                    m.ContainingType.OriginalDefinition,
                    Component
                )
            )
                return true;
        }
        return false;
    }

    public bool IsStory(IMethodSymbol method) =>
        method
            is {
                MethodKind: MethodKind.Ordinary,
                IsStatic: true,
                ReturnsVoid: true,
                DeclaredAccessibility: Accessibility.Public,
                Parameters.Length: 1,
            }
        && IsUi(method.Parameters[0].Type)
        && method.ContainingType.HasAttribute(MetadataNames.StoriesAttribute);

    public static IParameterSymbol? FileOf(IMethodSymbol method) =>
        method.Parameters.FirstOrDefault(p =>
            p.Type.SpecialType == SpecialType.System_String && p.HasAttribute(CallerFile)
        );

    public static IParameterSymbol? LineOf(IMethodSymbol method) =>
        method.Parameters.FirstOrDefault(p =>
            p.Type.SpecialType == SpecialType.System_Int32 && p.HasAttribute(CallerLine)
        );

    public static int HoldingOf(ITypeParameterSymbol parameter) =>
        parameter.Attribute(MetadataNames.HeldAttribute)
            is { ConstructorArguments: { Length: 1 } arguments }
        && arguments[0].Value is { } value
            ? Convert.ToInt32(value, CultureInfo.InvariantCulture)
            : 0;

    public static bool Derives(ITypeSymbol type, INamedTypeSymbol baseType)
    {
        if (type is ITypeParameterSymbol parameter)
        {
            foreach (var constraint in parameter.ConstraintTypes)
                if (Derives(constraint, baseType))
                    return true;
            return false;
        }
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
            if (SymbolEqualityComparer.Default.Equals(at.OriginalDefinition, baseType))
                return true;
        return false;
    }

    public static IParameterSymbol? Captured(IFieldSymbol field) =>
        field is { IsImplicitlyDeclared: true, AssociatedSymbol: null }
        && field.Locations.FirstOrDefault() is { } at
            ? field
                .ContainingType.InstanceConstructors.SelectMany(c => c.Parameters)
                .FirstOrDefault(p => p.Locations.Contains(at))
            : null;

    public static bool OfPrimaryConstructor(IParameterSymbol parameter) =>
        parameter.ContainingSymbol
            is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
        && constructor.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is TypeDeclarationSyntax);

    public static IArgumentOperation? ArgumentOf(IAnonymousFunctionOperation lambda)
    {
        if (lambda.Parent is not IDelegateCreationOperation creation)
            return null;
        IOperation value = creation;
        var use = creation.Parent;
        while (
            use is IConversionOperation or ICoalesceOperation or ISwitchExpressionArmOperation
            || use is IConditionalOperation conditional && conditional.Condition != value
            || use is ISwitchExpressionOperation choice && choice.Value != value
        )
        {
            value = use;
            use = use.Parent;
        }
        return use as IArgumentOperation;
    }

    public static IOperation? WithoutConversions(IOperation? operation)
    {
        while (operation is IConversionOperation conversion)
            operation = conversion.Operand;
        return operation;
    }

    public static IMethodSymbol Definition(IMethodSymbol method)
    {
        method = (method.ReducedFrom ?? method).OriginalDefinition;
        return method.PartialImplementationPart ?? method;
    }

    // An extension member's static implementation shares its declaration; its name alone matches overloads too.
    public static IMethodSymbol Implemented(IMethodSymbol method, out bool receives)
    {
        method = Definition(method);
        receives = false;
        if (
            method.ContainingType is not { TypeKind: TypeKind.Extension, ContainingType: { } owner }
            || method.Locations.FirstOrDefault() is not { IsInSource: true } at
        )
            return method;
        foreach (var member in owner.GetMembers(method.Name))
        {
            if (member is IMethodSymbol implementation && implementation.Locations.Contains(at))
            {
                receives = !method.IsStatic && implementation.Parameters.Length > 0;
                return implementation;
            }
        }
        return method;
    }

    static readonly SymbolDisplayFormat PathFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        memberOptions: SymbolDisplayMemberOptions.IncludeContainingType
    );

    public static string Name(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } lambda => "a lambda in "
                + Name(lambda.ContainingSymbol),
            IMethodSymbol { MethodKind: MethodKind.LocalFunction } local => Name(
                local.ContainingSymbol
            )
                + "."
                + local.Name,
            IMethodSymbol { MethodKind: MethodKind.Constructor } constructor => "new "
                + constructor.ContainingType.ToDisplayString(PathFormat),
            _ => symbol.ToDisplayString(PathFormat),
        };

    public static int Order(ISymbol a, ISymbol b)
    {
        var x = a.Locations.FirstOrDefault();
        var y = b.Locations.FirstOrDefault();
        var byFile = string.CompareOrdinal(x?.SourceTree?.FilePath, y?.SourceTree?.FilePath);
        if (byFile != 0)
            return byFile;
        var bySpan = (x?.SourceSpan.Start ?? 0).CompareTo(y?.SourceSpan.Start ?? 0);
        return bySpan != 0
            ? bySpan
            : string.CompareOrdinal(a.ToDisplayString(), b.ToDisplayString());
    }

    public List<IInvocationOperation> ScopesAround(IOperation operation, out bool inLambda)
    {
        var scopes = new List<IInvocationOperation>();
        inLambda = false;
        var child = operation;
        for (
            var parent = operation.Parent;
            parent is not null;
            child = parent, parent = parent.Parent
        )
        {
            switch (parent)
            {
                case IAnonymousFunctionOperation or ILocalFunctionOperation:
                    inLambda = true;
                    return scopes;
                case IUsingOperation { Body: var body } use
                    when body == child && ScopeIn(use.Resources) is { } resource:
                    scopes.Add(resource);
                    break;
                case IBlockOperation block:
                    for (var i = block.Operations.IndexOf(child) - 1; i >= 0; i--)
                    {
                        if (
                            block.Operations[i] is IUsingDeclarationOperation declaration
                            && ScopeIn(declaration.DeclarationGroup) is { } declared
                        )
                            scopes.Add(declared);
                    }
                    break;
            }
        }
        return scopes;
    }

    // For a hook only a fragment counts as a scope, since node scopes don't scope hooks.
    public ILoopOperation? LoopAround(IOperation operation, bool hook)
    {
        var child = operation;
        for (
            var parent = operation.Parent;
            parent is not null;
            child = parent, parent = parent.Parent
        )
        {
            switch (parent)
            {
                case IAnonymousFunctionOperation or ILocalFunctionOperation:
                    return null;
                case ILoopOperation loop when loop.Body == child:
                    return loop;
                case IUsingOperation { Body: var body } use
                    when body == child && Bounds(ScopeIn(use.Resources), hook):
                    return null;
                case IBlockOperation block:
                    for (var i = block.Operations.IndexOf(child) - 1; i >= 0; i--)
                    {
                        if (
                            block.Operations[i] is IUsingDeclarationOperation declaration
                            && Bounds(ScopeIn(declaration.DeclarationGroup), hook)
                        )
                            return null;
                    }
                    break;
            }
        }
        return null;
    }

    bool Bounds(IInvocationOperation? scope, bool hook) =>
        scope is not null && (!hook || IsFragment(scope.TargetMethod));

    IInvocationOperation? ScopeIn(IOperation resources) =>
        resources
            .DescendantsAndSelf()
            .OfType<IInvocationOperation>()
            .FirstOrDefault(i => ReturnsScope(i.TargetMethod) && OnUi(i));
}
