using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Internal.Generators;

/// <summary>Writes the comparers of a <c>[Compared]</c> record struct, so none can drift from its fields: <c>Same</c>,
/// which says what <c>Equals</c> says without copying either record, and one method per reader the record names,
/// comparing only the fields that carry that reader in their <c>[Reads]</c>. Once a record names readers, a field
/// with no <c>[Reads]</c> fails the build (TRL4201), as does a reader no one declared (TRL4202). A field that is not
/// itself <c>[Compared]</c> compares by its type's equality, so one that would box fails it too (TRL4204).</summary>
[Generator(LanguageNames.CSharp)]
public sealed class ComparedGenerator : IIncrementalGenerator
{
    static readonly DiagnosticDescriptor Untagged = Descriptors.Correctness(
        "TRL4201",
        "A compared field names no reader",
        "'{0}' names no reader; give it [Reads(...)] with every comparer whose reader uses it, or [Reads] for none"
    );

    static readonly DiagnosticDescriptor Unknown = Descriptors.Correctness(
        "TRL4202",
        "A field names a reader its record doesn't declare",
        "'{0}' names reader '{1}', which its record's [Compared] doesn't declare"
    );

    static readonly DiagnosticDescriptor NotPartial = Descriptors.Correctness(
        "TRL4203",
        "A compared record or a type holding it is not partial",
        "'{0}' is not partial, so the comparers inside it can't be written"
    );

    static readonly DiagnosticDescriptor Boxing = Descriptors.Correctness(
        "TRL4204",
        "A compared field compares by boxing",
        "'{0}' is a '{1}', so comparing it boxes a '{2}'; make '{2}' IEquatable<{2}>, or give the field a [Compared] type"
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var records = context.SyntaxProvider.ForAttributeWithMetadataName(
            MetadataNames.ComparedAttribute,
            static (node, _) => node is RecordDeclarationSyntax or StructDeclarationSyntax,
            static (ctx, _) => Read((INamedTypeSymbol)ctx.TargetSymbol, ctx.Attributes[0])
        );
        context.RegisterSourceOutput(records, static (spc, record) => Emit(spc, record));
    }

    static Record Read(INamedTypeSymbol type, AttributeData compared)
    {
        var readers = Strings(compared);
        var fields = ImmutableArray.CreateBuilder<Field>();
        var problems = ImmutableArray.CreateBuilder<Problem>();
        foreach (var member in type.GetMembers())
        {
            if (member is not IFieldSymbol { IsStatic: false, IsConst: false } field)
                continue;
            var named = (ISymbol?)field.AssociatedSymbol ?? field;
            var location = LocationInfo.From(named.Locations.FirstOrDefault());
            var tag = named.Attribute(MetadataNames.ReadsAttribute);
            var tagged = tag is null ? ImmutableArray<string>.Empty : Strings(tag);
            if (tag is null && !readers.IsEmpty)
                problems.Add(new Problem(Untagged, location, named.Name));
            foreach (var reader in tagged)
                if (!readers.Contains(reader))
                    problems.Add(new Problem(Unknown, location, named.Name, reader));
            var isCompared = field.Type.HasAttribute(MetadataNames.ComparedAttribute);
            if (!isCompared && field.Type.BoxedOnCompare() is { } boxed)
                problems.Add(
                    new Problem(
                        Boxing,
                        location,
                        named.Name,
                        field.Type.ToDisplayString(),
                        boxed.ToDisplayString()
                    )
                );
            fields.Add(
                new Field(
                    named.Name,
                    field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    isCompared,
                    named is IPropertySymbol,
                    new EquatableArray<string>(tagged)
                )
            );
        }
        var owner = Owner.From(type);
        if (owner.NotPartial is { } whole)
            problems.Add(new Problem(NotPartial, owner.Location, whole));
        return new Record(
            owner,
            type.IsReadOnly,
            new EquatableArray<string>(readers),
            new EquatableArray<Field>(fields.ToImmutable()),
            new EquatableArray<Problem>(problems.ToImmutable())
        );
    }

    static ImmutableArray<string> Strings(AttributeData attribute)
    {
        if (
            attribute.ConstructorArguments.Length != 1
            || attribute.ConstructorArguments[0] is not { Kind: TypedConstantKind.Array } values
        )
            return ImmutableArray<string>.Empty;
        return values.Values.Select(v => v.Value as string).OfType<string>().ToImmutableArray();
    }

    static void Emit(SourceProductionContext context, Record record)
    {
        if (!record.Problems.Items.IsEmpty)
        {
            foreach (var problem in record.Problems.Items)
                problem.Report(context);
            return;
        }
        var w = new CodeWriter();
        Output.Header(w);
        var scopes = record.Owner.Open(w);
        var modifier = record.IsReadOnly ? "" : "readonly ";
        w.Line("/// <summary>What <c>Equals</c> says, without copying either.</summary>");
        Comparer(w, modifier, "Same", record, static _ => true);
        foreach (var reader in record.Readers.Items)
        {
            w.Line();
            w.Line(
                $"/// <summary>Whether every field <c>{reader}</c> reads is the same.</summary>"
            );
            Comparer(w, modifier, reader, record, field => field.Readers.Items.Contains(reader));
        }
        Owner.Close(scopes);
        Output.Add(context, Output.HintName(record.Owner.Key, "Compared.g.cs"), w.ToString());
    }

    static void Comparer(
        CodeWriter w,
        string modifier,
        string name,
        Record record,
        Func<Field, bool> reads
    )
    {
        var compared = record.Fields.Items.Where(reads).ToList();
        if (compared.Count == 0)
        {
            w.Line($"internal {modifier}bool {name}(in {record.Owner.Fqn} other) => true;");
            return;
        }
        w.Line($"internal {modifier}bool {name}(in {record.Owner.Fqn} other) =>");
        using (w.Indented())
        {
            for (var i = 0; i < compared.Count; i++)
            {
                var field = compared[i];
                var prefix = i == 0 ? "" : "&& ";
                var suffix = i == compared.Count - 1 ? ";" : "";
                w.Line(
                    field.IsCompared
                        ? $"{prefix}{field.Name}.Same({(field.IsProperty ? "" : "in ")}other.{field.Name}){suffix}"
                        : $"{prefix}global::System.Collections.Generic.EqualityComparer<{field.Type}>.Default.Equals({field.Name}, other.{field.Name}){suffix}"
                );
            }
        }
    }

    readonly record struct Field(
        string Name,
        string Type,
        bool IsCompared,
        bool IsProperty,
        EquatableArray<string> Readers
    );

    readonly record struct Record(
        Owner Owner,
        bool IsReadOnly,
        EquatableArray<string> Readers,
        EquatableArray<Field> Fields,
        EquatableArray<Problem> Problems
    );
}
