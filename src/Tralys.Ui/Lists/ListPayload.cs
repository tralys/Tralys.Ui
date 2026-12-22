using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

internal abstract class ListPayload : NodePayload
{
    internal abstract Size Measure(Avail width, Avail height);

    internal abstract bool Arrange(Size size);

    internal abstract void UnmountRows();

    internal abstract void ForgetWidest();

    internal abstract int ShownIndex(int index);

    internal abstract bool IsGrid { get; }
}

[FramePath]
internal sealed class ListPayload<TItem>
    : ListPayload,
        IItemsSourceListener,
        IChangeObserver,
        INavigableRows<TItem>,
        IEnabledItems<TItem>
{
    const float FirstEstimate = 25f;

    UiView? _view;
    Node? _node;
    ComponentHost? _owner;
    string _file = "";
    int _line;
    ListProps<TItem> _props;
    IItemsSource<TItem>? _listening;
    Dependencies _dependencies;
    bool _selectionStale = true;

    WindowState _window = new();
    SharedList<float> _sizes;
    SharedList<Node?> _cells;
    SharedList<float> _nextSizes;
    SharedList<Node?> _nextCells;
    SharedList<Node> _loose;
    SharedList<Node> _spares;
    SharedList<Node> _rowNodes;
    Node? _kept;
    Node? _empty;
    FocusState _focus;
    TapState _tap;
    Typeahead _typeahead;

    Handler<PointerEvent> OnDown =>
        Handler<PointerEvent>.Of(this, static (list, ref e) => list.PointerDown(ref e));

    Handler<PointerEvent> OnUp =>
        Handler<PointerEvent>.Of(this, static (list, ref e) => list.PointerUp(ref e));

    Handler<PointerEvent> OnCancel =>
        Handler<PointerEvent>.Of(this, static (list, ref e) => list.PointerCanceled(ref e));

    Handler<KeyEvent> OnKey =>
        Handler<KeyEvent>.Of(this, static (list, ref e) => list.KeyDown(ref e));

    public ref Dependencies Dependencies => ref _dependencies;

    UiView View => _view ?? throw Detached();

    Node ListNode => _node ?? throw Detached();

    ScrollCell Cell =>
        ListNode.Scroller
        ?? throw new InvalidOperationException(
            "A virtual list scrolls with its own handle, which another scroll container has taken."
        );

    static InvalidOperationException Detached() =>
        new("A virtual list's payload is used only while attached to its node.");

    bool Horizontal => _props.Horizontal;

    int Columns => _window.Columns;

    internal override bool IsGrid => _props.Columns > 1 || _props.ColumnWidth > 0f;

    float Gap => ListNode.Layout.RowGap;

    internal void Attach(UiView view, Node node, ComponentHost? owner, string file, int line)
    {
        _view = view;
        _node = node;
        _owner = owner;
        _file = file;
        _line = line;
        if (!ReferenceEquals(_dependencies.Dispatcher, view.Context.Dispatcher))
            _dependencies = new Dependencies(view.Context.Dispatcher);
    }

    internal InteractionProps Interaction(Cursor? cursor, bool autoFocus, int tabIndex) =>
        new()
        {
            Focusable = true,
            AutoFocus = autoFocus,
            TabIndex = tabIndex,
            TabNavigation = Navigation.Once,
            OnPointerDown = OnDown,
            OnPointerUp = OnUp,
            OnPointerCancel = OnCancel,
            OnKeyDown = OnKey,
            Cursor = cursor,
        };

    internal bool Write(in ListProps<TItem> props)
    {
        if (_props == props)
            return false;
        var old = _props;
        if (ReferenceEquals(old.Items, props.Items) && old.Horizontal != props.Horizontal)
            Hold();
        _props = props;
        if (!ReferenceEquals(old.Items, props.Items))
            NewSource(props.Items);
        else if (old.ItemKey != props.ItemKey)
            Loosen(stale: true);
        if (
            old.Selection != props.Selection
            || old.SelectionMode != props.SelectionMode
            || _listening is null
        )
            _selectionStale = true;
        View.InvalidateMeasure(ListNode);
        return true;
    }

    void NewSource(IItemsSource<TItem> items)
    {
        var first = _listening is null;
        _listening?.RemoveListener(this);
        _listening = items;
        items.AddListener(this);
        Loosen(stale: true);
        _window.HeldLine = -1;
        _window.Widest = 0f;
        ListNode.Scroller?.Restart(first);
    }

    void Loosen(bool stale)
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row)
                _loose.Add(row);
        }
        _cells.Clear();
        _sizes.Clear();
        _window.First = -1;
        if (!stale)
            return;
        for (var i = 0; i < _loose.Count; i++)
            Unplace(HostOf(_loose[i]));
        if (_kept is { } kept)
            Unplace(HostOf(kept));
    }

    static void Unplace(RowHost<TItem> host)
    {
        host.Stale = true;
        host.At = -1;
    }

    static RowHost<TItem> HostOf(Node row) => row.HostOf<RowHost<TItem>>();

    UiKey KeyAt(int index) => _props.ItemKey.Read(_props.Items.ItemAt(index));

    double MainOffset() => Horizontal ? Cell.Current.X : Cell.Current.Y;

    double ViewStart =>
        MainOffset() - (Horizontal ? ListNode.Layout.Padding.Left : ListNode.Layout.Padding.Top);

    float InsetU
    {
        get
        {
            ref readonly var layout = ref ListNode.Layout;
            var (border, pad) = (layout.Border, layout.Padding);
            return Horizontal
                ? border.Left + border.Right + pad.Left + pad.Right
                : border.Top + border.Bottom + pad.Top + pad.Bottom;
        }
    }

    float InsetV
    {
        get
        {
            ref readonly var layout = ref ListNode.Layout;
            var (border, pad) = (layout.Border, layout.Padding);
            return Horizontal
                ? border.Top + border.Bottom + pad.Top + pad.Bottom
                : border.Left + border.Right + pad.Left + pad.Right;
        }
    }

    float BorderV
    {
        get
        {
            ref readonly var border = ref ListNode.Layout.Border;
            return Horizontal ? border.Top + border.Bottom : border.Left + border.Right;
        }
    }

    void SetMainOffset(double value) => Cell.Current = WithMain(Cell.Current, value);

    void ShiftOffset(double by)
    {
        if (by == 0d || ListNode.Scroller is not { } cell)
            return;
        var shift = MainVector(by);
        var shifted = cell.Current + shift;
        cell.Current = new ScrollOffset(Math.Max(0d, shifted.X), Math.Max(0d, shifted.Y));
        if (cell.Motion == ScrollMotion.Glide)
        {
            cell.GlideFrom += shift;
            cell.GlideTo += shift;
        }
    }

    Geometry Measuring(float viewportU, float viewportV, bool crossExact, bool widest)
    {
        var layout = ListNode.Layout;
        var pad = layout.Padding;
        var count = _props.Items.Count;
        var padV = Horizontal ? pad.Top : pad.Left;
        var gap = Gap;
        var shape = ListShape.Of(
            _props.Columns,
            _props.ColumnWidth,
            _props.FillWidth,
            _props.RowHeight,
            _props.FixedRowHeight ? _props.RowGrowth : 0f,
            MathF.Max(0f, viewportV - padV - (Horizontal ? pad.Bottom : pad.Right)),
            gap
        );
        var g = new Geometry
        {
            Horizontal = Horizontal,
            Columns = shape.Columns,
            Count = count,
            Lines = (count + shape.Columns - 1) / shape.Columns,
            Gap = gap,
            BorderU = Horizontal ? layout.Border.Left : layout.Border.Top,
            BorderV = Horizontal ? layout.Border.Top : layout.Border.Left,
            PadU = Horizontal ? pad.Left : pad.Top,
            PadEndU = Horizontal ? pad.Right : pad.Bottom,
            PadV = padV,
            ViewportU = viewportU,
            ViewportV = viewportV,
            CrossExact = crossExact,
            Widest = widest,
            CellV = shape.Cell,
            Row = shape.Row,
        };
        g.Bounded = !_props.RealizeAll && float.IsFinite(viewportU);
        g.Cache = g.Bounded ? MathF.Max(0f, _props.CacheLength ?? viewportU / 2f) : 0f;
        return g;
    }

    internal override Size Measure(Avail width, Avail height)
    {
        var horizontal = Horizontal;
        var main = horizontal ? width : height;
        var cross = horizontal ? height : width;
        var pbU = InsetU;
        var gutterV = GutterOffered(main);
        var pbV = InsetV + gutterV;

        float mainSize;
        float crossSize;
        var unbounded = !main.IsBounded && main.Kind != AvailKind.MinContent;
        _window.MeasuredUnbounded |= unbounded && !_props.RealizeAll;
        if (!unbounded || !_props.RealizeAll)
        {
            mainSize = main.IsBounded ? main.Value : pbU;
            crossSize = Cross(cross, pbV, _window.Widest);
        }
        else
        {
            // Only the arranged rows set _window.Widest; setting it here flips it against the arrange every layout.
            var across = cross.IsExact || (IsGrid && cross.IsBounded);
            var g = Measuring(
                float.PositiveInfinity,
                across ? cross.Value - BorderV - gutterV : float.NaN,
                across,
                widest: !across
            );
            mainSize = pbU;
            _window.NextWidest = 0f;
            Reshape(g);
            if (g.Count > 0)
            {
                Realize(ref g, anchor: 0, anchorU: 0d);
                mainSize += (float)RunEnd(g.Gap);
            }
            crossSize = Cross(cross, pbV, _window.NextWidest);
        }
        return horizontal ? new Size(mainSize, crossSize) : new Size(crossSize, mainSize);
    }

    // Only the width a list fits its content in reads the rows shown; more from the last layout holds its last width.
    float Cross(Avail cross, float pbV, float widest)
    {
        if (cross.IsExact || (IsGrid && cross.IsBounded))
            return cross.Value;
        var columns = Math.Max(1, _props.Columns);
        var cell =
            _props.ColumnWidth > 0f ? _props.ColumnWidth
            : cross.Kind == AvailKind.MinContent ? 0f
            : widest;
        return pbV + columns * cell + (columns - 1) * Gap;
    }

    // Never the last arrange's room; a list given no length is given one later, unless it builds every row.
    float GutterOffered(Avail main)
    {
        var gutter = ListNode.Layout.Gutter;
        var vertical = !Horizontal;
        if (!gutter.Keeps(vertical))
            return 0f;
        if (gutter.Room(vertical) > 0f)
            return gutter.Size;
        if (!main.IsBounded)
            return _props.RealizeAll ? 0f : gutter.Size;
        var count = _props.Items.Count;
        if (count == 0)
            return 0f;
        var columns = Math.Max(1, _props.Columns);
        var lines = (count + columns - 1) / columns;
        var row = _props.FixedRowHeight ? _props.RowHeight : Estimate();
        var extent = InsetU + MathF.Max(0f, lines * (row + Gap) - Gap);
        return ScrollGutter.Overflows(extent, main.Value) ? gutter.Size : 0f;
    }

    internal override bool Arrange(Size size)
    {
        var horizontal = Horizontal;
        var border = ListNode.Layout.Border;
        // A flex line probes its items unbounded before it sizes them, so only a list left at its padding faults.
        if (_window.MeasuredUnbounded && !_window.ReportedUnbounded)
        {
            if ((horizontal ? size.Width : size.Height) <= InsetU)
            {
                _window.ReportedUnbounded = true;
                UserCode.Fault(Faults.UnboundedList(horizontal, _file, _line, _owner));
            }
        }
        _window.MeasuredUnbounded = false;
        var room = new Size(
            MathF.Max(0f, size.Width - border.Left - border.Right),
            MathF.Max(0f, size.Height - border.Top - border.Bottom)
        );
        var gutter = ListNode.Layout.Gutter;
        var vertical = !horizontal;
        if (!gutter.Keeps(vertical))
        {
            ListNode.Gutter = default;
            return ArrangeIn(room, gutterV: 0f, out _);
        }
        var kept = gutter.Room(vertical) > 0f || GutterV(ListNode.Gutter) > 0f;
        var probes = gutter.Probes(vertical);
        var before = probes ? Cell.Mark() : default;
        var remeasure = ArrangeIn(room, kept ? gutter.Size : 0f, out var overflows);
        if (!probes || overflows == kept)
            return remeasure;
        Cell.Restore(before);
        ArrangeIn(room, overflows ? gutter.Size : 0f, out var still);
        if (overflows || !still)
            return true;
        // Beside the room other rows are built, or in other columns, so only the rows laid out without it can end it.
        Cell.Restore(before);
        return ArrangeIn(room, gutter.Size, out _);
    }

    float GutterV(Size gutter) => Horizontal ? gutter.Height : gutter.Width;

    void Reshape(in Geometry g)
    {
        _window.Row = g.Row;
        var old = _window.Columns;
        if (g.Columns == old)
            return;
        Hold();
        if (_window.HeldLine >= 0)
            _window.HeldLine = _window.HeldLine * old / g.Columns;
        _window.Columns = g.Columns;
    }

    internal override void ForgetWidest()
    {
        _window.Widest = _window.NextWidest = 0f;
        View.InvalidateMeasure(ListNode);
    }

    // The rows laid out without the room decide whether it is kept, however wide they were laid out this time.
    bool ArrangeIn(Size room, float gutterV, out bool overflows)
    {
        var horizontal = Horizontal;
        ListNode.Gutter = horizontal ? new Size(0f, gutterV) : new Size(gutterV, 0f);
        var viewport = horizontal
            ? new Size(room.Width, MathF.Max(0f, room.Height - gutterV))
            : new Size(MathF.Max(0f, room.Width - gutterV), room.Height);
        var g = Measuring(
            horizontal ? viewport.Width : viewport.Height,
            horizontal ? viewport.Height : viewport.Width,
            crossExact: true,
            widest: true
        );
        Reshape(g);
        if (_selectionStale)
            TrackSelection();
        var cell = Cell;
        var widest = _window.Widest;
        _window.NextWidest = 0f;

        if (g.Count == 0)
        {
            Loosen(stale: false);
            if (_kept is { } kept)
            {
                _loose.Add(kept);
                _kept = null;
            }
            ShowEmpty(viewport);
        }
        else
        {
            HideEmpty();
            // Only rows measured say how far down the content a request reaches.
            if (cell.HasRequest && _sizes.Count == 0 && _props.RowHeight <= 0f)
                Realize(ref g);
            View.ResolveRequests(
                ListNode,
                cell,
                MainVector(Math.Max(0d, ExtentU(g) - g.ViewportU))
            );
            if (!ScrollToIndex(ref g))
            {
                Realize(ref g);
                FollowGlide(ref g);
            }
            for (var round = 0; round < 3; round++)
            {
                var max = Math.Max(0d, ExtentU(g) - g.ViewportU);
                var offset = MainOffset();
                var wanted = cell.ToEnd ? max : Math.Clamp(offset, 0d, max);
                if (wanted == offset)
                    break;
                SetMainOffset(wanted);
                Realize(ref g);
            }
        }

        FocusPending();
        SettleLoose();
        if (
            _kept is { } held
            && HostOf(held).At / g.Columns is var keptLine
            && keptLine < _window.First
            && Placed(keptLine, g) < 0d
        )
            ShiftOffset(SlideToEstimate(g));
        overflows =
            g.Count > 0
            && ScrollGutter.Overflows(
                (float)ExtentWithout(g, horizontal ? room.Height : room.Width),
                g.ViewportU
            );
        var extentU = ExtentU(g);
        cell.ViewportSize = viewport;
        cell.ExtentSize = horizontal
            ? new ScrollSize(extentU, viewport.Height)
            : new ScrollSize(viewport.Width, extentU);
        cell.Max = MainVector(Math.Max(0d, extentU - g.ViewportU));
        View.SettleOffset(ListNode, cell, cell.Max);
        ArrangeRows(ref g, viewport);
        if (g.Count > 0)
        {
            _window.Widest = _window.Narrowed
                ? _window.NextWidest
                : MathF.Max(_window.Widest, _window.NextWidest);
        }
        _window.Narrowed = false;
        Order();
        Trim(ref g);
        return _window.Widest != widest;
    }

    ScrollOffset MainVector(double value) =>
        Horizontal ? new ScrollOffset(value, 0d) : new ScrollOffset(0d, value);

    // The rows in view measured across the whole room, whether or not the room is kept, so both ways decide alike.
    double ExtentWithout(in Geometry g, float roomV)
    {
        var whole = Measuring(g.ViewportU, roomV, crossExact: true, widest: false);
        if (_props.FixedRowHeight)
            return whole.PadU
                + Math.Max(0d, whole.Lines * (double)(whole.Row + whole.Gap) - whole.Gap)
                + whole.PadEndU;
        if (_window.First < 0 || _sizes.Count == 0)
            return ExtentU(whole);
        var columns = Columns;
        var shown = 0f;
        for (var line = 0; line < _sizes.Count; line++)
        {
            var size = 0f;
            for (var c = 0; c < columns; c++)
            {
                if (_cells[line * columns + c] is { } row)
                    size = MathF.Max(size, MeasureRow(ref whole, row));
            }
            shown += size;
        }
        var stride = shown / _sizes.Count + whole.Gap;
        return whole.PadU + Math.Max(0d, whole.Lines * (double)stride - whole.Gap) + whole.PadEndU;
    }

    float Estimate()
    {
        if (_props.FixedRowHeight)
            return float.IsNaN(_window.Row) ? _props.RowHeight : _window.Row;
        if (_props.RowHeight > 0f)
            return _props.RowHeight;
        var total = 0f;
        var lines = 0;
        var columns = Columns;
        for (var i = 0; i < _sizes.Count; i++)
        {
            if (_cells[i * columns] is null || _sizes[i] <= 0f)
                continue;
            total += _sizes[i];
            lines++;
        }
        if (lines > 0)
            _window.Estimate = total / lines;
        return _window.Estimate;
    }

    double RunEnd(float gap)
    {
        if (_window.First < 0 || _sizes.Count == 0)
            return 0d;
        var u = _window.StartU;
        for (var i = 0; i < _sizes.Count; i++)
            u += _sizes[i] + gap;
        return u - gap;
    }

    double ExtentU(in Geometry g)
    {
        double stride = Estimate() + g.Gap;
        if (_window.First < 0 || _sizes.Count == 0)
            return g.PadU + Math.Max(0d, g.Lines * stride - g.Gap) + g.PadEndU;
        var last = _window.First + _sizes.Count - 1;
        return g.PadU + RunEnd(g.Gap) + (g.Lines - 1 - last) * stride + g.PadEndU;
    }

    double LineStart(int line, float gap)
    {
        var u = _window.StartU;
        for (var i = 0; i < line - _window.First; i++)
            u += _sizes[i] + gap;
        return u;
    }

    int LinePast(double u, float gap, out double lineU)
    {
        lineU = _window.StartU;
        for (var i = 0; i < _sizes.Count; i++)
        {
            var end = lineU + _sizes[i];
            if (end > u)
                return _window.First + i;
            lineU = end + gap;
        }
        return _window.First + _sizes.Count;
    }

    // Agrees with the extent, which counts the lines outside the realized rows on from those rows, not from the top.
    double Placed(int line, in Geometry g)
    {
        double stride = Estimate() + g.Gap;
        if (_window.First < 0 || _sizes.Count == 0)
            return line * stride;
        if (line < _window.First)
            return _window.StartU - (_window.First - line) * stride;
        var past = line - _window.First - _sizes.Count;
        return past < 0 ? LineStart(line, g.Gap) : RunEnd(g.Gap) + g.Gap + past * stride;
    }

    // The view must move by the slide returned, or the rows jump under it.
    double SlideToEstimate(in Geometry g)
    {
        var slide = _window.First * (double)(Estimate() + g.Gap) - _window.StartU;
        _window.StartU += slide;
        return slide;
    }

    int LineAt(double u, in Geometry g)
    {
        double stride = Estimate() + g.Gap;
        if (!(stride > 0d))
            return 0;
        int line;
        if (_window.First < 0 || _sizes.Count == 0)
            line = (int)Math.Min(u / stride, g.Lines - 1);
        else if (u < _window.StartU)
            line =
                _window.First
                - (int)Math.Min(Math.Ceiling((_window.StartU - u) / stride), _window.First);
        else
        {
            line = LinePast(u, g.Gap, out var lineU);
            if (line >= _window.First + _sizes.Count)
                line += (int)Math.Min((u - lineU) / stride, g.Lines);
        }
        return Math.Clamp(line, 0, Math.Max(0, g.Lines - 1));
    }

    bool Shown(in Geometry g, double viewStart, out int line, out double u)
    {
        line = -1;
        u = 0d;
        if (_window.First < 0 || _sizes.Count == 0)
            return false;
        line = LinePast(viewStart, g.Gap, out u);
        return line < _window.First + _sizes.Count && u < viewStart + g.ViewportU;
    }

    bool AnchorFor(in Geometry g, double start, double viewStart, out int line, out double u)
    {
        if (MainOffset() > 0d && Shown(g, viewStart, out line, out u))
            return true;

        if (_window.HeldLine >= 0)
        {
            line = _window.HeldLine;
            u = _window.HeldU;
            _window.HeldLine = -1;
            if (line < g.Lines && u <= viewStart && viewStart - u < g.ViewportU)
                return false;
        }

        if (start <= 0d)
        {
            line = 0;
            u = 0d;
            return false;
        }

        line = LineAt(viewStart, g);
        u = Placed(line, g);
        return false;
    }

    void Realize(ref Geometry g, int anchor = -1, double anchorU = 0d)
    {
        var settles = anchor < 0;
        var viewStart = MainOffset() - g.PadU;
        var start = g.Bounded ? viewStart - g.Cache : double.NegativeInfinity;
        var end = g.Bounded ? viewStart + g.ViewportU + g.Cache : double.PositiveInfinity;
        var holds = settles && AnchorFor(g, start, viewStart, out anchor, out anchorU);
        anchor = Math.Clamp(anchor, 0, Math.Max(0, g.Lines - 1));

        var byKey = View.RowKeys.Rent();
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row)
                Collect(byKey, row);
        }
        for (var i = 0; i < _loose.Count; i++)
            Collect(byKey, _loose[i]);
        _loose.Clear();
        if (_kept is { } kept)
            Collect(byKey, kept);
        _kept = null;

        _nextSizes.Clear();
        _nextCells.Clear();
        var line = anchor;
        var u = anchorU;
        do
        {
            u += RealizeLine(ref g, byKey, line, append: true) + g.Gap;
            line++;
        } while (u < end && line < g.Lines);
        var nextLast = line - 1;

        line = anchor - 1;
        u = anchorU;
        while (u > start && line >= 0)
        {
            u -= RealizeLine(ref g, byKey, line, append: false) + g.Gap;
            line--;
        }
        var nextFirst = line + 1;

        var startMoved = 0d;
        var grown = 0f;
        var oldLast = _window.First + _sizes.Count - 1;
        var firstKept = Math.Max(nextFirst, _window.First);
        if (holds && _window.First >= 0 && firstKept <= Math.Min(nextLast, oldLast))
        {
            var nextKeptU = u;
            for (var l = nextFirst; l < firstKept; l++)
                nextKeptU += _nextSizes[l - nextFirst] + g.Gap;
            startMoved = LineStart(firstKept, g.Gap) - nextKeptU;
            for (var l = firstKept; l < anchor; l++)
                grown += _nextSizes[l - nextFirst] - _sizes[l - _window.First];
        }

        (_sizes, _nextSizes) = (_nextSizes, _sizes);
        (_cells, _nextCells) = (_nextCells, _cells);
        _window.First = nextFirst;
        _window.StartU = u + startMoved;
        foreach (var left in byKey)
            _loose.Add(left.Value);
        byKey.Clear();
        View.RowKeys.Return(byKey);

        if (!settles)
            return;
        var slide = _window.First == 0 || (holds && _window.StartU <= 0d) ? SlideToEstimate(g) : 0d;
        ShiftOffset(grown + slide);
    }

    void Collect(Dictionary<UiKey, Node> byKey, Node row)
    {
        if (byKey.TryAdd(row.Site.Key, row))
            return;
        Retire(row);
        if (_window.ReportedDuplicate)
            return;
        _window.ReportedDuplicate = true;
        UserCode.Fault(Faults.DuplicateKey(row.Site.Key, _file, _line));
    }

    float RealizeLine(ref Geometry g, Dictionary<UiKey, Node> byKey, int line, bool append)
    {
        var size = 0f;
        var columns = g.Columns;
        for (var c = 0; c < columns; c++)
        {
            var index = line * columns + c;
            Node? row = null;
            if (index < g.Count)
            {
                row = Claim(byKey, index);
                size = MathF.Max(size, MeasureRow(ref g, row));
            }
            if (append)
                _nextCells.Add(row);
            else
                _nextCells.Insert(c, row);
        }
        if (_props.FixedRowHeight)
            size = g.Row;
        if (append)
            _nextSizes.Add(size);
        else
            _nextSizes.Insert(0, size);
        return size;
    }

    Node Claim(Dictionary<UiKey, Node> byKey, int index)
    {
        var item = _props.Items.ItemAt(index);
        var key = _props.ItemKey.Read(item);
        byKey.Remove(key, out var row);
        return Show(index, item, key, row);
    }

    Node Show(int index, TItem item, UiKey key, Node? row)
    {
        RowHost<TItem> host;
        if (row is not null)
            host = HostOf(row);
        else if (_spares.Count > 0)
        {
            row = _spares.Pop();
            host = HostOf(row);
            View.ReuseRow(row, key, _owner);
            host.Stale = true;
        }
        else
        {
            host = Pool.Rent<RowHost<TItem>>();
            row = View.MountRow(ListNode, host, _owner, _file, _line, key);
            host.Stale = true;
        }
        host.At = index;
        if (host.Stale || host.Index != index)
            host.Natural = 0f;
        if (host.Stale || host.Dirty || host.Index != index || host.Row != _props.Item)
        {
            host.Item = item;
            host.Index = index;
            host.Row = _props.Item;
            host.Stale = false;
            View.RenderRow(ListNode, row);
        }
        if (FlagRoot(row, host))
            View.RenderRow(ListNode, row);
        return row;
    }

    // A state flip re-renders the row, so it never shows a frame without its states.
    bool FlagRoot(Node row, RowHost<TItem> host)
    {
        var root = host.Root;
        if (!host.FlaggedRoot.Holds(root))
        {
            if (host.FlaggedRoot.Item is { } old)
            {
                old.RowFocusable = false;
                old.SetRowSelected(false);
            }
            host.FlaggedRoot = new Held<Node>(root);
        }
        if (root is null)
            return false;
        root.RowFocusable = true;
        var selected = IsSelected(row.Site.Key);
        if (root.RowSelected == selected)
            return false;
        root.SetRowSelected(selected);
        return true;
    }

    bool IsSelected(UiKey key) =>
        _props.SelectionMode != SelectionMode.None
        && _props.Selection is { } selection
        && Selections.Holds(selection, key);

    Size MeasureNode(
        ref Geometry g,
        Node node,
        out float marginU,
        out float marginV,
        out float natural
    )
    {
        var horizontal = g.Horizontal;
        var m = node.Place.Margin;
        marginU = horizontal ? m.Left + m.Right : m.Top + m.Bottom;
        marginV = horizontal ? m.Top + m.Bottom : m.Left + m.Right;
        var fixedMain = _props.FixedRowHeight ? g.Row : float.NaN;
        var cellV = g.CrossExact ? MathF.Max(0f, g.CellV - marginV) : float.NaN;
        node.PctBasis = horizontal ? new Vector2(fixedMain, cellV) : new Vector2(cellV, fixedMain);
        var mainAvail = _props.FixedRowHeight
            ? Avail.Exact(MathF.Max(0f, fixedMain - marginU))
            : Avail.MaxContent;
        var crossAvail = g.CrossExact
            ? UiView.Stretched(node, horizontal, cellV)
            : Avail.MaxContent;
        var size = View.Measure(node, mainAvail, crossAvail, horizontal);
        natural = 0f;
        if (g.Widest)
        {
            // The widest row sizes the cell, so a percentage of the cell counts as auto here, as in CSS.
            var basis = node.PctBasis;
            node.PctBasis = horizontal
                ? new Vector2(basis.X, float.NaN)
                : new Vector2(float.NaN, basis.Y);
            var across = View.Measure(node, mainAvail, Avail.MaxContent, horizontal);
            natural = (horizontal ? across.Height : across.Width) + marginV;
            node.PctBasis = basis;
            _window.NextWidest = MathF.Max(_window.NextWidest, natural);
        }
        return size;
    }

    float MeasureRow(ref Geometry g, Node row)
    {
        _rowNodes.Clear();
        UiView.CollectChildren(row, ref _rowNodes);
        var main = 0f;
        var widest = 0f;
        for (var i = 0; i < _rowNodes.Count; i++)
        {
            var size = MeasureNode(ref g, _rowNodes[i], out var marginU, out _, out var natural);
            main += (g.Horizontal ? size.Width : size.Height) + marginU;
            widest = MathF.Max(widest, natural);
        }
        NoteNatural(ref g, row, widest);
        return main;
    }

    // A row that came back narrower may have set the widest, so the rows held now set it again.
    void NoteNatural(ref Geometry g, Node row, float natural)
    {
        if (!g.Widest)
            return;
        var host = HostOf(row);
        _window.Narrowed |= natural < host.Natural - UiView.Epsilon;
        host.Natural = natural;
    }

    void ArrangeRows(ref Geometry g, Size viewport)
    {
        var toView = UiView.ContentToView(ListNode);
        var snapped = UiView.ContentSnappedToView(ListNode);
        if (_empty is { } empty)
        {
            _rowNodes.Clear();
            UiView.CollectChildren(empty, ref _rowNodes);
            var border = ListNode.Layout.Border;
            for (var i = 0; i < _rowNodes.Count; i++)
            {
                var node = _rowNodes[i];
                node.PctBasis = new Vector2(viewport.Width, viewport.Height);
                View.Measure(node, Avail.Exact(viewport.Width), Avail.Exact(viewport.Height));
                View.Arrange(
                    node,
                    new Rect(border.Left, border.Top, viewport.Width, viewport.Height),
                    toView,
                    snapped
                );
            }
        }

        var columns = g.Columns;
        var origin = Horizontal ? ListNode.ScrollOrigin.X : ListNode.ScrollOrigin.Y;
        var u = _window.StartU;
        for (var line = 0; line < _sizes.Count; line++)
        {
            var size = _sizes[line];
            var at = (float)(u - origin);
            for (var c = 0; c < columns; c++)
            {
                if (_cells[line * columns + c] is { } row)
                    ArrangeRow(ref g, row, at, c, size, toView, snapped);
            }
            u += size + g.Gap;
        }

        if (_kept is { } kept)
        {
            var at = HostOf(kept).At;
            var keptLine = at / columns;
            var size = MeasureRow(ref g, kept);
            var keptU = Placed(keptLine, g);
            if (keptLine < _window.First)
                keptU = Math.Min(keptU, _window.StartU - size - g.Gap);
            ArrangeRow(ref g, kept, (float)(keptU - origin), at % columns, size, toView, snapped);
        }
    }

    void ArrangeRow(
        ref Geometry g,
        Node row,
        float u,
        int column,
        float lineSize,
        in Matrix3x2 toView,
        in Matrix3x2 snapped
    )
    {
        _rowNodes.Clear();
        UiView.CollectChildren(row, ref _rowNodes);
        var horizontal = g.Horizontal;
        var v = g.PadV + column * (g.CellV + g.Gap);
        var stack = g.PadU + u;
        var single = _rowNodes.Count == 1;
        var widest = 0f;
        for (var i = 0; i < _rowNodes.Count; i++)
        {
            var node = _rowNodes[i];
            var size = MeasureNode(ref g, node, out var marginU, out _, out var natural);
            widest = MathF.Max(widest, natural);
            var m = node.Place.Margin;
            var main = horizontal ? size.Width : size.Height;
            if (single && (horizontal ? node.Layout.Width : node.Layout.Height).IsAuto)
                main = MathF.Max(0f, lineSize - marginU);
            var cross = horizontal ? size.Height : size.Width;
            var rect = horizontal
                ? new Rect(g.BorderU + stack + m.Left, g.BorderV + v + m.Top, main, cross)
                : new Rect(g.BorderV + v + m.Left, g.BorderU + stack + m.Top, cross, main);
            View.Arrange(node, rect, toView, snapped);
            stack += main + marginU;
        }
        NoteNatural(ref g, row, widest);
    }

    bool ScrollToIndex(ref Geometry g)
    {
        var cell = Cell;
        var index = cell.ToIndex;
        if (index < 0 || g.ViewportU <= 0f)
            return false;
        var align = cell.ToIndexAlign;
        var animate = cell.ToIndexAnimate && View.Context.SmoothScrolling;
        cell.ToIndex = -1;
        if (!cell.ToIndexShown)
            index = ShownIndex(index);
        cell.ToIndexShown = false;
        if ((uint)index >= (uint)g.Count)
            return false;
        if (!animate)
            cell.StopMotion();

        var line = index / g.Columns;
        if (!Holds(line, g.Columns) && (_window.HeldLine >= 0 || Spans(line)))
            Realize(ref g);
        var from = MainOffset();
        var shownLine = -1;
        var shownU = 0d;
        if (animate && !Shown(g, from - g.PadU, out shownLine, out shownU))
            shownLine = -1;
        var slid = Reveal(ref g, line, align, out var size);
        if (!animate)
            return true;

        var target = MainOffset();
        from += slid;
        SetMainOffset(from);
        if (shownLine >= 0)
            Realize(ref g, shownLine, shownU + slid);
        else
            Realize(ref g);
        View.MoveTo(cell, WithMain(cell.Current, target), animate: true);
        if (cell.Motion == ScrollMotion.Glide)
        {
            cell.GlideIndex = index;
            cell.GlideAlign =
                align != ScrollAlign.Nearest ? align
                : target > from && size <= g.ViewportU ? ScrollAlign.End
                : ScrollAlign.Start;
        }
        return true;
    }

    // Returns how far the rows slid, which a view kept where it was must move by too.
    double Reveal(ref Geometry g, int line, ScrollAlign align, out float size)
    {
        var slid = 0d;
        double u;
        if (Holds(line, g.Columns))
        {
            u = LineStart(line, g.Gap);
            size = _sizes[line - _window.First];
        }
        else
        {
            var from = MainOffset();
            size = Estimate();
            u = Placed(line, g);
            var to = from + Reach(g, u, size, from, align);
            // With no room above for the lines before it, the rows and the view slide to where the estimate puts them.
            if (to <= 0d && line < _window.First)
            {
                slid = SlideToEstimate(g);
                from += slid;
                u = Placed(line, g);
                to = from + Reach(g, u, size, from, align);
            }
            SetMainOffset(Math.Max(0d, to));
            Realize(ref g, line, u);
            u = LineStart(line, g.Gap);
            size = _sizes[line - _window.First];
        }
        // Realizing holds the first line shown in place, so rows that remeasured at a new width move the target.
        for (var round = 0; round < 3; round++)
        {
            var offset = MainOffset();
            var wanted = Math.Max(0d, offset + Reach(g, u, size, offset, align));
            if (round > 0 && Math.Abs(wanted - offset) <= UiView.Epsilon)
                break;
            SetMainOffset(wanted);
            Realize(ref g);
            if (!Holds(line, g.Columns))
                break;
            u = LineStart(line, g.Gap);
            size = _sizes[line - _window.First];
        }
        return slid;
    }

    void FollowGlide(ref Geometry g)
    {
        var cell = Cell;
        var index = cell.GlideIndex;
        if (index < 0)
            return;
        if ((uint)index >= (uint)g.Count || g.ViewportU <= 0f)
        {
            cell.GlideIndex = -1;
            return;
        }
        var line = index / g.Columns;
        if (cell.Motion == ScrollMotion.None)
        {
            cell.GlideIndex = -1;
            Reveal(ref g, line, cell.GlideAlign, out _);
            return;
        }
        var align = cell.GlideAlign;
        var offset = MainOffset();
        double u;
        float size;
        if (Holds(line, g.Columns))
        {
            u = LineStart(line, g.Gap);
            size = _sizes[line - _window.First];
        }
        else
        {
            u = Placed(line, g);
            size = Estimate();
            if (line < _window.First && offset + Reach(g, u, size, offset, align) <= 0d)
            {
                ShiftOffset(SlideToEstimate(g));
                offset = MainOffset();
                u = Placed(line, g);
            }
        }
        var max = Math.Max(0d, ExtentU(g) - g.ViewportU);
        var to = Math.Clamp(offset + Reach(g, u, size, offset, align), 0d, max);
        if (to != (Horizontal ? cell.GlideTo.X : cell.GlideTo.Y))
            View.Retarget(cell, WithMain(cell.GlideTo, to));
    }

    ScrollOffset WithMain(ScrollOffset offset, double value) =>
        Horizontal ? offset with { X = value } : offset with { Y = value };

    bool Holds(int line, int columns) =>
        Spans(line) && _cells[(line - _window.First) * columns] is not null;

    bool Spans(int line) =>
        _window.First >= 0 && line >= _window.First && line < _window.First + _sizes.Count;

    static float Reach(in Geometry g, double u, float size, double offset, ScrollAlign align)
    {
        var start = (float)(g.PadU + u - offset);
        return UiView.Reach(start, start + size, 0f, g.ViewportU, align);
    }

    void ShowEmpty(Size viewport)
    {
        if (_props.Empty.IsEmpty)
        {
            HideEmpty();
            return;
        }
        if (_empty is null)
        {
            var host = Pool.Rent<SlotHost>();
            _empty = View.MountRow(ListNode, host, _owner, _file, _line, default);
        }
        var slotHost = _empty.HostOf<SlotHost>();
        if (slotHost.Dirty || slotHost.Content != _props.Empty)
        {
            slotHost.Content = _props.Empty;
            View.RenderRow(ListNode, _empty);
        }
    }

    void HideEmpty()
    {
        if (_empty is not { } empty)
            return;
        _empty = null;
        View.Unmount(empty);
    }

    void FocusPending()
    {
        if (!_focus.Pending.IsKeyed)
            return;
        var key = _focus.Pending;
        _focus.Pending = default;
        Node? target = null;
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row && row.Site.Key == key)
            {
                target = row;
                break;
            }
        }
        if (_focus.Handoff)
            target ??= Keep(key);
        if (
            target is null
            || HostOf(target).Root is not { } root
            || (_focus.Handoff && View.FocusInside(target))
        )
            return;
        if (_focus.Handoff)
            View.HandFocus(root, _focus.PendingVisible);
        else
            View.Focus(root, FocusCause.Arrow, _focus.PendingVisible);
    }

    Node? Keep(UiKey key)
    {
        var index = IndexOfKey(key);
        if (index < 0)
            return null;
        Node? row = null;
        for (var i = 0; i < _loose.Count; i++)
        {
            if (_loose[i].Site.Key == key)
            {
                row = _loose[i];
                _loose.RemoveAt(i);
                break;
            }
        }
        return _kept = Show(index, _props.Items.ItemAt(index), key, row);
    }

    void SettleLoose()
    {
        for (var i = 0; i < _loose.Count; i++)
        {
            var row = _loose[i];
            if (_kept is null && View.FocusInside(row))
            {
                var host = HostOf(row);
                if (host.At < 0)
                    host.At = IndexOfKey(row.Site.Key);
                if (host.At >= 0)
                {
                    _kept = row;
                    if (host.Stale || host.Index != host.At)
                    {
                        host.Item = _props.Items.ItemAt(host.At);
                        host.Index = host.At;
                        host.Stale = false;
                        View.RenderRow(ListNode, row);
                    }
                    continue;
                }
            }
            Retire(row);
        }
        _loose.Clear();
    }

    void Retire(Node row)
    {
        var host = HostOf(row);
        host.FlaggedRoot = default;
        host.At = -1;
        View.RetireRow(row);
        _spares.Add(row);
    }

    int IndexOfKey(UiKey key)
    {
        if (!key.IsKeyed)
            return -1;
        var columns = Columns;
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row && row.Site.Key == key)
                return _window.First * columns + i;
        }
        var items = _props.Items;
        var count = items.Count;
        for (var i = 0; i < count; i++)
        {
            if (_props.ItemKey.Read(items.ItemAt(i)) == key)
                return i;
        }
        return -1;
    }

    void Order()
    {
        Node? previous = null;
        var keptBefore =
            _kept is { } kept && HostOf(kept).At / Columns < _window.First ? kept : null;
        if (keptBefore is not null)
            Place(keptBefore, ref previous);
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row)
                Place(row, ref previous);
        }
        if (_kept is { } keptAfter && keptBefore is null)
            Place(keptAfter, ref previous);
        if (_empty is { } empty)
            Place(empty, ref previous);
        for (var i = 0; i < _spares.Count; i++)
            Place(_spares[i], ref previous);
    }

    void Place(Node node, ref Node? previous)
    {
        if (node._prev != previous)
        {
            ListNode.Unlink(node);
            ListNode.InsertAfter(previous, node);
            View.MarkComposite();
        }
        previous = node;
    }

    void Trim(ref Geometry g)
    {
        var realized = _kept is null ? 0 : 1;
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is not null)
                realized++;
        }
        var window = g.Bounded ? g.ViewportU + 2f * g.Cache : float.PositiveInfinity;
        _window.PoolKeeps =
            float.IsFinite(window) && window >= _window.PoolWindow
                ? Math.Max(_window.PoolKeeps, realized)
                : realized;
        _window.PoolWindow = window;
        while (_spares.Count > _window.PoolKeeps)
            View.Unmount(_spares.Pop());
    }

    void TrackSelection()
    {
        _selectionStale = false;
        var scope = Observation.Track(this);
        try
        {
            if (_props.SelectionMode != SelectionMode.None && _props.Selection is { } selection)
                _ = selection.Version;
        }
        finally
        {
            scope.Complete(keepDropped: false);
        }
        Reflag();
    }

    public void OnChanged(object source, int property) => TrackSelection();

    void Reflag()
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row)
                HostOf(row).Root?.SetRowSelected(IsSelected(row.Site.Key));
        }
        if (_kept is { } kept)
            HostOf(kept).Root?.SetRowSelected(IsSelected(kept.Site.Key));
    }

    public void OnItemsChanged(IItemsSource source, in ItemsChange change)
    {
        if (!ReferenceEquals(source, _props.Items) || !ListNode.IsMounted)
            return;
        Follow(change);
        if (
            change.Kind
            is ItemsChangeKind.Remove
                or ItemsChangeKind.Replace
                or ItemsChangeKind.Reset
        )
            _window.Widest = 0f;
        if (change.Kind == ItemsChangeKind.Reset)
            Hold();
        else if (change.Kind == ItemsChangeKind.Replace)
            Replaced(change.OldIndex, change.Count);
        else if (Columns > 1)
        {
            DropRemoved();
            Hold();
        }
        else
        {
            switch (change.Kind)
            {
                case ItemsChangeKind.Add:
                    Inserted(change.NewIndex, change.Count);
                    break;
                case ItemsChangeKind.Remove:
                    Removed(change.OldIndex, change.Count, moving: false);
                    break;
                case ItemsChangeKind.Move:
                    Removed(change.OldIndex, change.Count, moving: true);
                    Inserted(change.NewIndex, change.Count);
                    break;
            }
        }
        View.InvalidateMeasure(ListNode);
    }

    void Follow(in ItemsChange change)
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row)
                FollowRow(row, change);
        }
        for (var i = 0; i < _loose.Count; i++)
            FollowRow(_loose[i], change);
        if (_kept is { } kept)
        {
            FollowRow(kept, change);
            if (HostOf(kept).At < 0 && change.Kind == ItemsChangeKind.Remove)
            {
                _kept = null;
                Retire(kept);
            }
        }
        if (ListNode.Scroller is not { } cell || change.Kind == ItemsChangeKind.Replace)
            return;
        cell.GlideIndex = change.Follow(cell.GlideIndex);
        if (
            change.Kind == ItemsChangeKind.Reset
            || cell.ToIndexShown
            || _props.Items is not IShownIndexes
        )
            cell.ToIndex = change.Follow(cell.ToIndex);
    }

    internal override int ShownIndex(int index) =>
        _props.Items is IShownIndexes shown ? shown.ShownIndex(index) : index;

    static void FollowRow(Node row, in ItemsChange change)
    {
        var host = HostOf(row);
        host.At = change.Kind == ItemsChangeKind.Replace ? host.At : change.Follow(host.At);
        if (change.Kind == ItemsChangeKind.Reset)
            host.Stale = true;
    }

    void Hold()
    {
        if (_window.First >= 0 && _sizes.Count > 0)
        {
            var viewStart = ViewStart;
            _window.HeldLine = LinePast(viewStart, Gap, out _window.HeldU);
        }
        Loosen(stale: false);
    }

    void DropRemoved()
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] is { } row && HostOf(row).At < 0)
            {
                _cells[i] = null;
                Retire(row);
            }
        }
    }

    void Replaced(int index, int count)
    {
        for (var i = 0; i < _loose.Count; i++)
        {
            var at = HostOf(_loose[i]).At;
            if (at >= index && at < index + count)
                ReplaceRow(_loose[i], at);
        }
        var columns = Columns;
        for (var i = 0; i < _cells.Count; i++)
        {
            var at = _window.First * columns + i;
            if (at < index || at >= index + count || _cells[i] is not { } row)
                continue;
            ReplaceRow(row, at);
            _loose.Add(row);
            _cells[i] = null;
        }
        if (_kept is { } kept && HostOf(kept).At >= index && HostOf(kept).At < index + count)
        {
            _kept = null;
            ReplaceRow(kept, HostOf(kept).At);
            _loose.Add(kept);
        }
    }

    void ReplaceRow(Node row, int at)
    {
        HostOf(row).Stale = true;
        if (View.FocusInside(row))
        {
            _focus.Pending = KeyAt(at);
            _focus.Handoff = true;
            _focus.PendingVisible =
                View.Focused is { } focused && (focused._states & InputStates.FocusVisible) != 0;
        }
    }

    void Inserted(int index, int count)
    {
        if (_window.First < 0 || _sizes.Count == 0)
            return;
        var at = index - _window.First;
        if (at >= _sizes.Count)
            return;
        if (at < 0)
        {
            _window.First += count;
            var moved = count * (double)(Estimate() + Gap);
            _window.StartU += moved;
            ShiftOffset(moved);
            return;
        }
        // Taking back the gap after it, a line yet to be built moves none, and the view then moves by all it takes.
        var none = -Gap;
        for (var i = 0; i < count; i++)
        {
            _sizes.Insert(at, none);
            _cells.Insert(at, null);
        }
    }

    void Removed(int index, int count, bool moving)
    {
        if (_window.First < 0 || _sizes.Count == 0)
            return;
        var gap = Gap;
        var startIndex = index - _window.First;
        var endIndex = index + count - _window.First;
        var moved = 0d;
        if (endIndex > 0 && startIndex < _sizes.Count)
        {
            var start = Math.Max(startIndex, 0);
            var end = Math.Min(endIndex, _sizes.Count);
            var viewStart = ViewStart;
            var u = _window.StartU;
            for (var i = 0; i < end; i++)
            {
                u += _sizes[i];
                if (i >= start && u <= viewStart)
                    moved -= _sizes[i] + gap;
                u += gap;
            }
            for (var i = end - 1; i >= start; i--)
            {
                if (_cells[i] is { } row)
                {
                    if (moving)
                        _loose.Add(row);
                    else
                        Retire(row);
                }
                _cells.RemoveAt(i);
                _sizes.RemoveAt(i);
            }
        }
        if (startIndex < 0)
        {
            var before = Math.Min(-startIndex, count);
            _window.First -= before;
            var startU =
                _window.First == 0
                    ? 0d
                    : Math.Max(0d, _window.StartU - before * (double)(Estimate() + gap));
            moved += startU - _window.StartU;
            _window.StartU = startU;
        }
        if (_sizes.Count == 0)
            _window.First = -1;
        ShiftOffset(moved);
    }

    void PointerDown(ref PointerEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;
        if (RowAt(e.ViewPosition, out var pressable, out var inner) is not { } row || inner)
            return;
        if (e.Pointer.Kind != PointerKind.Mouse)
        {
            _tap.Active = true;
            _tap.Pointer = e.Pointer;
            _tap.Key = row.Site.Key;
            _tap.Start = e.ViewPosition;
            return;
        }
        Pick(row.Site.Key, e.Modifiers);
        if (e.ClickCount == 2 && !pressable)
            _props.OnAction.Invoke(row.Site.Key);
    }

    void PointerUp(ref PointerEvent e)
    {
        if (!_tap.Active || e.Pointer != _tap.Pointer)
            return;
        _tap.Active = false;
        if (
            RowAt(e.ViewPosition, out _, out var inner) is { } row
            && !inner
            && row.Site.Key == _tap.Key
            && Vector2.Distance(e.ViewPosition, _tap.Start) <= GestureSlop.Tap
        )
            Pick(row.Site.Key, e.Modifiers);
    }

    void PointerCanceled(ref PointerEvent e)
    {
        if (e.Pointer == _tap.Pointer)
            _tap.Active = false;
    }

    // A pressable inside the row, not its root, owns the press: it neither selects nor activates the row.
    Node? RowAt(Vector2 viewPosition, out bool pressable, out bool inner)
    {
        pressable = inner = false;
        Node? last = null;
        for (var n = View.HitAt(viewPosition); n is not null && n != ListNode; n = n._parent)
        {
            if (n._parent == ListNode)
            {
                if (n.Host is not RowHost<TItem> host || n.SpareRow)
                    return null;
                inner |= pressable && last != host.Root;
                return n;
            }
            if (n.Interaction?.Props.IsPressable != true)
                continue;
            inner |= last is not null;
            pressable = true;
            last = n;
        }
        return null;
    }

    void Pick(UiKey key, ModifierKeys modifiers)
    {
        _focus.Cursor = key;
        switch (_props.SelectionMode)
        {
            case SelectionMode.Single:
                Report(SelectionAction.Replace, key, key);
                _focus.Anchor = key;
                break;
            case SelectionMode.Multiple when (modifiers & ModifierKeys.Control) != 0:
                Report(SelectionAction.Toggle, key, key);
                _focus.Anchor = key;
                break;
            case SelectionMode.Multiple when (modifiers & ModifierKeys.Shift) != 0:
                Report(SelectionAction.Range, key, _focus.Anchor.IsKeyed ? _focus.Anchor : key);
                break;
            case SelectionMode.Multiple:
                Report(SelectionAction.Replace, key, key);
                _focus.Anchor = key;
                break;
        }
    }

    void Report(SelectionAction action, UiKey key, UiKey anchor)
    {
        var selection = _props.Selection;
        if (action == SelectionAction.Replace && selection is not null)
        {
            var same = selection is SelectionSet set
                ? set.Count == 1 && set.Contains(key)
                : _props.SelectionMode == SelectionMode.Single && Selections.Holds(selection, key);
            if (same)
                return;
        }
        _props.OnSelectionChange.Invoke(
            new SelectionChange(action, key, anchor)
            {
                Enabled = _props.ItemDisabled.IsEmpty ? null : this,
            }
        );
    }

    void KeyDown(ref KeyEvent e)
    {
        var items = _props.Items;
        var count = items.Count;
        if (count == 0)
            return;
        var modifiers = e.Modifiers;
        var control = (modifiers & ModifierKeys.Control) != 0;
        var other = (modifiers & (ModifierKeys.Alt | ModifierKeys.Gui)) != 0;
        var current = Current(out var rowFocused);
        var columns = Columns;
        var horizontal = Horizontal;
        int target;
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.Left or Key.Right:
            {
                if (control || other)
                    return;
                var key = e.Key;
                var forward = key == (horizontal ? Key.Right : Key.Down);
                var back = key == (horizontal ? Key.Left : Key.Up);
                if (forward || back)
                {
                    if (current < 0)
                        target = Navigable(0, 1, count);
                    else
                    {
                        var to = current + (forward ? columns : -columns);
                        if (forward && to >= count && current / columns < (count - 1) / columns)
                            to = count - 1;
                        target = Navigable(to, forward ? columns : -columns, count);
                    }
                }
                else if (columns > 1)
                {
                    var step = key == (horizontal ? Key.Down : Key.Right) ? 1 : -1;
                    target =
                        current < 0
                            ? Navigable(0, 1, count)
                            : Navigable(current + step, step, count);
                }
                else
                    return;
                if (target < 0 || target == current)
                    return;
                break;
            }
            case Key.Home when !other:
                target = Navigable(0, 1, count);
                break;
            case Key.End when !other:
                target = Navigable(count - 1, -1, count);
                break;
            case Key.PageDown or Key.PageUp when !control && !other:
            {
                var down = e.Key == Key.PageDown;
                var paged = Page(current, down, count);
                target = Navigable(paged, down ? 1 : -1, count);
                if (target < 0)
                    target = Navigable(paged, down ? -1 : 1, count);
                break;
            }
            case Key.Space when !control && !other:
                if ((target = TypedSpace(current)) >= 0)
                    break;
                if (
                    _props.SelectionMode != SelectionMode.Multiple
                    || current < 0
                    || FocusedPressablePresses(byKeyboardEnter: false)
                )
                    return;
                var toggled = KeyAt(current);
                Report(SelectionAction.Toggle, toggled, toggled);
                _focus.Anchor = toggled;
                e.Take();
                return;
            case Key.Enter when !control && !other:
                if (
                    current < 0
                    || _props.OnAction.IsEmpty
                    || FocusedPressablePresses(byKeyboardEnter: !e.FromGamepad)
                )
                    return;
                _props.OnAction.Invoke(KeyAt(current));
                e.Take();
                return;
            case Key.A when control && !other && _props.SelectionMode == SelectionMode.Multiple:
                Report(SelectionAction.All, default, default);
                e.Take();
                return;
            default:
                if (control || other || (target = Typeahead(e.Key, current)) < 0)
                    return;
                break;
        }
        if (target < 0)
            return;
        MoveTo(target, rowFocused);
        e.Take();
    }

    bool FocusedPressablePresses(bool byKeyboardEnter) =>
        View.Focused is { Interaction: { } interaction } focused
        && !focused.RowFocusable
        && (byKeyboardEnter ? interaction.Props.EnterPresses : interaction.Props.SpacePresses);

    int Current(out bool rowFocused)
    {
        rowFocused = false;
        for (var n = View.Focused; n is not null && n != ListNode; n = n._parent)
        {
            if (n._parent == ListNode && n.Host is RowHost<TItem> host && !n.SpareRow)
            {
                rowFocused = true;
                return host.At;
            }
        }
        return IndexOfKey(_focus.Cursor);
    }

    int Navigable(int index, int step, int count)
    {
        for (; index >= 0 && index < count; index += step)
        {
            if (Navigable(index))
                return index;
        }
        return -1;
    }

    bool Navigable(int index) =>
        (_props.ItemDisabled.IsEmpty || Enabled(_props.Items.ItemAt(index))) && Reachable(index);

    bool INavigableRows<TItem>.Navigable(TItem item, int index) =>
        Enabled(item) && Reachable(index);

    public bool Enabled(TItem item) => !_props.ItemDisabled.Disables(item);

    bool Reachable(int index) =>
        RealizedRoot(index) is not { } root
        || ((root._states & InputStates.Disabled) == 0 && UiView.Shown(root, ListNode));

    Node? RealizedRoot(int index)
    {
        var cell = index - _window.First * Columns;
        return _window.First >= 0 && cell >= 0 && cell < _cells.Count && _cells[cell] is { } row
            ? HostOf(row).Root
            : null;
    }

    int Page(int current, bool down, int count)
    {
        if (_window.First < 0 || _sizes.Count == 0)
            return down ? count - 1 : 0;
        var columns = Columns;
        var gap = Gap;
        var viewport = Horizontal ? Cell.ViewportSize.Width : Cell.ViewportSize.Height;
        var viewStart = ViewStart;
        var viewEnd = viewStart + viewport;
        var whole = -1;
        var u = _window.StartU;
        for (var line = 0; line < _sizes.Count; line++)
        {
            var end = u + _sizes[line];
            var inView = u >= viewStart - 0.5f && end <= viewEnd + 0.5f;
            if (inView && (down || whole < 0))
                whole = _window.First + line;
            u = end + gap;
        }
        if (whole < 0)
            whole = LinePast(viewStart, gap, out _);
        var currentLine = current < 0 ? -1 : current / columns;
        var column = current < 0 ? 0 : current % columns;
        var targetLine = whole;
        if (
            currentLine == whole
            || (down ? currentLine > whole : currentLine < whole && currentLine >= 0)
        )
        {
            var stride = Estimate() + gap;
            var lines = stride > 0f ? Math.Max(1, (int)(viewport / stride)) : 1;
            targetLine = currentLine + (down ? lines : -lines);
        }
        var lastLine = (count - 1) / columns;
        targetLine = Math.Clamp(targetLine, 0, lastLine);
        return Math.Min(count - 1, targetLine * columns + column);
    }

    int Typeahead(Key key, int current) =>
        !_props.Typeahead.IsEmpty && _typeahead.Type(key, View.Context.Now)
            ? _typeahead.Find(_props.Items, _props.Typeahead, current, this)
            : -1;

    int TypedSpace(int current) =>
        !_props.Typeahead.IsEmpty && !FocusedPressablePresses(byKeyboardEnter: false)
            ? _typeahead.Space(_props.Items, _props.Typeahead, current, this, View.Context.Now)
            : -1;

    void MoveTo(int target, bool rowFocused)
    {
        var key = KeyAt(target);
        _focus.Cursor = key;
        if (_props.SelectionMode == SelectionMode.Single)
        {
            Report(SelectionAction.Replace, key, key);
            _focus.Anchor = key;
            if (target >= _props.Items.Count || KeyAt(target) != key)
                target = IndexOfKey(key);
            if (target < 0)
                return;
        }
        Cell.ScrollToShown(target);
        if (!rowFocused)
            return;
        if (RealizedRoot(target) is { } root && root.IsMounted)
        {
            _focus.Pending = default;
            View.Focus(root, FocusCause.Arrow, visible: true);
        }
        else
        {
            _focus.Pending = key;
            _focus.Handoff = false;
            _focus.PendingVisible = true;
        }
    }

    internal override void UnmountRows()
    {
        while (ListNode._first is { } row)
            View.Unmount(row);
    }

    public override void Retired(UiView view)
    {
        _focus = default;
        _tap = default;
        _typeahead = default;
    }

    public override void Release(UiView view)
    {
        _listening?.RemoveListener(this);
        _listening = null;
        _dependencies.Clear();
        _props = default;
        _selectionStale = true;
        _sizes.Release();
        _cells.Release();
        _nextSizes.Release();
        _nextCells.Release();
        _loose.Release();
        _spares.Release();
        _rowNodes.Release();
        _kept = _empty = null;
        _window = new();
        _focus = default;
        _tap = default;
        _typeahead = default;
        _owner = null;
        _view = null;
        _node = null;
        Pool<ListPayload<TItem>>.Return(this);
    }

    struct WindowState()
    {
        public int First = -1;
        public int Columns = 1;
        public float Row = float.NaN;
        public double StartU;
        public float Estimate = FirstEstimate;
        public float Widest;
        public float NextWidest;
        public bool Narrowed;
        public bool ReportedUnbounded;
        public bool ReportedDuplicate;
        public bool MeasuredUnbounded;
        public int PoolKeeps;
        public float PoolWindow;
        public int HeldLine = -1;
        public double HeldU;
    }

    struct FocusState
    {
        public UiKey Pending;
        public bool PendingVisible;
        public bool Handoff;
        public UiKey Cursor;
        public UiKey Anchor;
    }

    struct TapState
    {
        public bool Active;
        public Pointer Pointer;
        public UiKey Key;
        public Vector2 Start;
    }

    struct Geometry
    {
        public bool Horizontal;
        public bool Bounded;
        public bool CrossExact;
        public bool Widest;
        public int Columns;
        public int Count;
        public int Lines;
        public float Gap;
        public float BorderU;
        public float BorderV;
        public float PadU;
        public float PadEndU;
        public float PadV;
        public float ViewportU;
        public float ViewportV;
        public float CellV;
        public float Row;
        public float Cache;
    }
}

[FramePath]
internal sealed class RowHost<TItem> : ComponentHost
{
    internal Slot<TItem> Row;
    internal TItem? Item;
    internal int Index = -1;
    internal int At = -1;
    internal bool Stale;
    internal float Natural;
    internal Held<Node> FlaggedRoot;

    internal override Type ComponentType => typeof(VirtualListRow);

    internal override int TypeId => ComponentType<VirtualListRow>.Id;

    [MemberNotNullWhen(true, nameof(Item))]
    bool Bound => Index >= 0;

    internal override void Invoke(Ui ui)
    {
        if (Bound)
            Row.Render(ui, Item, Index);
    }

    internal override bool DescribeProps(IPropsVisitor visitor) => false;

    internal override void Release()
    {
        base.Release();
        Row = default;
        Item = default;
        Index = At = -1;
        Stale = false;
        Natural = 0f;
        FlaggedRoot = default;
        Pool<RowHost<TItem>>.Return(this);
    }
}

[FramePath]
internal sealed class SlotHost : ComponentHost
{
    internal Slot Content;

    internal override Type ComponentType => typeof(SlotHost);

    internal override int TypeId => ComponentType<SlotHost>.Id;

    internal override void Invoke(Ui ui) => Content.Render(ui);

    internal override bool DescribeProps(IPropsVisitor visitor) => false;

    internal override void Release()
    {
        base.Release();
        Content = default;
        Pool<SlotHost>.Return(this);
    }
}
