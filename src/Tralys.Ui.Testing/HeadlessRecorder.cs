using Tralys.Ui.Rendering;

namespace Tralys.Ui.Testing;

/// <summary>Records a view's frames into a draw list of its own that no renderer submits, as a host readies the list it
/// draws: each frame starts a frame of the list's gradient ramps and clears the ranges the last one patched.</summary>
public sealed class HeadlessRecorder
{
    readonly GradientRampAtlas _ramps = new();
    readonly DrawList _list;

    public HeadlessRecorder() => _list = new DrawList(_ramps);

    /// <summary>Records <paramref name="view"/>'s frame, after its update.</summary>
    /// <returns>Whether the list changed, rebuilt or patched.</returns>
    [FramePath]
    public bool Record(IRenderedView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _ramps.BeginFrame();
        _list.ClearPatchedRanges();
        return view.Render(_list);
    }
}
