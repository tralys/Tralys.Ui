using Microsoft.CodeAnalysis;
using Tralys.Ui.Generators.Stories;

namespace Tralys.Ui.Generators.Tests;

public sealed class GeneratorTests
{
    [Test]
    public async Task A_story_key_registered_twice_is_an_error_at_each_story()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            [Stories<Ui>("Samples")]
            static class FirstStories
            {
                [FramePath]
                public static void Plain(Ui ui) { }

                [FramePath]
                public static void Wide(Ui ui) { }
            }

            [Stories<Ui>("Samples")]
            static class SecondStories
            {
                [FramePath]
                public static void Plain(Ui ui) => ui.Text("second");
            }
            """;

        Harness.Generate(source, out var reported);

        await Assert
            .That(reported.Select(Harness.Located))
            .IsEquivalentTo([
                ("TRL3013", Harness.LineOf(source, "Plain(Ui ui) { }")),
                ("TRL3013", Harness.LineOf(source, "Plain(Ui ui) =>")),
            ]);
    }

    [Test]
    public async Task A_story_carries_its_doc_summary_as_plain_text_and_its_file_and_line_under_the_story_root()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public sealed class Gauge;

            [Stories<Gauge>("Samples")]
            static class GaugeStories
            {
                /// <summary>A <see cref="Gauge"/> drawn in
                /// <c>two</c> lines.</summary>
                [FramePath]
                public static void Plain(Ui ui) { }
            }
            """;

        var registry = await Assert
            .That(
                Harness
                    .Load(
                        new StoryRegistryGenerator(),
                        source,
                        buildProperties: new Dictionary<string, string>
                        {
                            ["TralysStoryRoot"] = "/repo/",
                        },
                        path: "/repo/samples/GaugeStories.cs"
                    )
                    .GetType("StoryRegistry")
            )
            .IsNotNull();
        var all = await Assert.That(registry.GetProperty("All")?.GetValue(null)).IsNotNull();
        var story = ((IReadOnlyList<Story>)all).Single();

        await Assert.That(story.Description).IsEqualTo("A Gauge drawn in two lines.");
        await Assert.That(story.SourcePath).IsEqualTo("samples/GaugeStories.cs");
        await Assert.That(story.SourceLine).IsEqualTo(Harness.LineOf(source, "Plain(Ui ui)") + 1);
    }

    [Test]
    public async Task A_generic_component_and_a_generic_part_compile_with_their_constraints()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct ListProps<TItem>
                where TItem : class, new()
            {
                public TItem? Selected { get; init; }
            }

            public sealed partial class Picker<TItem> : Component<ListProps<TItem>>
                where TItem : class, new()
            {
                protected override void Render(Ui ui, in ListProps<TItem> p) { }
            }

            public static partial class Lists
            {
                public sealed partial class Row<TItem> : Component<ListProps<TItem>>
                    where TItem : class, new()
                {
                    protected override void Render(Ui ui, in ListProps<TItem> p) { }
                }
            }

            public sealed class Choice;

            public sealed class Form : Component<ListProps<Choice>>
            {
                protected override void Render(Ui ui, in ListProps<Choice> p)
                {
                    ui.Picker(selected: p.Selected);
                    ui.ListsRow(selected: p.Selected);
                }
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            .IsEmpty();
    }

    [Test]
    public async Task A_nested_component_beside_a_generic_one_of_its_name_keeps_its_call_class_name_and_both_compile()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct ChipProps
            {
                public string? Label { get; init; }
            }

            public readonly record struct ChipProps<TItem>
            {
                public TItem? Item { get; init; }
            }

            public static partial class Outer
            {
                public sealed class Chip : Component<ChipProps>
                {
                    protected override void Render(Ui ui, in ChipProps p) { }
                }

                public sealed partial class Chip<TItem> : Component<ChipProps<TItem>>
                {
                    protected override void Render(Ui ui, in ChipProps<TItem> p) { }
                }
            }

            public sealed class Board : Component<ChipProps>
            {
                protected override void Render(Ui ui, in ChipProps p)
                {
                    OuterChipCalls.OuterChip(ui, label: p.Label);
                    ui.OuterChip<int>(item: 3);
                }
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            .IsEmpty();
    }

    [Test]
    public async Task Components_in_one_namespace_spelled_alike_across_nesting_all_compile_their_calls()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct ChipProps
            {
                public string? Label { get; init; }
            }

            public readonly record struct BadgeProps
            {
                public int Count { get; init; }
            }

            public static class Outer
            {
                public sealed class Chip : Component<ChipProps>
                {
                    protected override void Render(Ui ui, in ChipProps p) { }
                }
            }

            public sealed class OuterChip : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) { }
            }

            public sealed class Outer_Chip : Component<ChipProps>
            {
                protected override void Render(Ui ui, in ChipProps p) { }
            }

            public sealed class Board : Component<ChipProps>
            {
                protected override void Render(Ui ui, in ChipProps p)
                {
                    ui.OuterChip(label: p.Label);
                    ui.OuterChip(count: 3);
                    ui.Outer_Chip(label: p.Label);
                }
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            .IsEmpty();
    }

    [Test]
    public async Task A_file_local_component_story_subject_or_stories_class_gets_no_call_or_registration()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct SecretProps
            {
                public int Count { get; init; }
            }

            file sealed class Secret : Component<SecretProps>
            {
                protected override void Render(Ui ui, in SecretProps p) { }
            }

            [Stories<Secret>("Samples")]
            static class SecretStories
            {
                [FramePath]
                public static void Plain(Ui ui) { }
            }

            public sealed class Gauge;

            [Stories<Gauge>("Samples")]
            file static class LocalStories
            {
                [FramePath]
                public static void Plain(Ui ui) { }
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(
                compiled
                    .GetDiagnostics()
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => d.ToString())
            )
            .IsEmpty();
    }

    [Test]
    public async Task A_partial_component_whose_base_list_is_on_a_later_part_compiles_its_call()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct BadgeProps
            {
                public int Count { get; init; }
            }

            public sealed partial class Badge;

            public sealed partial class Badge : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) { }
            }

            public sealed class Board : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) => ui.Badge(count: p.Count);
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            .IsEmpty();
    }

    [Test]
    public async Task A_project_without_Tralys_Analyzers_compiles_its_component_calls()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct BadgeProps
            {
                public int Count { get; init; }
            }

            public sealed class Badge : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) { }
            }

            public sealed class Board : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) => ui.Badge(count: p.Count);
            }
            """;

        var compiled = Harness.Generate(source, out _, tralysAnalyzers: false);

        await Assert
            .That(compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            .IsEmpty();
    }

    [Test]
    public async Task A_component_whose_props_take_a_nullable_type_argument_compiles_its_call_without_a_warning()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct ChoiceProps<TItem>
            {
                public TItem Value { get; init; }
            }

            public sealed class Choice : Component<ChoiceProps<string?>>
            {
                protected override void Render(Ui ui, in ChoiceProps<string?> p) { }
            }

            public sealed class Board : Component<ChoiceProps<int>>
            {
                protected override void Render(Ui ui, in ChoiceProps<int> p) => ui.Choice(value: null);
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(
                compiled
                    .GetDiagnostics()
                    .Where(d => d.Severity >= DiagnosticSeverity.Warning)
                    .Select(d => d.ToString())
            )
            .IsEmpty();
    }

    [Test]
    public async Task A_caller_with_nullable_disabled_compiles_its_generic_and_reference_props_calls_without_a_warning()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct TagProps<TItem>
            {
                public TItem Item { get; init; }

                public string Label { get; init; }
            }

            public sealed partial class Tag<TItem> : Component<TagProps<TItem>>
            {
                protected override void Render(Ui ui, in TagProps<TItem> p) { }
            }

            public sealed class Board : Component<TagProps<string>>
            {
                protected override void Render(Ui ui, in TagProps<string> p)
                {
                    ui.Tag<string>();
                    ui.Tag<string>(item: null, label: null);
                }
            }
            """;

        var compiled = Harness.Generate(source, out _, NullableContextOptions.Disable);

        await Assert
            .That(
                compiled
                    .GetDiagnostics()
                    .Where(d => d.Severity >= DiagnosticSeverity.Warning)
                    .Select(d => d.ToString())
            )
            .IsEmpty();
    }

    [Test]
    public async Task A_required_prop_is_a_leading_argument_a_call_cannot_leave_out()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            public readonly record struct BadgeProps
            {
                public int Count { get; init; }

                public required string Label { get; init; }
            }

            public sealed class Badge : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p) { }
            }

            public sealed class Board : Component<BadgeProps>
            {
                protected override void Render(Ui ui, in BadgeProps p)
                {
                    ui.Badge("kept", count: 2);
                    ui.Badge(count: 3);
                }
            }
            """;

        var compiled = Harness.Generate(source, out _);

        await Assert
            .That(
                compiled
                    .GetDiagnostics()
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(Harness.Located)
            )
            .IsEquivalentTo([("CS7036", Harness.LineOf(source, "ui.Badge(count: 3)"))]);
    }
}
