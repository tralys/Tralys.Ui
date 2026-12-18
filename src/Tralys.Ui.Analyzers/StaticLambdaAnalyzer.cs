using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Analyzers;

/// <summary>Requires a lambda that a frame path builds, converted to a <c>[FramePath]</c> delegate type or passed to a
/// <c>[FramePath]</c> parameter (<c>Callback.Of</c>, <c>CanvasDraw</c>, ...), to be <c>static</c> (TRL3002): the compiler
/// caches it then, and two callbacks holding it compare equal. Built anywhere else, it runs once and may capture. What a
/// frame path is, and what it may not allocate, is Tralys.Analyzers', so a project that doesn't reference it has no frame
/// path to hold.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StaticLambdaAnalyzer : DiagnosticAnalyzer
{
    static readonly DiagnosticDescriptor NotStatic = Descriptors.Correctness(
        "TRL3002",
        "A callback, handler, slot or draw lambda is not static",
        "Make this lambda static and pass what it needs as its state; built on a frame path, callbacks compare by their delegate, which a lambda that isn't static may make anew"
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [NotStatic];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (FramePathMark.Declared(start.Compilation))
                start.RegisterOperationBlockStartAction(Start);
        });
    }

    static void Start(OperationBlockStartAnalysisContext context)
    {
        if (FramePaths.OnFramePath(context.OwningSymbol))
            context.RegisterOperationAction(
                c => Check(c.Operation, c.ReportDiagnostic),
                OperationKind.AnonymousFunction
            );
        else
            context.RegisterOperationAction(
                Root,
                OperationKind.AnonymousFunction,
                OperationKind.LocalFunction
            );
    }

    static void Root(OperationAnalysisContext context)
    {
        var root = context.Operation;
        if (!FramePaths.IsRoot(root))
            return;
        for (var outer = root.Parent; outer is not null; outer = outer.Parent)
        {
            if (FramePaths.IsRoot(outer))
                return;
        }
        foreach (var operation in root.Descendants())
            Check(operation, context.ReportDiagnostic);
    }

    static void Check(IOperation operation, Action<Diagnostic> report)
    {
        if (
            operation is IAnonymousFunctionOperation { Symbol.IsStatic: false } lambda
            && FramePaths.IsCarrier(lambda)
            && !Within<IThrowOperation>(lambda)
            && !Within<IAttributeOperation>(lambda)
        )
            report(Diagnostic.Create(NotStatic, lambda.Syntax.GetLocation()));
    }

    static bool Within<T>(IOperation operation)
        where T : IOperation
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is T)
                return true;
        }
        return false;
    }
}
