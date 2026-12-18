using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Tralys.Ui.Analyzers;

namespace Tralys.Ui.Generators.Tests;

public sealed class SuppressionGuardTests
{
    [Test]
    public async Task APragmaOrNoWarn_DoesNotSilenceACorrectnessRule()
    {
        const string source = """
            using Tralys.Ui;

            namespace Sample;

            sealed class Model
            {
                public int Count;
            }

            static class Wiring
            {
                [FramePath]
                static void Wire(Model model)
                {
                    #pragma warning disable TRL3002
                    var hushed = Callback.Of(model, m => m.Count++);
                    #pragma warning restore TRL3002
                    var plain = Callback.Of(model, m => m.Count--);
                }
            }
            """;

        var reported = await Harness.Analyze(
            new StaticLambdaAnalyzer(),
            source,
            options =>
                options.WithSpecificDiagnosticOptions([new("TRL3002", ReportDiagnostic.Suppress)])
        );

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL3002", Harness.LineOf(source, "var hushed")),
                ("TRL3002", Harness.LineOf(source, "var plain")),
            ]);
    }

    [Test]
    public async Task ASuppressionAttributeOrPragma_NamingACorrectnessRule_IsRejected()
    {
        const string source = """
            using System.Diagnostics.CodeAnalysis;

            [assembly: UnconditionalSuppressMessage("Tralys.Ui", "TRL3005:Unmarked")]

            #pragma warning disable TRL3002, TRL2101
            public sealed class Sample
            {
                [SuppressMessage("Tralys.Ui", "TRL3007")]
                public int Named() => 0;

                [SuppressMessage("Tralys.Ui", "TRL2101")]
                public int Hint() => 0;
            }
            #pragma warning restore TRL3002
            """;

        var reported = Harness
            .Diagnostics(new SuppressionGuard(), source)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(Harness.Located);

        await Assert
            .That(reported)
            .IsEquivalentTo([
                ("TRL0002", Harness.LineOf(source, "TRL3005:")),
                ("TRL0002", Harness.LineOf(source, "disable TRL3002")),
                ("TRL0002", Harness.LineOf(source, "\"TRL3007\")")),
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
                    new("TRL2101", ReportDiagnostic.Suppress),
                ])
                .WithSyntaxTreeOptionsProvider(
                    new Severities(
                        global:
                        [
                            ("TRL3027", ReportDiagnostic.Suppress),
                            ("TRL2101", ReportDiagnostic.Suppress),
                        ],
                        local:
                        [
                            ("TRL3002", ReportDiagnostic.Warn),
                            ("TRL3004", ReportDiagnostic.Error),
                        ]
                    )
                )
        );

        Harness.Run([new SuppressionGuard()], compilation, out var reported);

        await Assert
            .That(reported.Select(d => Regex.Match(d.GetMessage(), "TRL[0-9]{4}").Value))
            .IsEquivalentTo(["TRL3005", "TRL3027", "TRL3002"]);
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
