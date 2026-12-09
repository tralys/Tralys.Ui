using Tralys.Ui.Diagnostics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

public sealed partial class UiView
{
    bool _tracing;

    // A list of its own, recording no spans and marking nothing painted, so the view's list and its next patch stay put.
    internal List<(object? Drawer, string Name, string Operands)> Trace()
    {
        VerifyAccess();
        var trace = new DrawTrace();
        _tracing = true;
        try
        {
            DrawFrame(
                new DrawList(new GradientRampAtlas()) { RecordsSpans = false, Trace = trace }
            );
        }
        finally
        {
            _tracing = false;
        }
        return trace.Lines;
    }
}
