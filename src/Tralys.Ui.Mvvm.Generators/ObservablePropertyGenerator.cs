using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Mvvm.Generators;

/// <summary>Emits the body of every <c>[ObservableProperty]</c> partial property: a backing field, the change hook
/// and the cached args it raises.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class ObservablePropertyGenerator : IIncrementalGenerator
{
    const string Args = "global::System.ComponentModel.PropertyChangedEventArgs";

    static readonly DiagnosticDescriptor OwnerNotPartial = Descriptors.Correctness(
        "TRL3201",
        "Observable property owner must be partial",
        "'{0}' must be declared partial for its observable properties to be generated"
    );

    static readonly DiagnosticDescriptor OwnerFileLocal = Descriptors.Correctness(
        "TRL3207",
        "Observable property owner is file-local",
        "'{0}' is file-local, but its observable properties are generated in a file of their own"
    );

    static readonly DiagnosticDescriptor NotObservableObject = Descriptors.Correctness(
        "TRL3202",
        "Observable property owner must be an ObservableObject",
        "'{0}' does not derive from Tralys.Ui.Mvvm.ObservableObject, which raises the changes of '{1}'"
    );

    static readonly DiagnosticDescriptor NotPartialInstance = Descriptors.Correctness(
        "TRL3203",
        "Observable property must be a partial instance property with no body",
        "'{0}' must be a partial instance property with no body of its own for its body to be generated"
    );

    static readonly DiagnosticDescriptor NotEquatable = Descriptors.Correctness(
        "TRL3204",
        "Struct observable property type must be equatable",
        "'{0}' is a '{1}', so '{2}' must implement IEquatable<{2}>; comparing it otherwise boxes on every set"
    );

    static readonly DiagnosticDescriptor UnknownDependent = Descriptors.Correctness(
        "TRL3205",
        "Notified property does not exist",
        "'{0}' names '{1}' in [NotifyPropertyChangedFor], but its type has no property '{1}'"
    );

    static readonly DiagnosticDescriptor SetterCallbackTaken = Descriptors.Hint(
        "TRL3206",
        "Setter callback name is taken",
        "'{0}' gets no '{1}' setter callback, since its type already has a member named '{1}'"
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var properties = context
            .SyntaxProvider.ForAttributeWithMetadataName(
                MetadataNames.ObservablePropertyAttribute,
                static (node, _) => node is PropertyDeclarationSyntax,
                static (ctx, _) =>
                    Read(
                        (IPropertySymbol)ctx.TargetSymbol,
                        (PropertyDeclarationSyntax)ctx.TargetNode,
                        ctx.SemanticModel.Compilation.GetTypeByMetadataName(
                            MetadataNames.CallbackOfT
                        )
                            is not null
                    )
            )
            .ByOwner();

        context.RegisterSourceOutput(
            properties,
            static (spc, owned) =>
            {
                foreach (var model in owned.Items)
                    model.Warning?.Report(spc);
                OwnerOutput.Emit(
                    spc,
                    owned.Items,
                    OwnerNotPartial,
                    OwnerFileLocal,
                    "ObservableProperties.g.cs",
                    Source
                );
            }
        );
    }

    static Model Read(
        IPropertySymbol property,
        PropertyDeclarationSyntax declaration,
        bool hasCallback
    )
    {
        var owner = property.ContainingType;
        var location = LocationInfo.From(property.Locations.FirstOrDefault());
        var dependents = property
            .GetAttributes()
            .Where(GeneratedMembers.IsNotifyPropertyChangedFor)
            .Select(a =>
                a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is string name
                    ? name
                    : ""
            )
            .ToImmutableArray();

        Problem? problem = null;
        if (
            !declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            || property.IsStatic
            || property.PartialImplementationPart is not null
        )
            problem = new Problem(NotPartialInstance, location, property.Name);
        else if (!owner.DerivesFrom(MetadataNames.ObservableObject))
            problem = new Problem(
                NotObservableObject,
                location,
                owner.ToDisplayString(),
                property.Name
            );
        else if (property.Type.BoxedOnCompare() is { } boxed)
            problem = new Problem(
                NotEquatable,
                location,
                property.Name,
                property.Type.ToDisplayString(),
                boxed.ToDisplayString()
            );
        else if (dependents.FirstOrDefault(name => !HasProperty(owner, name)) is { } unknown)
            problem = new Problem(UnknownDependent, location, property.Name, unknown);

        var setter = property.SetMethod is { IsInitOnly: false } method ? method : null;
        var writable = setter is not null;
        var callbackName = GeneratedMembers.Setter(property.Name);
        Problem? warning = null;
        string? callback = null;
        if (problem is null && setter is not null && hasCallback)
        {
            if (MembersNamed(owner, callbackName).Any())
                warning = new Problem(SetterCallbackTaken, location, property.Name, callbackName);
            else
                callback = SyntaxFacts.GetText(setter.DeclaredAccessibility);
        }

        return new Model(
            Owner.From(owner),
            property.Name,
            property.Type.FqNullable(),
            PropertyShape.Hook(owner, property.Name, property.Type),
            PropertyShape.Coerce(owner, property.Name, property.Type),
            new EquatableArray<string>(dependents),
            problem,
            Accessors.From(property, declaration),
            IndexOf(owner, property),
            writable,
            callback,
            warning
        );
    }

    // Indices run on past what the type and its bases observe by hand and its bases' properties, so none shares a bit.
    static int IndexOf(INamedTypeSymbol owner, IPropertySymbol property)
    {
        var index = ByHand(owner);
        for (var t = owner.BaseType; t is not null; t = t.BaseType)
            index += ByHand(t) + t.GetMembers().Count(IsObservable);

        foreach (var member in owner.GetMembers())
        {
            if (SymbolEqualityComparer.Default.Equals(member, property))
                return index;
            if (IsObservable(member))
                index++;
        }
        return index;
    }

    static int ByHand(INamedTypeSymbol type) =>
        type.Attribute(MetadataNames.ObservedByHandAttribute)
            is { ConstructorArguments.Length: 1 } byHand
        && byHand.ConstructorArguments[0].Value is int count
        && count > 0
            ? count
            : 0;

    static bool IsObservable(ISymbol member) =>
        member is IPropertySymbol { IsStatic: false } property
        && property.HasAttribute(MetadataNames.ObservablePropertyAttribute);

    static bool HasProperty(INamedTypeSymbol type, string name) =>
        MembersNamed(type, name).OfType<IPropertySymbol>().Any();

    static IEnumerable<ISymbol> MembersNamed(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
        {
            foreach (var member in t.GetMembers(name))
                yield return member;
        }
    }

    static string Source(Owner owner, List<Model> models)
    {
        var w = new CodeWriter();
        Output.Header(w);
        w.Line("#pragma warning disable CS9258");
        var scopes = owner.Open(w);

        var raised = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var model in models)
        {
            raised.Add(model.Name);
            foreach (var dependent in model.Dependents.Items)
                raised.Add(dependent);
        }
        foreach (var name in raised)
            w.Line(
                $"static readonly {Args} {ArgsField(name)} = global::Tralys.Ui.Mvvm.PropertyChangedArgs.For({Literals.Quote(name)});"
            );

        foreach (var model in models)
        {
            w.Line();
            WriteProperty(w, owner, model);
        }
        Owner.Close(scopes);
        return w.ToString();
    }

    static void WriteProperty(CodeWriter w, Owner owner, Model m)
    {
        var accessors = m.Accessors;
        var writer = WriterField(m.Name);
        using (w.Block($"{accessors.Modifiers} {m.Type} {Literals.Identifier(m.Name)}"))
        {
            if (accessors.GetterModifier is { } getter)
            {
                using (w.Block($"{getter}get"))
                {
                    w.Line($"global::Tralys.Ui.Mvvm.Observation.Read(this, {m.Index});");
                    w.Line("return field;");
                }
            }
            if (accessors.SetterKeyword is { } setter)
            {
                using (w.Block($"{accessors.SetterModifier}{setter}"))
                {
                    if (m.Writable)
                    {
                        w.Line(
                            $"if (global::Tralys.Ui.Mvvm.Observation.Defers(this, value, global::Tralys.Ui.Callback<{m.Type}>.Of(this, {writer})))"
                        );
                        using (w.Indented())
                            w.Line("return;");
                    }
                    if (m.Coerce.Implemented)
                        w.Line($"{GeneratedMembers.Coerce(m.Name)}(field, ref value);");
                    w.Line(
                        $"if (global::System.Collections.Generic.EqualityComparer<{m.Type}>.Default.Equals(field, value))"
                    );
                    using (w.Indented())
                        w.Line("return;");
                    w.Line();
                    if (m.Hook.Implemented)
                    {
                        w.Line("var oldValue = field;");
                        w.Line("field = value;");
                        w.Line($"{GeneratedMembers.Hook(m.Name)}(oldValue, value);");
                    }
                    else
                        w.Line("field = value;");
                    var dependents = m.Dependents.Items.IsEmpty
                        ? ""
                        : $", [{string.Join(", ", m.Dependents.Items.Select(ArgsField))}]";
                    w.Line($"OnPropertyChanged({m.Index}, {ArgsField(m.Name)}{dependents});");
                }
            }
        }

        if (m.Writable)
        {
            w.Line();
            w.Line(
                $"static readonly global::System.Action<{owner.Fqn}, {m.Type}> {writer} = static (owner, value) => owner.{Literals.Identifier(m.Name)} = value;"
            );
        }

        if (m.Callback is { } accessibility)
        {
            w.Line();
            w.Line(
                $"/// <summary>Sets <see cref=\"{Literals.Identifier(m.Name)}\"/> to the value it is invoked with.</summary>"
            );
            w.Line(
                $"{accessibility} global::Tralys.Ui.Callback<{m.Type}> {GeneratedMembers.Setter(m.Name)} => global::Tralys.Ui.Callback<{m.Type}>.Of(this, {writer});"
            );
        }

        if (m.Hook.Declaration is { } declaration)
        {
            w.Line();
            w.Line(declaration);
        }

        if (m.Coerce.Declaration is { } coercion)
        {
            w.Line();
            w.Line(coercion);
        }
    }

    static string ArgsField(string name) => "__" + name + "Changed";

    static string WriterField(string name) => "__Write" + name;

    readonly record struct Model(
        Owner Owner,
        string Name,
        string Type,
        HookShape Hook,
        HookShape Coerce,
        EquatableArray<string> Dependents,
        Problem? Problem,
        Accessors Accessors,
        int Index,
        bool Writable,
        string? Callback,
        Problem? Warning
    ) : IOwnedMember;
}
