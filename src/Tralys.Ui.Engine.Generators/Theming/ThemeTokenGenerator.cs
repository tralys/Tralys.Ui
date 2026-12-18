using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Generators.Theming;

/// <summary>The token compiler: reads the app's W3C design tokens, the <c>*.tokens.json</c> files its one
/// <c>*.resolver.json</c> names by their paths from its folder, <c>../</c> reaching the files outside it, and emits a
/// static <c>Themes</c> class holding one <c>Tralys.Ui.Theming.Theme</c> per theme context. Every other modifier but
/// the density compiles in one context: the one the <c>TralysTokenContexts</c> build property names, else its default.
/// The app's tokens lay over Tralys.Ui's own, so a slot of Tralys.Ui's vocabulary they leave out keeps Tralys.Ui's
/// value: from the theme of the same context, or Tralys.Ui's default theme for a context Tralys.Ui has not. A slot
/// neither fills is a warning.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class ThemeTokenGenerator : IIncrementalGenerator
{
    const string T = "global::Tralys.Ui.Theming";

    static readonly string[] VocabularyNames =
    [
        "ColorScheme",
        "ComponentVariant",
        "FieldVariant",
        "ComponentState",
        "ComponentSize",
        "TextVariant",
        "Density",
        "ColorToken",
        "ComponentColor",
        "FontToken",
        "WeightToken",
        "RadiusToken",
        "GripToken",
        "DurationToken",
        "EasingToken",
    ];

    static readonly DiagnosticDescriptor TokenError = Descriptors.Correctness(
        "TRL4001",
        "Design tokens do not compile",
        "Design tokens: {0}"
    );

    static readonly DiagnosticDescriptor UnsetSlot = Descriptors.Hint(
        "TRL4002",
        "No design token fills a theme slot",
        "Design tokens: {0}"
    );

    static readonly DiagnosticDescriptor Unclaimed = Descriptors.Hint(
        "TRL4003",
        "No reader claims a design token",
        "Design tokens: {0}"
    );

    static readonly DiagnosticDescriptor Unread = Descriptors.Note(
        "TRL4004",
        "No slot reads a design token of a kind no token group holds",
        "Design tokens: {0}"
    );

    static readonly DiagnosticDescriptor StaleHex = Descriptors.Hint(
        "TRL4005",
        "A design token's hex disagrees with its colour components",
        "Design tokens: {0}"
    );

    const string EmbeddedTokens = "Tralys.Ui.Tokens/";

    // Embedded beside the compiler, so the tokens under the app's always fill the vocabulary it compiles against.
    static readonly Lazy<TokenSet> TralysTokens = new(ReadTralysTokens);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context
            .AdditionalTextsProvider.Where(static f =>
                f.Path.EndsWith(".tokens.json", StringComparison.OrdinalIgnoreCase)
                || f.Path.EndsWith(".resolver.json", StringComparison.OrdinalIgnoreCase)
            )
            .Select(
                static (f, ct) =>
                    new TokenFile(f.Path.Replace('\\', '/'), f.GetText(ct)?.ToString() ?? "")
            )
            .Collect()
            .Select(
                static (all, _) =>
                    new EquatableArray<TokenFile>([
                        .. all.OrderBy(f => f.Path, StringComparer.Ordinal),
                    ])
            );

        var vocabulary = context.CompilationProvider.Select(
            static (compilation, _) => Read(compilation)
        );

        var present = context.CompilationProvider.Select(
            static (compilation, _) =>
                new Present(
                    compilation.GetTypeByMetadataName("Tralys.Ui.UiTheme") is not null,
                    FramePathMark.Declared(compilation)
                )
        );

        context.RegisterSourceOutput(
            files
                .Combine(vocabulary)
                .Combine(Output.RootNamespace(context))
                .Combine(present)
                .Combine(Output.BuildProperty(context, ThemeModel.ContextsProperty)),
            static (spc, input) =>
                Emit(
                    spc,
                    input.Left.Left.Left.Left,
                    input.Left.Left.Left.Right,
                    input.Left.Left.Right,
                    input.Left.Right,
                    input.Right
                )
        );
    }

    static EquatableArray<VocabularyEnum> Read(Compilation compilation)
    {
        var enums = ImmutableArray.CreateBuilder<VocabularyEnum>(VocabularyNames.Length);
        foreach (var name in VocabularyNames)
        {
            if (
                compilation.GetTypeByMetadataName("Tralys.Ui.Theming." + name)
                is not { TypeKind: TypeKind.Enum } type
            )
                return default;

            enums.Add(new VocabularyEnum(name, new EquatableArray<string>(type.EnumMemberNames())));
        }
        return new EquatableArray<VocabularyEnum>(enums.MoveToImmutable());
    }

    static void Emit(
        SourceProductionContext context,
        EquatableArray<TokenFile> files,
        EquatableArray<VocabularyEnum> vocabulary,
        string ns,
        Present present,
        string contexts
    )
    {
        if (files.Items.Length == 0)
            return;

        var resolvers = files
            .Items.Where(f => f.Path.EndsWith(".resolver.json", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (resolvers.Count != 1)
        {
            Fail(
                context,
                files.Items[0].Path,
                resolvers.Count == 0
                    ? "the token files have no *.resolver.json to combine them"
                    : $"{resolvers.Count} *.resolver.json files are given; a project compiles one token set"
            );
            return;
        }

        var resolver = resolvers[0];
        if (vocabulary.Items.Length == 0)
        {
            Fail(
                context,
                resolver.Path,
                "the project does not reference Tralys.Ui, whose vocabulary the tokens fill"
            );
            return;
        }

        var root = resolver.Path.Substring(0, resolver.Path.LastIndexOf('/') + 1);
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files.Items)
        {
            if (!ReferenceEquals(file.Path, resolver.Path))
                sources[RelativeTo(root, file.Path)] = file.Content;
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var stale = new List<string>();
        var model = ThemeModel.Build(
            new TokenSet(resolver.Content, sources),
            TralysTokens.Value,
            contexts,
            vocabulary.Items.ToDictionary(
                v => v.Name,
                v => v.Members.Items.ToList(),
                StringComparer.Ordinal
            ),
            errors,
            warnings,
            stale
        );
        foreach (var warning in warnings.Distinct(StringComparer.Ordinal))
            context.ReportDiagnostic(
                Diagnostic.Create(UnsetSlot, Output.AtFile(resolver.Path), warning)
            );
        foreach (var hex in stale.Distinct(StringComparer.Ordinal))
            context.ReportDiagnostic(
                Diagnostic.Create(StaleHex, Output.AtFile(resolver.Path), hex)
            );
        if (model is not null)
        {
            foreach (var unclaimed in model.Unclaimed)
                context.ReportDiagnostic(
                    Diagnostic.Create(Unclaimed, Output.AtFile(resolver.Path), unclaimed)
                );
            foreach (var unread in model.Unread)
                context.ReportDiagnostic(
                    Diagnostic.Create(Unread, Output.AtFile(resolver.Path), unread)
                );
        }
        if (model is null)
        {
            foreach (var error in errors.Distinct(StringComparer.Ordinal))
                Fail(context, resolver.Path, error);
            return;
        }

        var clashes = Clashes(model, vocabulary.Items.Select(v => v.Name));
        if (clashes.Count > 0)
        {
            foreach (var clash in clashes)
                Fail(context, resolver.Path, clash);
            return;
        }

        Output.Add(context, "Tralys.Ui.Themes.g.cs", Source(model, ns, present));
    }

    static List<string> Clashes(ThemeModel model, IEnumerable<string> vocabulary)
    {
        var types = new HashSet<string>(vocabulary, StringComparer.Ordinal)
        {
            "Themes",
            "ThemeTokenGroups",
        };
        var clashes = model
            .Groups.Where(g => types.Contains(g.Type))
            .Select(g =>
                $"the token group '{g.Path}' is typed {g.Type}, a name Tralys.Ui or the compiler already gives a type"
            )
            .ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal)
        {
            "Themes",
            "Groups",
            "Color",
            "Gradient",
            "Default",
            "All",
            "Equals",
            "GetHashCode",
            "GetType",
            "MemberwiseClone",
            "ReferenceEquals",
            "ToString",
        };
        foreach (var theme in model.Themes)
            taken.Add("Create" + theme.Member);
        foreach (var group in model.Groups.Where(g => g.Invariant))
            taken.Add(group.Type + "Values");
        clashes.AddRange(
            model
                .Themes.Where(t => taken.Contains(t.Member))
                .Select(t =>
                    $"the theme context '{t.Context}' would be Themes.{t.Member}, a name the class already has"
                )
        );
        return clashes;
    }

    static string RelativeTo(string folder, string path)
    {
        if (path.StartsWith(folder, StringComparison.Ordinal))
            return path.Substring(folder.Length);

        var shared = 0;
        for (var i = 0; i < folder.Length && i < path.Length && folder[i] == path[i]; i++)
        {
            if (folder[i] == '/')
                shared = i + 1;
        }

        var relative = new StringBuilder();
        for (var i = shared; i < folder.Length; i++)
        {
            if (folder[i] == '/')
                relative.Append("../");
        }
        return relative.Append(path, shared, path.Length - shared).ToString();
    }

    static TokenSet ReadTralysTokens()
    {
        var assembly = typeof(ThemeTokenGenerator).Assembly;
        var resolver = "";
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(EmbeddedTokens, StringComparison.Ordinal))
                continue;

            using var stream =
                assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException(
                    $"The listed resource '{name}' does not open."
                );
            using var reader = new StreamReader(stream);
            var path = name.Substring(EmbeddedTokens.Length).Replace('\\', '/');
            if (path.EndsWith(".resolver.json", StringComparison.OrdinalIgnoreCase))
                resolver = reader.ReadToEnd();
            else
                sources[path] = reader.ReadToEnd();
        }
        return new TokenSet(resolver, sources);
    }

    static void Fail(SourceProductionContext context, string path, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(TokenError, Output.AtFile(path), message));

    static string Source(ThemeModel model, string ns, Present present)
    {
        var w = new CodeWriter();
        Output.Header(w);
        Output.Namespace(w, ns);

        w.Line("/// <summary>The themes compiled from the app's design tokens.</summary>");
        using (w.Block("public static partial class Themes"))
        {
            foreach (var theme in model.Themes)
            {
                w.Line($"/// <summary>The '{theme.Context}' theme.</summary>");
                w.Line(
                    $"public static {T}.Theme {theme.Member} {{ get; }} = Create{theme.Member}();"
                );
                w.Line();
            }

            var fallback = model.Themes.First(t => t.Context == model.DefaultTheme);
            w.Line("/// <summary>The theme the token resolver defaults to.</summary>");
            w.Line($"public static {T}.Theme Default => {fallback.Member};");
            w.Line();
            w.Line("/// <summary>Every theme, in the resolver's order.</summary>");
            w.Line(
                $"public static global::System.Collections.Generic.IReadOnlyList<{T}.Theme> All {{ get; }} = [{string.Join(", ", model.Themes.Select(t => t.Member))}];"
            );

            foreach (var theme in model.Themes)
            {
                w.Line();
                using (w.Block($"static {T}.Theme Create{theme.Member}()"))
                    Body(w, theme, model.Groups);
            }

            foreach (var group in model.Groups.Where(g => g.Invariant))
            {
                var type = ValueType(group);
                w.Line();
                w.Line(
                    $"static readonly {type}[] {group.Type}Values = [{string.Join(", ", Values(group, model.DefaultTheme))}];"
                );
                w.Line();
                w.Line($"/// <summary>A {group.Type}, the same in every theme.</summary>");
                if (present.FramePath)
                    w.Line(FramePathMark.Attribute);
                w.Line(
                    $"public static {type} {Accessor(group)}({group.Type} token) => {group.Type}Values[(int)token];"
                );
            }

            if (model.Groups.Any(g => !g.Invariant))
            {
                w.Line();
                using (w.Block("internal static class Groups"))
                {
                    foreach (var group in model.Groups.Where(g => !g.Invariant))
                        w.Line(
                            $"internal static readonly {T}.TokenGroup<{ValueType(group)}> {group.Type} = new({Literals.Quote(group.Path)});"
                        );
                }
            }
        }

        foreach (var group in model.Groups)
        {
            w.Line();
            w.Line($"/// <summary>The '{Doc(group.Path)}' design tokens.</summary>");
            using (w.Block($"public enum {group.Type}"))
            {
                foreach (var (member, description) in group.Members)
                {
                    if (description is not null)
                        w.Line($"/// <summary>{Doc(description)}</summary>");
                    w.Line($"{member},");
                }
            }
        }

        var themed = model.Groups.Where(g => !g.Invariant).ToList();
        if (themed.Count > 0)
        {
            w.Line();
            w.Line("/// <summary>Reads of the app's own design token groups in a theme.</summary>");
            using (w.Block("public static class ThemeTokenGroups"))
            {
                foreach (var group in themed)
                {
                    var read = Accessor(group);
                    var type = ValueType(group);
                    w.Line($"/// <summary>A {group.Type} in <paramref name=\"theme\"/>.</summary>");
                    if (present.FramePath)
                        w.Line(FramePathMark.Attribute);
                    w.Line(
                        $"public static {type} {read}(this {T}.Theme theme, {group.Type} token) => theme.Group(Themes.Groups.{group.Type})[(int)token];"
                    );
                    if (present.UiTheme)
                    {
                        w.Line();
                        w.Line(
                            $"/// <summary>A {group.Type} in <paramref name=\"theme\"/>.</summary>"
                        );
                        if (present.FramePath)
                            w.Line(FramePathMark.Attribute);
                        w.Line(
                            $"public static {type} {read}(this global::Tralys.Ui.UiTheme theme, {group.Type} token) => theme.Theme.{read}(token);"
                        );
                    }
                    w.Line();
                }
            }
        }
        return w.ToString();
    }

    static string ValueType(GroupData group) =>
        group.Kind == TokenKind.Gradient
            ? "global::Tralys.Ui.Rendering.Paint"
            : "global::Tralys.Ui.Color";

    static string Accessor(GroupData group) =>
        group.Kind == TokenKind.Gradient ? "Gradient" : "Color";

    static IEnumerable<string> Values(GroupData group, string context) =>
        group.Kind == TokenKind.Gradient
            ? group.Gradients[context].Select(Gradient)
            : group.Colors[context].Select(Color);

    // C# ends a line at each of these, which would leave the rest of the text outside the doc comment.
    static string Doc(string text) =>
        System.Security.SecurityElement.Escape(
            string.Join(
                " ",
                text.Split(['\r', '\n', '\u0085', '\u2028', '\u2029'])
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0)
            )
        );

    static string Gradient(GradientData gradient) =>
        $"global::Tralys.Ui.Rendering.Paint.Linear(new global::Tralys.Ui.Rendering.GradientStops([{string.Join(", ", gradient.Stops.Select(s => $"new global::Tralys.Ui.Rendering.ColorStop({Single(s.Position)}, {Color(s.Color)})"))}]), {Single(gradient.Angle)})";

    static void Body(CodeWriter w, ThemeData theme, List<GroupData> groups)
    {
        w.Line($"var b = new {T}.ThemeBuilder({Literals.Quote(theme.Context)});");
        foreach (var (token, color) in theme.Colors)
            w.Line($"b.Color({T}.ColorToken.{token}, {Color(color)});");
        foreach (var (token, color) in theme.ComponentColors)
            w.Line($"b.Color({T}.ComponentColor.{token}, {Color(color)});");
        foreach (var p in theme.Palettes)
            w.Line(
                $"b.Palette({T}.ColorScheme.{p.Group}, {T}.ComponentVariant.{p.Variant}, {T}.ComponentState.{p.State}, {Color(p.Background)}, {Color(p.Foreground)}, {Color(p.Border)});"
            );
        foreach (var p in theme.Fields)
            w.Line(
                $"b.Field({T}.FieldVariant.{p.Variant}, {T}.ComponentState.{p.State}, {Color(p.Background)}, {Color(p.Foreground)}, {Color(p.Border)});"
            );
        foreach (var (token, family) in theme.Fonts)
            w.Line($"b.Font({T}.FontToken.{token}, {Literals.Quote(family)});");
        foreach (var (token, weight) in theme.Weights)
            w.Line(
                $"b.Weight({T}.WeightToken.{token}, {weight.ToString(CultureInfo.InvariantCulture)});"
            );

        foreach (var density in theme.Densities)
        {
            var d = $"{T}.Density.{density.Member}";
            w.Line($"b.Spacing({d}, {Single(density.Spacing)});");
            foreach (var (size, leaves) in density.Sizes)
                w.Line(
                    $"b.Size({d}, {T}.ComponentSize.{size}, new {T}.ComponentMetrics({string.Join(", ", leaves.Select(l => $"{Camel(l.Leaf)}: {Single(l.Value)}"))}));"
                );
            foreach (var (variant, size) in density.FontSizes)
                w.Line($"b.FontSize({d}, {T}.TextVariant.{variant}, {Single(size)});");
            foreach (var (token, radius) in density.Radii)
                w.Line($"b.Radius({d}, {T}.RadiusToken.{token}, {Single(radius)});");
            foreach (var (token, size) in density.Grips)
                w.Line($"b.Grip({d}, {T}.GripToken.{token}, {Single(size)});");
        }

        foreach (var (token, seconds) in theme.Durations)
            w.Line($"b.Duration({T}.DurationToken.{token}, {Single(seconds)});");
        foreach (var (token, curve) in theme.Easings)
            w.Line(
                $"b.Easing({T}.EasingToken.{token}, new global::Tralys.Ui.KeySpline({string.Join(", ", curve.Select(Single))}));"
            );
        foreach (var group in groups.Where(g => !g.Invariant))
            w.Line(
                $"b.Group(Groups.{group.Type}, [{string.Join(", ", Values(group, theme.Context))}]);"
            );
        w.Line("return b.Build();");
    }

    static string Color(Argb c) => $"global::Tralys.Ui.Color.FromArgb({c.A}, {c.R}, {c.G}, {c.B})";

    static string Single(double value) => Literals.Single((float)value);

    static string Camel(string kebab)
    {
        var pascal = ThemeModel.Pascal(kebab);
        return char.ToLowerInvariant(pascal[0]) + pascal.Substring(1);
    }

    readonly record struct Present(bool UiTheme, bool FramePath);
}
