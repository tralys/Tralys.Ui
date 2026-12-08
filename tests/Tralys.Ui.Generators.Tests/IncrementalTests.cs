using Microsoft.CodeAnalysis;
using Tralys.Ui.Generators.Components;
using Tralys.Ui.Generators.Stories;
using Tralys.Ui.Mvvm.Generators;

namespace Tralys.Ui.Generators.Tests;

public sealed class IncrementalTests
{
    const string Alpha = """
        namespace Sample;

        public sealed partial class Alpha : Tralys.Ui.Mvvm.ObservableObject
        {
            [Tralys.Ui.Mvvm.ObservableProperty]
            public partial int Count { get; set; }

            [Tralys.Ui.Mvvm.DelegateCommand]
            void Add() => Count++;
        }
        """;

    const string Beta = """
        namespace Sample;

        public sealed partial class Beta : Tralys.Ui.Mvvm.ObservableObject
        {
            [Tralys.Ui.Mvvm.ObservableProperty]
            public partial string? Name { get; set; }
        }
        """;

    [Test]
    public async Task AnEditElsewhere_LeavesEveryOutputCached_AndAnEditToOneOwner_ReemitsOnlyThatOwner()
    {
        var compilation = Harness.Compile(
            ("Alpha.cs", Alpha),
            ("Beta.cs", Beta),
            ("Other.cs", "namespace Sample; static class Other { }")
        );
        var driver = Harness
            .Tracking([new ObservablePropertyGenerator(), new DelegateCommandGenerator()])
            .RunGenerators(compilation);

        var other = compilation.SyntaxTrees.Single(t => t.FilePath == "Other.cs");
        compilation = compilation.ReplaceSyntaxTree(
            other,
            Harness.Edited(other, "namespace Sample; static class Other { static int _x; }")
        );
        driver = driver.RunGenerators(compilation);
        var afterOther = Steps(driver.GetRunResult());

        var beta = compilation.SyntaxTrees.Single(t => t.FilePath == "Beta.cs");
        compilation = compilation.ReplaceSyntaxTree(
            beta,
            Harness.Edited(beta, Beta.Replace("string? Name", "string? Title"))
        );
        driver = driver.RunGenerators(compilation);
        var afterBeta = Steps(driver.GetRunResult())
            .Where(s => s.Generator == nameof(ObservablePropertyGenerator))
            .ToList();

        await Assert.That(afterOther.Where(s => s.Reemitted)).IsEmpty();
        await Assert.That(afterBeta.Count(s => s.Reemitted)).IsEqualTo(1);
        await Assert.That(afterBeta.Count(s => !s.Reemitted)).IsEqualTo(1);
    }

    static IEnumerable<(string Generator, bool Reemitted)> Steps(GeneratorDriverRunResult run) =>
        run.Results.SelectMany(result =>
            result.TrackedOutputSteps.Values.SelectMany(steps =>
                steps.Select(step =>
                    (
                        result.Generator.GetGeneratorType().Name,
                        step.Outputs.Any(output =>
                            output.Reason
                                is not (
                                    IncrementalStepRunReason.Cached
                                    or IncrementalStepRunReason.Unchanged
                                )
                        )
                    )
                )
            )
        );

    [Test]
    public async Task An_edit_elsewhere_leaves_the_component_calls_and_the_story_registry_cached()
    {
        var compilation = Harness.Compile(
            (
                "Badge.cs",
                """
                using Tralys.Ui;

                namespace Sample;

                public readonly record struct BadgeProps
                {
                    public TextValue Label { get; init; }
                }

                public sealed class Badge : Component<BadgeProps>
                {
                    protected override void Render(Ui ui, in BadgeProps p) { }
                }

                [Stories<Badge>("Samples")]
                static class BadgeStories
                {
                    /// <summary>A badge.</summary>
                    [FramePath]
                    public static void Plain(Ui ui) { }
                }
                """
            ),
            ("Other.cs", "namespace Sample; static class Other { }")
        );
        var driver = Harness
            .Tracking([new ComponentCallGenerator(), new StoryRegistryGenerator()])
            .RunGenerators(compilation);

        var other = compilation.SyntaxTrees.Single(t => t.FilePath == "Other.cs");
        compilation = compilation.ReplaceSyntaxTree(
            other,
            Harness.Edited(other, "namespace Sample; static class Other { static int _x; }")
        );
        driver = driver.RunGenerators(compilation);
        var steps = Steps(driver.GetRunResult()).ToList();

        await Assert.That(steps.Select(s => s.Generator).Distinct().Count()).IsEqualTo(2);
        await Assert.That(steps.Where(s => s.Reemitted)).IsEmpty();
    }

    [Test]
    public async Task An_edit_elsewhere_leaves_the_theme_compilers_output_cached()
    {
        var compilation = Harness.Compile(("Other.cs", "namespace Sample; static class Other { }"));
        var tokens = Path.Combine(AppContext.BaseDirectory, "Tokens");
        var driver = Harness
            .Tracking(
                [new Tralys.Ui.Generators.Theming.ThemeTokenGenerator()],
                [
                    .. Directory
                        .EnumerateFiles(tokens, "*.json", SearchOption.AllDirectories)
                        .Select(path => new Harness.Text(
                            "/app/tokens/" + Path.GetRelativePath(tokens, path).Replace('\\', '/'),
                            File.ReadAllText(path)
                        )),
                ]
            )
            .RunGenerators(compilation);

        var other = compilation.SyntaxTrees.Single(t => t.FilePath == "Other.cs");
        compilation = compilation.ReplaceSyntaxTree(
            other,
            Harness.Edited(other, "namespace Sample; static class Other { static int _x; }")
        );
        driver = driver.RunGenerators(compilation);
        var reasons = driver
            .GetRunResult()
            .Results.Single()
            .TrackedOutputSteps.SelectMany(static step => step.Value)
            .SelectMany(static step => step.Outputs)
            .Select(static output => output.Reason)
            .ToList();

        await Assert.That(reasons).IsNotEmpty();
        await Assert
            .That(reasons)
            .All()
            .Satisfy(static reason =>
                reason.IsIn(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged)
            );
    }
}
