using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Tralys.Ui.Generators.Theming;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Generators.Tests;

public sealed partial class ThemeCompilerTests
{
    const string GroupResolver = """
        {
          "version": "2025.10",
          "$extensions": {"io.github.tralys": {"groups": {
            "hud": {"type": "HudColor"},
            "data": {"type": "DataColor", "invariant": true},
            "gradient": {"type": "GameGradient"}
          }}},
          "sets": {"app": {"sources": [{"$ref": "app.tokens.json"}]}},
          "modifiers": {"theme": {"contexts": {"dark": [], "light": [{"$ref": "light.tokens.json"}]}, "default": "dark"}},
          "resolutionOrder": [{"$ref": "#/sets/app"}, {"$ref": "#/modifiers/theme"}]
        }
        """;

    const string GroupTokens = """
        {
          "hud": {
            "$type": "color",
            "glow": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#FF0000"}},
            "rim": {"$value": "{color.bg.default}", "$description": "Where the glow\nfalls off."}
          },
          "data": {
            "$type": "color",
            "axis": {"x": {"$value": {"colorSpace": "srgb", "components": [0, 1, 0], "hex": "#00FF00"}}}
          },
          "gradient": {
            "$type": "gradient",
            "bar": {
              "$value": [
                {"color": "{hud.glow}", "position": 0},
                {"color": {"colorSpace": "srgb", "components": [0, 0, 1], "hex": "#0000FF"}, "position": 1}
              ],
              "$extensions": {"io.github.tralys": {"angle": 45}}
            },
            "plain": {
              "$value": [
                {"color": {"colorSpace": "srgb", "components": [0, 0, 0], "hex": "#000000"}, "position": 0},
                {"color": {"colorSpace": "srgb", "components": [1, 1, 1], "hex": "#FFFFFF"}, "position": 1}
              ]
            }
          }
        }
        """;

    const string LightGlow = """
        {"hud": {"$type": "color", "glow": {"$value": {"colorSpace": "srgb", "components": [0, 0, 1], "hex": "#0000FF"}}}}
        """;

    const string GroupProbe = """
        namespace Sample;

        public static class Probe
        {
            public static global::Tralys.Ui.Color DarkGlow => global::Themes.Dark.Color(global::HudColor.Glow);
            public static global::Tralys.Ui.Color LightGlow => global::Themes.Light.Color(global::HudColor.Glow);
            public static global::Tralys.Ui.Color DarkRim => global::Themes.Dark.Color(global::HudColor.Rim);
            public static global::Tralys.Ui.Color LightRim => global::Themes.Light.Color(global::HudColor.Rim);
            public static global::Tralys.Ui.Color AxisX => global::Themes.Color(global::DataColor.AxisX);
            public static global::Tralys.Ui.Rendering.Paint Bar => global::Themes.Dark.Gradient(global::GameGradient.Bar);
            public static global::Tralys.Ui.Rendering.Paint Plain => global::Themes.Dark.Gradient(global::GameGradient.Plain);
        }
        """;

    static ImmutableArray<AdditionalText> GroupFiles(
        string tokens = GroupTokens,
        string light = LightGlow,
        string resolver = GroupResolver
    ) =>
        [
            new Harness.Text("/app/theme/app.resolver.json", resolver),
            new Harness.Text("/app/theme/app.tokens.json", tokens),
            new Harness.Text("/app/theme/light.tokens.json", light),
        ];

    [Test]
    public async Task A_group_follows_the_theme_while_an_invariant_one_and_its_gradients_compile_once()
    {
        var probe = await Assert
            .That(
                Harness
                    .Load(new ThemeTokenGenerator(), GroupProbe, GroupFiles())
                    .GetType("Sample.Probe")
            )
            .IsNotNull();
        T Read<T>(string name) =>
            (T)(
                probe.GetProperty(name)?.GetValue(null) ?? throw new InvalidOperationException(name)
            );
        var bar = Read<Paint>("Bar");

        await Assert.That(Read<Color>("DarkGlow")).IsEqualTo(Color.FromRgb(255, 0, 0));
        await Assert.That(Read<Color>("LightGlow")).IsEqualTo(Color.FromRgb(0, 0, 255));
        await Assert.That(Read<Color>("DarkRim")).IsEqualTo(Themes.Dark.Color(ColorToken.Bg));
        await Assert.That(Read<Color>("LightRim")).IsEqualTo(Themes.Light.Color(ColorToken.Bg));
        await Assert.That(Read<Color>("AxisX")).IsEqualTo(Color.FromRgb(0, 255, 0));
        await Assert
            .That((bar.Space, bar.Start.X, Read<Paint>("Plain").Start.X))
            .IsEqualTo((GradientSpace.Angle, 45f, 180f));
        await Assert.That(bar.Stops?.Stops[0].Color).IsEqualTo(Color.FromRgb(255, 0, 0));
    }

    [Test]
    public async Task A_groups_root_token_reads_as_its_default_member_and_lends_its_alpha_by_ref()
    {
        var tokens = GroupTokens.Replace(
            "\"glow\":",
            """
            "$root": {"$value": {"colorSpace": "srgb", "components": [0, 1, 1], "hex": "#00FFFF", "alpha": 0.4}},
            "halo": {"$value": "{hud.$root}"},
            "veil": {"$value": {
              "colorSpace": "srgb",
              "components": {"$ref": "#/hud/glow/$value/components"},
              "hex": {"$ref": "#/hud/glow/$value/hex"},
              "alpha": {"$ref": "#/hud/$root/$value/alpha"}
            }},
            "glow":
            """
        );
        const string probe = """
            namespace Sample;

            public static class Probe
            {
                public static global::Tralys.Ui.Color Root => global::Themes.Dark.Color(global::HudColor.Default);
                public static global::Tralys.Ui.Color Halo => global::Themes.Dark.Color(global::HudColor.Halo);
                public static global::Tralys.Ui.Color Veil => global::Themes.Dark.Color(global::HudColor.Veil);
            }
            """;

        var type = await Assert
            .That(
                Harness
                    .Load(new ThemeTokenGenerator(), probe, GroupFiles(tokens))
                    .GetType("Sample.Probe")
            )
            .IsNotNull();
        Color Read(string name) =>
            (Color)(
                type.GetProperty(name)?.GetValue(null) ?? throw new InvalidOperationException(name)
            );

        await Assert
            .That((Read("Root"), Read("Halo"), Read("Veil")))
            .IsEqualTo(
                (
                    Color.FromArgb(102, 0, 255, 255),
                    Color.FromArgb(102, 0, 255, 255),
                    Color.FromArgb(102, 255, 0, 0)
                )
            );
    }

    [Test]
    public async Task A_group_that_extends_one_in_another_file_takes_its_type_and_the_tokens_it_leaves_out()
    {
        var read = await Probe(
            TwoFiles(
                """
                {"base": {
                  "$type": "color",
                  "glow": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#FF0000"}},
                  "rim": {"$value": {"colorSpace": "srgb", "components": [0, 1, 0], "hex": "#00FF00"}}
                }}
                """,
                """
                {"hud": {
                  "$extends": "{base}",
                  "glow": {"$value": {"colorSpace": "srgb", "components": [0, 0, 1], "hex": "#0000FF"}}
                }}
                """
            ),
            "Glow => global::Themes.Dark.Color(global::HudColor.Glow)",
            "Rim => global::Themes.Dark.Color(global::HudColor.Rim)"
        );

        await Assert
            .That((read("Glow"), read("Rim")))
            .IsEqualTo((Color.FromRgb(0, 0, 255), Color.FromRgb(0, 255, 0)));
    }

    [Test]
    public async Task An_invariant_gradient_group_compiles_once_and_reads_as_Themes_Gradient()
    {
        var resolver = GroupResolver.Replace(
            "\"gradient\": {\"type\": \"GameGradient\"}",
            "\"gradient\": {\"type\": \"GameGradient\", \"invariant\": true}"
        );
        var tokens = GroupTokens.Replace("\"{hud.glow}\"", "\"{data.axis.x}\"");
        const string probe = """
            namespace Sample;

            public static class Probe
            {
                public static global::Tralys.Ui.Rendering.Paint Bar => global::Themes.Gradient(global::GameGradient.Bar);
            }
            """;

        var type = await Assert
            .That(
                Harness
                    .Load(new ThemeTokenGenerator(), probe, GroupFiles(tokens, resolver: resolver))
                    .GetType("Sample.Probe")
            )
            .IsNotNull();
        var bar = (Paint)(
            type.GetProperty("Bar")?.GetValue(null) ?? throw new InvalidOperationException("Bar")
        );

        await Assert
            .That((bar.Start.X, bar.Stops?.Stops[0].Color))
            .IsEqualTo((45f, Color.FromRgb(0, 255, 0)));
    }

    [Test]
    public async Task An_invariant_group_that_differs_between_themes_is_an_error_naming_both_values()
    {
        var light = """
            {"data": {"$type": "color", "axis": {"x": {"$value": {"colorSpace": "srgb", "components": [1, 1, 1], "hex": "#FFFFFF"}}}}}
            """;

        var errors = Errors(GroupFiles(light: light));

        await Assert
            .That(errors)
            .Contains(m =>
                m.Contains("DataColor.AxisX") && m.Contains("#FF00FF00") && m.Contains("#FFFFFFFF")
            );
    }

    [Test]
    public async Task A_declaration_or_gradient_that_cannot_compile_is_an_error_naming_it()
    {
        var resolver = GroupResolver.Replace(
            "\"gradient\": {\"type\": \"GameGradient\"}",
            "\"gradient\": {\"type\": \"GameGradient\"}, \"color.extra\": {\"type\": \"Extra\"}, \"hud.glow\": {\"type\": \"Glow\"}"
        );
        var tokens = GroupTokens.Replace(
            "{\"color\": \"{hud.glow}\", \"position\": 0}",
            "{\"color\": \"{hud.glow}\"}"
        );

        var declarations = Errors(GroupFiles(resolver: resolver));
        var gradients = Errors(GroupFiles(tokens));

        await Assert.That(declarations).Contains(m => m.Contains("'color.extra'"));
        await Assert
            .That(declarations)
            .Contains(m => m.Contains("'hud'") && m.Contains("'hud.glow'"));
        await Assert.That(gradients).Contains(m => m.Contains("'gradient.bar'"));
    }

    [Test]
    public async Task A_colour_or_gradient_no_slot_or_group_reads_is_a_warning_naming_it()
    {
        var tokens = GroupTokens.Replace(
            "\"data\": {",
            """
            "extra": {
              "stray": {"$type": "color", "$value": "{hud.glow}"},
              "fade": {"$type": "gradient", "$value": [{"color": "{hud.glow}", "position": 0}]}
            },
            "component": {"$type": "color", "stray": {"$value": "{hud.glow}"}},
            "data": {
            """
        );

        var warnings = Harness
            .Diagnostics(new ThemeTokenGenerator(), Source, GroupFiles(tokens))
            .Where(d => d.Id == "TRL4003")
            .Select(d => d.GetMessage())
            .ToList();

        await Assert.That(warnings).Contains(m => m.Contains("'extra.stray'"));
        await Assert.That(warnings).Contains(m => m.Contains("'extra.fade'"));
        await Assert.That(warnings).Contains(m => m.Contains("'component.stray'"));
    }

    [Test]
    public async Task A_token_of_a_kind_no_group_holds_that_no_slot_reads_is_only_a_note_naming_it()
    {
        var tokens = GroupTokens.Replace(
            "\"data\": {",
            """
            "layout": {"sidebar-width": {"$type": "dimension", "$value": {"value": 240, "unit": "px"}}},
            "data": {
            """
        );

        var reported = Harness
            .Diagnostics(new ThemeTokenGenerator(), Source, GroupFiles(tokens))
            .Where(d => d.GetMessage().Contains("'layout.sidebar-width'"))
            .Select(d => (d.Id, d.Severity))
            .ToList();

        await Assert.That(reported).IsEquivalentTo([("TRL4004", DiagnosticSeverity.Info)]);
    }

    [Test]
    public async Task A_project_on_the_engine_alone_compiles_the_groups_without_UiTheme_reads()
    {
        var output = Harness.Run(
            [new ThemeTokenGenerator()],
            Harness.Compile(Source, omitted: "Tralys.Ui"),
            out var reported,
            GroupFiles()
        );
        var errors = reported
            .Concat(output.GetDiagnostics())
            .Where(static d => d.Severity == DiagnosticSeverity.Error);

        await Assert.That(errors.Select(static d => d.ToString())).IsEmpty();
    }

    static List<string> Errors(ImmutableArray<AdditionalText> files) =>
        [
            .. Harness
                .Diagnostics(new ThemeTokenGenerator(), Source, files)
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(static d => d.GetMessage()),
        ];
}
