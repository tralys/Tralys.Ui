using Tralys.Ui.Diagnostics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

public sealed partial class UiView
{
    bool _tracing;

    // A list of its own, recording no spans and marking nothing painted, so the view's list and its next patch stay put.
    internal void Trace(Action<object?, string, string> line)
    {
        VerifyAccess();
        _tracing = true;
        try
        {
            DrawFrame(
                new DrawList(new GradientRampAtlas())
                {
                    RecordsSpans = false,
                    Trace = new DrawTrace(line),
                }
            );
        }
        finally
        {
            _tracing = false;
        }
    }
}
