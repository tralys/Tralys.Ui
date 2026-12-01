using System.Numerics;
using Tralys.Ui.Diagnostics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

public sealed partial class UiView
{
    readonly CanvasPaths _canvasPaths = new();
    ValueList<Node> _paintDirty;
    ValueList<Node> _ordered;
    bool _compositeDirty = true;
    DrawList? _lastList;
    long _lastGeneration;
    DrawList? _verified;

    internal void MarkPaint(Node node)
    {
        node.Dirty |= Dirty.Paint;
        QueuePaint(node);
    }

    void QueuePaint(Node node)
    {
        if (node.PaintQueued || !node.IsMounted)
            return;
        node.PaintQueued = true;
        _paintDirty.Add(node);
    }

    void ClearPaintQueue()
    {
        for (var i = 0; i < _paintDirty.Count; i++)
            _paintDirty[i].PaintQueued = false;
        _paintDirty.Clear();
    }

    internal void MarkComposite() => _compositeDirty = true;

    void RemovePaintDirty(Node node)
    {
        node.PaintQueued = false;
        var index = _paintDirty.IndexOf(node);
        if (index >= 0)
            _paintDirty.RemoveAtSwap(index);
    }

    /// <summary>Brings <paramref name="list"/> up to date: as it was when nothing changed, patched in place when only
    /// what some nodes draw changed and the engine accepts the patch, else rebuilt.</summary>
    /// <returns>Whether the list changed.</returns>
    public bool Render(DrawList list)
    {
        using var entered = Context.Enter();
        ArgumentNullException.ThrowIfNull(list);
        VerifyAccess();
        PlaceLayers(beforePaint: true);
        var rebuild =
            _compositeDirty
            || list != _lastList
            || list.Generation != _lastGeneration
            || list.IsStale;
        if (!rebuild)
        {
            if (!list.RetainRamps())
                rebuild = true;
            else if (_paintDirty.Count == 0 && _faded.Count == 0)
            {
                if (Context.Checks)
                    Verify(list);
                return false;
            }
            else
            {
                try
                {
                    rebuild = !Patch(list) || !PatchFades(list);
                }
                catch
                {
                    list.AbortPatch();
                    _compositeDirty = true;
                    throw;
                }
            }
        }

        if (rebuild)
            Rebuild(list);
        else if (Context.Checks)
            Verify(list);
        return true;
    }

    void Verify(DrawList list)
    {
        var rebuilt = _verified ??= new DrawList(new GradientRampAtlas(list.Ramps.Rows))
        {
            RecordsSpans = false,
        };
        rebuilt.Ramps.BeginFrame();
        rebuilt.ShadowDownsample = list.ShadowDownsample;
        DrawFrame(rebuilt);
        if (DrawListDifference.Of(list, rebuilt) is { } difference)
            throw Faults.FrameDiffers(difference);
    }

    bool Patch(DrawList list)
    {
        for (var i = 0; i < _paintDirty.Count; i++)
        {
            var node = _paintDirty[i];
            if (!Drawn(node))
                continue;
            if (node.Payload is EditorPayload editor && !PatchCaret(node, editor, list))
                return false;
            if ((node.Dirty & Dirty.Paint) == 0)
                continue;
            if (
                !node.Recorded.In(list, out var span)
                || !PatchSpan(list, span, Record(node, FrameSize(node)))
            )
                return false;
        }
        ClearPaintQueue();
        return true;
    }

    static bool Drawn(Node node)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (!n.IsMounted || n.Unshown)
                return false;
        }
        return true;
    }

    void Rebuild(DrawList list)
    {
        Stats.Rebuilt = true;
        DrawFrame(list);
        ClearPaintQueue();
        ClearFades();
        _compositeDirty = false;
        _lastList = list;
        _lastGeneration = list.Generation;
    }

    void DrawFrame(DrawList list)
    {
        list.Begin(PixelWidth, PixelHeight);
        list.Textures = this;
        list.PushTransform(Matrix3x2.CreateScale(_scale));
        DrawChildren(_root, list);
        DrawLayers(list, boundary: null);
        list.Pop();
    }

    void DrawChildren(Node parent, DrawList list)
    {
        var start = _ordered.Count;
        Ordered(parent);
        var end = _ordered.Count;
        for (var i = start; i < end; i++)
            DrawNode(_ordered[i], list);
        _ordered.Truncate(start);
#if DEBUG
        DrawFaults(parent, list);
#endif
    }

    void Ordered(Node parent)
    {
        var start = _ordered.Count;
        Collect(parent);
        var items = _ordered.AsSpan(start, _ordered.Count - start);
        for (var i = 1; i < items.Length; i++)
        {
            var node = items[i];
            var j = i - 1;
            while (j >= 0 && ZOf(items[j]) > ZOf(node))
            {
                items[j + 1] = items[j];
                j--;
            }
            items[j + 1] = node;
        }
    }

    void Collect(Node parent)
    {
        for (var child = parent._first; child is not null; child = child._next)
        {
            if (child.Unshown || child.Kind == NodeKind.Layer)
                continue;
            if (child.Kind == NodeKind.Span)
                continue;
            if (child.IsTransparent)
                Collect(child);
            else
                _ordered.Add(child);
        }
    }

    static Size FrameSize(Node node) => Own(node, node._bounds.Size);

    internal static Matrix3x2 LocalTransform(Node node)
    {
        var bounds = node._bounds;
        var matrix = Turn(node, bounds.Size);
        var visual = node.Visual;
        if (!visual.Transform.IsIdentity)
        {
            var origin = visual.TransformOrigin ?? new Vector2(0.5f, 0.5f);
            var pivot = new Vector2(origin.X * bounds.Width, origin.Y * bounds.Height);
            matrix *=
                Matrix3x2.CreateTranslation(-pivot)
                * visual.Transform.Matrix
                * Matrix3x2.CreateTranslation(pivot);
        }
        if (!node.Placed.IsIdentity)
            matrix *= node.Placed.Matrix;
        return matrix * Matrix3x2.CreateTranslation(bounds.X, bounds.Y);
    }

    void DrawNode(Node node, DrawList list)
    {
        var outer = list.Trace?.Enter(node);
        var size = FrameSize(node);
        var commands = CommandsOf(node, size);

        list.PushTransform(LocalTransform(node));
        var visual = node.Visual;
        var opacity = visual.Opacity ?? 1f;
        if (opacity < 1f)
            PushFade(node, opacity, list);
        if (visual.Mask.IsVisible)
            list.PushOpacityMask(visual.Mask, new Rect(size));

        var shadow = node.Payload is TextPayload { Props.Shadow: { } cast }
            ? cast
            : (DropShadow?)null;
        if (shadow is { } drop)
            list.PushDropShadow(drop);
        DrawSpan(list, ref node.Recorded, commands);
        if (shadow is not null)
            list.Pop();
        if (node.Payload is EditorPayload editor)
        {
            var caretDirty = editor.CaretDirty;
            DrawCaret(editor, list, size);
            if (_tracing)
                editor.CaretDirty = caretDirty;
        }

        var clips = node.Layout.Overflow != Overflow.Visible;
        var gutters = clips && PushContentClip(node, size, list);

        var scrolled = node.ScrollApplied != default;
        if (scrolled)
            list.PushTransform(Matrix3x2.CreateTranslation(-node.ScrollApplied));
        DrawChildren(node, list);
        if (scrolled)
            list.Pop();

        if (gutters)
            list.Pop();
        if (clips)
            list.Pop();
        if (HoldsLayers(node))
            DrawHeldLayers(node, list);
        if (visual.Mask.IsVisible)
            list.Pop();
        if (opacity < 1f)
            list.Pop();
        list.Pop();
        list.Trace?.Leave(outer);
    }

    static bool PushContentClip(Node node, Size size, DrawList list)
    {
        var clip = ContentClipOf(node, size);
        list.PushClip(clip.Rounded, clip.Radius);
        if (!clip.Cuts)
            return false;
        list.PushClip(clip.Box);
        return true;
    }

    // Rounded at the box's own corners and cut square at its gutter, so content beside the gutter keeps its corners.
    static ContentClip ContentClipOf(Node node, Size size)
    {
        var border = node.Layout.Border;
        var radius = node.Visual.Radius.Deflate(border);
        var box = PaddingBox(node, size);
        return radius == default || node.Gutter == default
            ? new ContentClip(box, radius, box)
            : new ContentClip(new Rect(size).Deflate(border), radius, box);
    }

    readonly record struct ContentClip(Rect Rounded, CornerRadius Radius, Rect Box)
    {
        public bool Cuts => Rounded != Box;

        public bool Contains(Vector2 point) =>
            Box.Contains(point) && InRounded(Rounded, Radius, point);
    }

    static void DrawSpan(DrawList list, ref RecordedSpan recorded, RenderCommandBuffer commands)
    {
        var span = list.BeginSpan();
        list.Draw(commands);
        list.EndSpan(span);
        recorded.Drawn(list, span);
    }

    static bool PatchSpan(DrawList list, int span, RenderCommandBuffer commands)
    {
        if (!list.BeginPatch(span))
            return false;
        list.Draw(commands);
        return list.EndPatch();
    }

    static bool NeedsRecord(Node node, Size size) =>
        (node.Dirty & Dirty.Paint) != 0
        || node.Recorded.Commands is null
        || node.RecordedSize != size
        || node.Recorded.Commands.IsStale;

    RenderCommandBuffer CommandsOf(Node node, Size size) =>
        node.Recorded.Commands is { } commands && !NeedsRecord(node, size)
            ? commands
            : Record(node, size);

    RenderCommandBuffer Record(Node node, Size size)
    {
        var buffer = node.Recorded.Buffer();
        var dc = buffer.Open();
        var recorded = false;
        try
        {
            switch (node.Kind)
            {
                case NodeKind.Box or NodeKind.Grid or NodeKind.Layer or NodeKind.Layout:
                    RecordBox(dc, node, size);
                    break;
                case NodeKind.Text:
                    node.PayloadOf<TextPayload>().Record(dc, this);
                    break;
                case NodeKind.EditableText:
                    node.PayloadOf<EditorPayload>().Record(dc, size);
                    break;
                case NodeKind.Canvas:
                    DrawCanvas(buffer, dc, node.PayloadOf<CanvasPayload>(), size);
                    break;
                case NodeKind.Image:
                    node.PayloadOf<ImagePayload>().Record(dc, size);
                    break;
            }
            recorded = true;
        }
        finally
        {
            if (!recorded)
            {
                buffer.Clear();
                _compositeDirty = true;
            }
            else if (!_tracing)
            {
                node.RecordedSize = size;
                node.Dirty &= ~Dirty.Paint;
                Stats.Paints++;
                Recorded?.Add(node);
            }
        }
        return buffer;
    }

    void DrawCanvas(RenderCommandBuffer buffer, DrawingContext dc, CanvasPayload canvas, Size size)
    {
        if (!canvas.Draw(dc, size, _scale, _canvasPaths))
            buffer.Clear();
    }

    void RecordBox(DrawingContext dc, Node node, Size size)
    {
        var visual = node.Visual;
        var rect = new Rect(size);
        var border = SnapBorder(node.Layout.Border);
        var shadow = visual.Shadow;
        if (!shadow.IsInset && shadow.Color.A > 0)
            dc.DrawBoxShadow(rect, visual.Radius, shadow);
        dc.DrawBox(rect, visual.Radius, border, visual.Background, visual.BorderPaint);
        if (shadow.IsInset && shadow.Color.A > 0)
            dc.DrawBoxShadow(rect.Deflate(border), visual.Radius.Deflate(border), shadow);
    }

    Thickness SnapBorder(Thickness border) =>
        border.IsZero
            ? border
            : new Thickness(
                SnapWidth(border.Left),
                SnapWidth(border.Top),
                SnapWidth(border.Right),
                SnapWidth(border.Bottom)
            );

    float SnapWidth(float width) =>
        width <= 0f
            ? 0f
            : MathF.Max(1f, MathF.Round(width * _scale, MidpointRounding.AwayFromZero)) / _scale;
}
