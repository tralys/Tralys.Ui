using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Tralys.Ui.Generators.Theming;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class ThemeCompilerTests
{
    const string HudGroup = """{"groups": {"hud": {"type": "HudColor"}}}""";

    [Test]
    public async Task A_token_with_no_type_takes_its_groups_from_another_file_or_else_its_aliass()
    {
        var read = await Probe(
            TwoFiles(
                "{}",
                """
                {
                  "color": {"bg": {"default": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#FF0000"}}}},
                  "hud": {"glow": {"$value": "{color.fg.default}"}}
                }
                """
            ),
            "Bg => global::Themes.Dark.Color(global::Tralys.Ui.Theming.ColorToken.Bg)",
            "Glow => global::Themes.Dark.Color(global::HudColor.Glow)"
        );

        await Assert
            .That((read("Bg"), read("Glow")))
            .IsEqualTo((Color.FromRgb(255, 0, 0), Themes.Dark.Color(ColorToken.Fg)));
    }

    [Test]
    public async Task A_chain_of_twenty_aliases_resolves()
    {
        var files = await TokenFiles(static semantic =>
        {
            var chain = new JsonObject { ["$type"] = "color" };
            for (var i = 0; i < 20; i++)
                chain[$"{i}"] = new JsonObject { ["$value"] = $"{{chain.{i + 1}}}" };
            chain["20"] = new JsonObject { ["$value"] = "{color.fg.default}" };
            semantic["chain"] = chain;
            var bg =
                semantic["color"]?["bg"]?["default"]
                ?? throw new InvalidOperationException(
                    "The semantic tokens hold color.bg.default."
                );
            bg["$value"] = "{chain.0}";
        });

        var dark = await ThemeOf(await Generated(files), "Dark");

        await Assert.That(dark.Color(ColorToken.Bg)).IsEqualTo(Themes.Dark.Color(ColorToken.Fg));
    }

    [Test]
    public async Task A_colour_is_its_srgb_components_with_its_hex_a_fallback_that_warns_when_it_disagrees()
    {
        var files = TwoFiles(
            "{}",
            """
            {"hud": {
              "$type": "color",
              "glow": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#0000FF"}},
              "wide": {"$value": {"colorSpace": "display-p3", "components": [1, 0, 0], "hex": "#00FF00"}}
            }}
            """
        );

        var read = await Probe(
            files,
            "Glow => global::Themes.Dark.Color(global::HudColor.Glow)",
            "Wide => global::Themes.Dark.Color(global::HudColor.Wide)"
        );
        var stale = Harness
            .Diagnostics(new ThemeTokenGenerator(), Source, files)
            .Where(static d => d.Id == "TRL4005")
            .Select(static d => d.GetMessage())
            .ToList();

        await Assert
            .That((read("Glow"), read("Wide")))
            .IsEqualTo((Color.FromRgb(255, 0, 0), Color.FromRgb(0, 255, 0)));
        await Assert.That(stale).Contains(m => m.Contains("'hud.glow'"));
    }

    [Test]
    public async Task A_colour_takes_its_components_by_ref_from_another_file_or_writes_them_with_no_hex()
    {
        var read = await Probe(
            TwoFiles(
                """
                {"base": {"$type": "color", "red": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#FF0000"}}}}
                """,
                """
                {"hud": {
                  "$type": "color",
                  "mist": {"$value": {"colorSpace": "srgb", "components": {"$ref": "#/base/red/$value/components"}, "alpha": 0.5}},
                  "plain": {"$value": {"colorSpace": "srgb", "components": [0, 1, 0]}}
                }}
                """
            ),
            "Mist => global::Themes.Dark.Color(global::HudColor.Mist)",
            "Plain => global::Themes.Dark.Color(global::HudColor.Plain)"
        );

        await Assert
            .That((read("Mist"), read("Plain")))
            .IsEqualTo((Color.FromArgb(128, 255, 0, 0), Color.FromRgb(0, 255, 0)));
    }

    [Test]
    public async Task A_colour_the_compiler_cannot_read_is_an_error_naming_it()
    {
        var files = await TokenFiles(static semantic =>
            semantic["extra"] = JsonNode.Parse(
                """
                {
                  "$type": "color",
                  "wide": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#FFFF0000"}},
                  "polar": {"$value": {"colorSpace": "oklch", "components": [0.5, 0.1, 0.3]}},
                  "faint": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "alpha": 1.5}}
                }
                """
            )
        );

        var errors = TokenErrors(files);

        await Assert.That(errors).Contains(m => m.Contains("'extra.wide'"));
        await Assert.That(errors).Contains(m => m.Contains("'extra.polar'"));
        await Assert.That(errors).Contains(m => m.Contains("'extra.faint'"));
    }

    [Test]
    public async Task An_alias_that_cannot_resolve_is_an_error_naming_it_though_nothing_reads_it()
    {
        var files = await TokenFiles(static semantic =>
        {
            semantic["extra"] = JsonNode.Parse(
                """
                {
                  "$type": "color",
                  "loop-a": {"$value": "{extra.loop-b}"},
                  "loop-b": {"$value": "{extra.loop-a}"},
                  "gap": {"$value": "{spacing.base}"}
                }
                """
            );
            semantic["count"] = JsonNode.Parse("""{"$type": "number", "of": {"$value": 4}}""");
            semantic["uncounted"] = JsonNode.Parse("""{"$value": "{count.of}"}""");
        });

        var errors = TokenErrors(files);

        await Assert
            .That(errors)
            .Contains(m => m.Contains("'extra.loop-a'") || m.Contains("'extra.loop-b'"));
        await Assert.That(errors).Contains(m => m.Contains("'extra.gap'"));
        await Assert.That(errors).Contains(m => m.Contains("'uncounted'"));
    }

    [Test]
    public async Task A_rem_dimension_takes_the_px_the_resolver_gives_a_rem_and_without_one_is_an_error()
    {
        const string tokens = """
            {"spacing": {"$type": "dimension", "base": {"$value": {"value": 0.5, "unit": "rem"}}}}
            """;

        var dark = await ThemeOf(
            await Generated(TwoFiles("{}", tokens, """{"rem": 10}""")),
            "Dark"
        );
        var errors = TokenErrors(TwoFiles("{}", tokens, "{}"));

        await Assert.That(dark.Dimensions(Density.Pointer).Spacing).IsEqualTo(5f);
        await Assert.That(errors).Contains(m => m.Contains("'spacing.base'"));
    }

    [Test]
    public async Task A_tralys_extension_that_is_no_object_is_an_error_naming_its_file_and_path()
    {
        const string tokens = """
            {"hud": {"$type": "gradient", "bar": {
              "$value": [{"color": "{color.bg.default}", "position": 0}],
              "$extensions": {"io.github.tralys": 45}
            }}}
            """;

        var inTokens = TokenErrors(TwoFiles("{}", tokens));
        var inResolver = TokenErrors(TwoFiles("{}", "{}", "[]"));

        await Assert
            .That(inTokens)
            .Contains(m =>
                m.Contains("app.tokens.json: 'hud.bar'")
                && m.Contains("$extensions.io.github.tralys")
            );
        await Assert
            .That(inResolver)
            .Contains(m =>
                m.Contains("the resolver") && m.Contains("$extensions.io.github.tralys")
            );
    }

    static ImmutableArray<AdditionalText> TwoFiles(
        string under,
        string over,
        string extensions = HudGroup
    ) =>
        [
            new Harness.Text(
                "/app/theme/app.resolver.json",
                $$$"""
                {
                  "version": "2025.10",
                  "$extensions": {"io.github.tralys": {{{extensions}}}},
                  "sets": {"app": {"sources": [{"$ref": "base.tokens.json"}, {"$ref": "app.tokens.json"}]}},
                  "resolutionOrder": [{"$ref": "#/sets/app"}]
                }
                """
            ),
            new Harness.Text("/app/theme/base.tokens.json", under),
            new Harness.Text("/app/theme/app.tokens.json", over),
        ];

    static async Task<Func<string, Color>> Probe(
        ImmutableArray<AdditionalText> files,
        params string[] properties
    )
    {
        var source =
            "namespace Sample; public static class Probe { "
            + string.Concat(properties.Select(p => $"public static global::Tralys.Ui.Color {p}; "))
            + "}";
        var type = await Assert
            .That(Harness.Load(new ThemeTokenGenerator(), source, files).GetType("Sample.Probe"))
            .IsNotNull();
        return name =>
            (Color)(
                type.GetProperty(name)?.GetValue(null) ?? throw new InvalidOperationException(name)
            );
    }

    static List<string> TokenErrors(ImmutableArray<AdditionalText> files) =>
        [
            .. Harness
                .Diagnostics(new ThemeTokenGenerator(), Source, files)
                .Where(static d => d.Id == "TRL4001")
                .Select(static d => d.GetMessage()),
        ];
}
