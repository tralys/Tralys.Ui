using System.Reflection;
using Microsoft.CodeAnalysis;
using Tralys.Ui.Internal.Generators;

namespace Tralys.Ui.Generators.Tests;

public sealed class ComparedGeneratorTests
{
    const string Attributes = """
        using System;

        namespace Tralys.Ui
        {
            [AttributeUsage(AttributeTargets.Struct)]
            sealed class ComparedAttribute(params string[] readers) : Attribute;

            [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
            sealed class ReadsAttribute(params string[] readers) : Attribute;
        }

        """;

    [Test]
    public async Task A_readers_comparer_reads_only_the_fields_tagged_with_it_and_Same_reads_every_field()
    {
        const string source =
            Attributes
            + """
                namespace Sample
                {
                    [Tralys.Ui.Compared("DrawsLike")]
                    public partial record struct Look
                    {
                        [Tralys.Ui.Reads("DrawsLike")]
                        public int Color;

                        [Tralys.Ui.Reads]
                        public string? Id;
                    }
                }
                """;

        var look =
            Harness.Load(new ComparedGenerator(), source).GetType("Sample.Look")
            ?? throw new InvalidOperationException("No Look was compiled.");

        await Assert.That(Compare(look, "DrawsLike", (1, "a"), (1, "b"))).IsTrue();
        await Assert.That(Compare(look, "DrawsLike", (1, "a"), (2, "a"))).IsFalse();
        await Assert.That(Compare(look, "Same", (1, "a"), (1, "b"))).IsFalse();
        await Assert.That(Compare(look, "Same", (1, "a"), (1, "a"))).IsTrue();
    }

    [Test]
    public async Task A_field_with_no_reader_an_undeclared_one_or_one_that_boxes_and_a_record_that_is_not_partial_fail_the_build()
    {
        const string source =
            Attributes
            + """
                namespace Sample
                {
                    public struct Spot
                    {
                        public int X;
                    }

                    [Tralys.Ui.Compared("DrawsLike")]
                    public partial record struct Look
                    {
                        public int Untagged;

                        [Tralys.Ui.Reads("LaysOutLike")]
                        public int Misnamed;

                        [Tralys.Ui.Reads]
                        public Spot? Boxed;
                    }

                    [Tralys.Ui.Compared]
                    public record struct Whole
                    {
                        public int Value;
                    }
                }
                """;

        var diagnostics = Harness.Diagnostics(new ComparedGenerator(), source);

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(Harness.Located)
            )
            .IsEquivalentTo([
                ("TRL4201", Harness.LineOf(source, "int Untagged")),
                ("TRL4202", Harness.LineOf(source, "int Misnamed")),
                ("TRL4204", Harness.LineOf(source, "Spot? Boxed")),
                ("TRL4203", Harness.LineOf(source, "record struct Whole")),
            ]);
        await Assert
            .That(diagnostics.Single(d => d.Id == "TRL4204").GetMessage())
            .Contains("IEquatable<Sample.Spot>");
    }

    [Test]
    public async Task A_generic_record_and_records_named_alike_but_for_case_all_get_comparers_that_compile()
    {
        const string source =
            Attributes
            + """
                namespace Sample
                {
                    [Tralys.Ui.Compared]
                    public partial record struct Pair<T>
                    {
                        public T First;
                    }

                    [Tralys.Ui.Compared]
                    public partial record struct Look
                    {
                        public int Color;
                    }

                    [Tralys.Ui.Compared]
                    public partial record struct LOOK
                    {
                        public int Color;
                    }

                    static class Uses
                    {
                        public static bool All() =>
                            new Pair<int>().Same(default)
                            && new Look().Same(default)
                            && new LOOK().Same(default);
                    }
                }
                """;

        var reported = Harness
            .Diagnostics(new ComparedGenerator(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error);

        await Assert.That(reported).IsEmpty();
    }

    static bool Compare(
        Type type,
        string comparer,
        (int Color, string Id) a,
        (int Color, string Id) b
    )
    {
        var method =
            type.GetMethod(comparer, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"No {comparer} was written.");
        return method.Invoke(Make(type, a), [Make(type, b)]) is true;
    }

    static object Make(Type type, (int Color, string Id) values)
    {
        var made = Activator.CreateInstance(type) ?? throw new InvalidOperationException();
        Field(type, "Color").SetValue(made, values.Color);
        Field(type, "Id").SetValue(made, values.Id);
        return made;
    }

    static FieldInfo Field(Type type, string name) =>
        type.GetField(name) ?? throw new InvalidOperationException($"No {name} field.");
}
