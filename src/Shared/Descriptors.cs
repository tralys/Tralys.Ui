using Microsoft.CodeAnalysis;

namespace Tralys.Ui.CodeGen;

static class Descriptors
{
    public const string CorrectnessTag = "Tralys.Correctness";

    public static DiagnosticDescriptor Correctness(string id, string title, string message) =>
        new(
            id,
            title,
            message,
            "Tralys.Ui",
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            customTags: [WellKnownDiagnosticTags.NotConfigurable, CorrectnessTag]
        );

    public static DiagnosticDescriptor CompilationEndCorrectness(
        string id,
        string title,
        string message
    ) =>
        new(
            id,
            title,
            message,
            "Tralys.Ui",
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            customTags:
            [
                WellKnownDiagnosticTags.CompilationEnd,
                WellKnownDiagnosticTags.NotConfigurable,
                CorrectnessTag,
            ]
        );

    public static DiagnosticDescriptor Hint(string id, string title, string message) =>
        new(id, title, message, "Tralys.Ui", DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
