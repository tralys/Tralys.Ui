using Microsoft.CodeAnalysis;

namespace Tralys.Ui.CodeGen;

static class Descriptors
{
    public const string CorrectnessTag = "Tralys.Correctness";

    const string Category = "Tralys.Ui";

    public static DiagnosticDescriptor Correctness(
        string id,
        string title,
        string message,
        bool compilationEnd = false
    ) =>
        new(
            id,
            title,
            message,
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            customTags: compilationEnd
                ?
                [
                    WellKnownDiagnosticTags.CompilationEnd,
                    WellKnownDiagnosticTags.NotConfigurable,
                    CorrectnessTag,
                ]
                : [WellKnownDiagnosticTags.NotConfigurable, CorrectnessTag]
        );

    public static DiagnosticDescriptor Hint(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static DiagnosticDescriptor Note(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Info, isEnabledByDefault: true);
}
