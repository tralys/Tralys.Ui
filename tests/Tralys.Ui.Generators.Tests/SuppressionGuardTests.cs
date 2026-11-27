using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed class SuppressionGuardTests
{
    [Test]
    public async Task APragmaOrNoWarn_DoesNotSilenceACorrectnessRule()
    {
        const string source = """
            namespace Sample
            {
                using System.Collections.Generic;
                using System.Linq;

                class Hud
                {
                    List<int> _values = new();

                    #pragma warning disable TRL2001
                    [Tralys.Ui.FramePath]
                    bool Frame(string name) => _values.Any() && (name + name).Length > 0;
                    #pragma warning restore TRL2001
                }
            }
            """;

        var reported = await Harness.Analyze(
            new FramePathAnalyzer(),
            source,
            options =>
                options.WithSpecificDiagnosticOptions([new("TRL2004", ReportDiagnostic.Suppress)])
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL2001", Harness.LineOf(source, "_values.Any()")),
                ("TRL2004", Harness.LineOf(source, "name + name")),
            ]);
    }

    [Test]
    public async Task ASuppressionAttributeOrPragma_NamingACorrectnessRule_IsRejected()
    {
        const string source = """
            using System.Diagnostics.CodeAnalysis;

            [assembly: UnconditionalSuppressMessage("Tralys.Ui", "TRL3005:Unmarked")]

            #pragma warning disable TRL2005, TRL2101
            public sealed class Sample
            {
                [SuppressMessage("Tralys.Ui", "TRL2001")]
                public int Linq() => 0;

                [SuppressMessage("Tralys.Ui", "TRL2101")]
                public int Hint() => 0;
            }
            #pragma warning restore TRL2005
            """;

        var reported = Harness
            .Diagnostics(new SuppressionGuard(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(Harness.Located);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL0002", Harness.LineOf(source, "TRL3005:")),
                ("TRL0002", Harness.LineOf(source, "disable TRL2005")),
                ("TRL0002", Harness.LineOf(source, "\"TRL2001\")")),
            ]);
    }

    [Test]
    public async Task AProjectOrConfigSeverity_ForACorrectnessRule_IsRejected()
    {
        var compilation = Harness.Compile("public sealed class Sample { }");
        compilation = compilation.WithOptions(
            compilation
                .Options.WithSpecificDiagnosticOptions([
                    new("TRL3005", ReportDiagnostic.Suppress),
                    new("TRL2102", ReportDiagnostic.Suppress),
                ])
                .WithSyntaxTreeOptionsProvider(
                    new Severities(
                        global:
                        [
                            ("TRL2006", ReportDiagnostic.Suppress),
                            ("TRL2101", ReportDiagnostic.Suppress),
                        ],
                        local:
                        [
                            ("TRL3002", ReportDiagnostic.Warn),
                            ("TRL2003", ReportDiagnostic.Error),
                        ]
                    )
                )
        );

        CSharpGeneratorDriver
            .Create(new SuppressionGuard())
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out var reported);

        await Assert
            .That(reported.Select(d => Regex.Match(d.GetMessage(), "TRL[0-9]{4}").Value))
            .IsEquivalentTo(["TRL3005", "TRL2006", "TRL3002"]);
    }

    sealed class Severities(
        (string Id, ReportDiagnostic Severity)[] global,
        (string Id, ReportDiagnostic Severity)[] local
    ) : SyntaxTreeOptionsProvider
    {
        public override GeneratedKind IsGenerated(
            SyntaxTree tree,
            CancellationToken cancellationToken
        ) => GeneratedKind.NotGenerated;

        public override bool TryGetDiagnosticValue(
            SyntaxTree tree,
            string diagnosticId,
            CancellationToken cancellationToken,
            out ReportDiagnostic severity
        ) => Find(local, diagnosticId, out severity);

        public override bool TryGetGlobalDiagnosticValue(
            string diagnosticId,
            CancellationToken cancellationToken,
            out ReportDiagnostic severity
        ) => Find(global, diagnosticId, out severity);

        static bool Find(
            (string Id, ReportDiagnostic Severity)[] set,
            string id,
            out ReportDiagnostic severity
        )
        {
            foreach (var entry in set)
                if (entry.Id == id)
                {
                    severity = entry.Severity;
                    return true;
                }
            severity = ReportDiagnostic.Default;
            return false;
        }
    }
}
