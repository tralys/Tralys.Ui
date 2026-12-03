namespace Tralys.Ui;

public sealed partial class UiView
{
    ValueList<Held<Node>> _gestureNodes;
    ValueList<Rect> _gestureRects;
    ValueList<Rect> _sentGestureRects;

    void SendSystemGestures()
    {
        _gestureRects.Clear();
        for (var i = 0; i < _gestureNodes.Count; )
        {
            if (
                _gestureNodes[i].Item is not { IsMounted: true } node
                || node.Interaction?.Props.ExcludeSystemGestures != true
            )
            {
                _gestureNodes.RemoveAt(i);
                continue;
            }
            i++;
            if (!Drawn(node) || node.VisibleBounds is not { IsEmpty: false } rect)
                continue;
            _gestureRects.Add(
                new Rect(
                    rect.X * _scale,
                    rect.Y * _scale,
                    rect.Width * _scale,
                    rect.Height * _scale
                )
            );
        }
        if (_gestureRects.AsSpan().SequenceEqual(_sentGestureRects.AsSpan()))
            return;
        _sentGestureRects.Clear();
        for (var i = 0; i < _gestureRects.Count; i++)
            _sentGestureRects.Add(_gestureRects[i]);
        _host.SetSystemGestureExclusions(_gestureRects.AsSpan());
    }
}
