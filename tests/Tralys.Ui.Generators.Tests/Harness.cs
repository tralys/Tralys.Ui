using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Tralys.Ui.Generators.Components;
using Tralys.Ui.Generators.Stories;

namespace Tralys.Ui.Generators.Tests;

static class Harness
{
    static readonly MetadataReference[] References =
    [
        .. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "harness.references"))
            .Select(path => MetadataReference.CreateFromFile(path)),
    ];

    static readonly CSharpParseOptions Parse = new(LanguageVersion.Preview);

    const string FramePathAttributesFile = "FramePathAttributes.g.cs";

    // Tralys.Analyzers generates these into each assembly that references it.
    const string FramePathAttributes = """
        global using Tralys.Analyzers;

        namespace Tralys.Analyzers
        {
            [global::System.AttributeUsage(global::System.AttributeTargets.All, Inherited = false)]
            internal sealed class FramePathAttribute : global::System.Attribute;

            [global::System.AttributeUsage(global::System.AttributeTargets.All, Inherited = false)]
            internal sealed class ColdPathAttribute : global::System.Attribute;
        }
        """;

    static readonly CSharpCompilationOptions Options = new(
        OutputKind.DynamicallyLinkedLibrary,
        nullableContextOptions: NullableContextOptions.Enable
    );

    public static Compilation Run(
        IIncrementalGenerator[] generators,
        Compilation compilation,
        out ImmutableArray<Diagnostic> reported,
        ImmutableArray<AdditionalText> additionalTexts = default,
        IReadOnlyDictionary<string, string>? buildProperties = null
    )
    {
        CSharpGeneratorDriver
            .Create(
                [.. generators.Select(GeneratorExtensions.AsSourceGenerator)],
                additionalTexts.IsDefault ? [] : additionalTexts,
                Parse,
                buildProperties is null ? null : new BuildProperties(buildProperties)
            )
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out reported);
        return output;
    }

    public static Compilation Generate(
        string source,
        out ImmutableArray<Diagnostic> reported,
        NullableContextOptions nullable = NullableContextOptions.Enable,
        IEnumerable<MetadataReference>? references = null,
        bool tralysAnalyzers = true
    ) =>
        Run(
            [new ComponentCallGenerator(), new StoryRegistryGenerator()],
            (tralysAnalyzers ? Compile(source) : Compile(source).WithoutTralysAnalyzers())
                .AddReferences(references ?? [])
                .WithOptions(Options.WithNullableContextOptions(nullable)),
            out reported
        );

    // Emitted, not a compilation reference: only a type read from metadata hides its StructLayout.
    public static MetadataReference Image(string name, string source)
    {
        using var image = new MemoryStream();
        var emitted = Compile(source).WithAssemblyName(name).Emit(image);
        if (!emitted.Success)
            throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    /// <summary>What <paramref name="generator"/> reports on <paramref name="source"/>, and the errors of the
    /// compilation it leaves.</summary>
    public static ImmutableArray<Diagnostic> Diagnostics(
        IIncrementalGenerator generator,
        string source,
        ImmutableArray<AdditionalText> additionalTexts = default,
        IReadOnlyDictionary<string, string>? buildProperties = null
    )
    {
        var output = Run(
            [generator],
            Compile(source),
            out var reported,
            additionalTexts,
            buildProperties
        );
        return [.. reported, .. output.GetDiagnostics()];
    }

    public static System.Reflection.Assembly Load(
        IIncrementalGenerator generator,
        string source,
        ImmutableArray<AdditionalText> additionalTexts = default,
        IReadOnlyDictionary<string, string>? buildProperties = null,
        string path = "Sample.cs"
    )
    {
        var output = Run(
            [generator],
            Compile((path, source)),
            out _,
            additionalTexts,
            buildProperties
        );

        using var image = new MemoryStream();
        var emitted = output.Emit(image);
        if (!emitted.Success)
            throw new InvalidOperationException(
                string.Join(
                    "\n",
                    emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
                )
            );
        return System.Reflection.Assembly.Load(image.ToArray());
    }

    public static CSharpCompilation Compile(string source) => Compile(("Sample.cs", source));

    public static CSharpCompilation Compile(params (string Path, string Source)[] files) =>
        CSharpCompilation.Create(
            "Sample",
            [
                .. files.Select(file => CSharpSyntaxTree.ParseText(file.Source, Parse, file.Path)),
                CSharpSyntaxTree.ParseText(FramePathAttributes, Parse, FramePathAttributesFile),
            ],
            References,
            Options
        );

    static CSharpCompilation WithoutTralysAnalyzers(this CSharpCompilation compilation) =>
        compilation.RemoveSyntaxTrees(
            compilation.SyntaxTrees.Where(tree => tree.FilePath == FramePathAttributesFile)
        );

    public static CSharpCompilation Compile(string source, string omitted) =>
        Compile(source)
            .RemoveReferences(
                References.Where(r => Path.GetFileNameWithoutExtension(r.Display) == omitted)
            );

    public static SyntaxTree Edited(SyntaxTree tree, string source) =>
        tree.WithChangedText(SourceText.From(source));

    public static GeneratorDriver Tracking(
        IIncrementalGenerator[] generators,
        ImmutableArray<AdditionalText> additionalTexts = default
    ) =>
        CSharpGeneratorDriver.Create(
            [.. generators.Select(GeneratorExtensions.AsSourceGenerator)],
            additionalTexts.IsDefault ? [] : additionalTexts,
            Parse,
            driverOptions: new GeneratorDriverOptions(
                IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true
            )
        );

    // The generators run first, so a source may call the components it declares.
    public static async Task<IEnumerable<(string Id, int Line)>> Analyze(
        DiagnosticAnalyzer analyzer,
        string source,
        Func<CompilationOptions, CompilationOptions>? options = null,
        IReadOnlyDictionary<string, string>? buildProperties = null,
        IEnumerable<MetadataReference>? references = null,
        bool tralysAnalyzers = true
    ) =>
        (
            await Reported(analyzer, source, options, buildProperties, references, tralysAnalyzers)
        ).Select(Located);

    public static async Task<ImmutableArray<Diagnostic>> Reported(
        DiagnosticAnalyzer analyzer,
        string source,
        Func<CompilationOptions, CompilationOptions>? options = null,
        IReadOnlyDictionary<string, string>? buildProperties = null,
        IEnumerable<MetadataReference>? references = null,
        bool tralysAnalyzers = true
    )
    {
        var compilation = Generate(
            source,
            out _,
            references: references,
            tralysAnalyzers: tralysAnalyzers
        );
        if (options is not null)
            compilation = compilation.WithOptions(options(compilation.Options));
        var broken = compilation
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        if (broken.Length > 0)
            throw new InvalidOperationException(
                string.Join("\n", broken.Select(d => d.ToString()))
            );

        var analyzerOptions = new AnalyzerOptions(
            [],
            new BuildProperties(buildProperties ?? new Dictionary<string, string>())
        );
        return await compilation
            .WithAnalyzers([analyzer], analyzerOptions)
            .GetAnalyzerDiagnosticsAsync();
    }

    public static async Task<string> Fix(
        DiagnosticAnalyzer analyzer,
        CodeFixProvider fix,
        string source,
        string? at = null
    )
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(
            ProjectInfo.Create(
                ProjectId.CreateNewId(),
                VersionStamp.Default,
                "Sample",
                "Sample",
                LanguageNames.CSharp,
                compilationOptions: Options,
                parseOptions: Parse,
                metadataReferences: References
            )
        );
        workspace.AddDocument(
            project.Id,
            FramePathAttributesFile,
            SourceText.From(FramePathAttributes)
        );
        var document = workspace.AddDocument(project.Id, "Sample.cs", SourceText.From(source));
        var compilation = await Assert
            .That(await document.Project.GetCompilationAsync())
            .IsNotNull();
        var diagnostic = (
            await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync()
        ).Single(d => at is null || d.Located().Line == LineOf(source, at));

        var actions = new List<CodeAction>();
        await fix.RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), default)
        );
        var operations = await actions.Single().GetOperationsAsync(default);
        var fixedDocument = await Assert
            .That(
                operations
                    .OfType<ApplyChangesOperation>()
                    .Single()
                    .ChangedSolution.GetDocument(document.Id)
            )
            .IsNotNull();
        return (await fixedDocument.GetTextAsync()).ToString();
    }

    public static int LineOf(string source, string text) =>
        Array.FindIndex(source.Split('\n'), line => line.Contains(text, StringComparison.Ordinal));

    public static (string Id, int Line) Located(this Diagnostic diagnostic) =>
        (diagnostic.Id, diagnostic.Location.GetLineSpan().StartLinePosition.Line);

    public sealed class Text(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(text);
    }

    sealed class BuildProperties(IReadOnlyDictionary<string, string> properties)
        : AnalyzerConfigOptionsProvider
    {
        static readonly ConfigOptions None = new(new Dictionary<string, string>());

        public override AnalyzerConfigOptions GlobalOptions { get; } =
            new ConfigOptions(
                properties.ToDictionary(p => "build_property." + p.Key, p => p.Value)
            );

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => None;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => None;
    }

    sealed class ConfigOptions(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) =>
            values.TryGetValue(key, out value);
    }
}
