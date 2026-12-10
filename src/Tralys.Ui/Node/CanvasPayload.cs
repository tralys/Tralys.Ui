using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

[FramePath]
public delegate void CanvasDraw<in TState>(DrawingContext dc, TState state, CanvasInfo info);

[FramePath]
public delegate bool CanvasHit<in TState>(TState state, Vector2 point, Size size);

/// <summary>What a canvas draws into: its content box from (0, 0) to <see cref="Size"/>.</summary>
[FramePath]
public readonly ref struct CanvasInfo
{
    readonly CanvasPaths _paths;

    internal CanvasInfo(Size size, float scale, CanvasPaths paths)
    {
        Size = size;
        Scale = scale;
        _paths = paths;
    }

    public Size Size { get; }

    /// <summary>Device pixels per layout unit.</summary>
    public float Scale { get; }

    /// <summary>A cleared scratch path, filled <see cref="FillRule.EvenOdd"/> until set; each call in one draw gives
    /// another, so one can be combined with another. Drawing a path copies it.</summary>
    public PathBuilder Path() => _paths.Next();
}

[FramePath]
internal abstract class CanvasPayload : NodePayload, Mvvm.IChangeObserver
{
    internal Mvvm.Dependencies _dependencies;
    internal Node? Node;
    internal UiView? View;

    public ref Mvvm.Dependencies Dependencies => ref _dependencies;

    public void OnChanged(object source, int property)
    {
        if (Node is { IsMounted: true } node && View is { } view)
            view.MarkPaint(node);
    }

    internal void Attach(UiView view, Node node)
    {
        View = view;
        Node = node;
        if (!ReferenceEquals(_dependencies.Dispatcher, view.Context.Dispatcher))
            _dependencies = new Mvvm.Dependencies(view.Context.Dispatcher);
    }

    public override void Detached(UiView view) => _dependencies.Clear();

    /// <summary>Draws the canvas; false when its draw faulted, so what it recorded is left out.</summary>
    internal abstract bool Draw(DrawingContext dc, Size size, float scale, CanvasPaths paths);

    internal abstract bool HasHitTest { get; }

    internal abstract bool HitTest(Vector2 point, Size size);
}

[FramePath]
[Seam]
internal sealed class CanvasPayload<TState> : CanvasPayload
{
    HeldValue<TState> _state;
    CanvasDraw<TState>? _draw;
    CanvasHit<TState>? _hit;

    [MemberNotNullWhen(true, nameof(_draw))]
    bool Written => _draw is not null;

    internal bool Write(TState state, CanvasDraw<TState> draw, CanvasHit<TState>? hit)
    {
        if (_state.Is(state) && ReferenceEquals(_draw, draw) && ReferenceEquals(_hit, hit))
            return false;
        _state.Hold(state);
        _draw = draw;
        _hit = hit;
        return true;
    }

    internal override bool Draw(DrawingContext dc, Size size, float scale, CanvasPaths paths)
    {
        if (!Written)
            throw Unwritten();
        paths.Reset();
        var tracking = Mvvm.Observation.Track(this);
        var drawn = false;
        try
        {
            drawn = UserCode.RunRetried(
                (Draw: _draw, State: _state.Value, Size: size, Scale: scale, Paths: paths),
                dc,
                static (canvas, dc) =>
                    canvas.Draw(
                        dc,
                        canvas.State,
                        new CanvasInfo(canvas.Size, canvas.Scale, canvas.Paths)
                    )
            );
            return drawn;
        }
        finally
        {
            tracking.Complete(keepDropped: !drawn);
        }
    }

    internal override bool HasHitTest => _hit is not null;

    internal override bool HitTest(Vector2 point, Size size) =>
        Written && _hit is { } hit
            ? UserCode.Run(
                (hit, state: _state.Value, point, size),
                static at => at.hit(at.state, at.point, at.size),
                false
            )
            : throw Unwritten();

    static InvalidOperationException Unwritten() =>
        new("A canvas draws and hit-tests only after its primitive wrote it.");

    public override void Release(UiView view)
    {
        _dependencies.Clear();
        _state.Clear();
        _draw = null;
        _hit = null;
        Node = null;
        View = null;
        Pool<CanvasPayload<TState>>.Return(this);
    }
}
