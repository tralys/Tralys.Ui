namespace Tralys.Ui.Components;

public readonly record struct ToasterProps
{
    /// <summary>Where the toasts stack in the view, 16 in from its edges: the side they keep to and where along it;
    /// <see cref="PlacementMode.Top"/>, the top centre, by default. <see cref="PlacementMode.Pointer"/> and
    /// <see cref="PlacementMode.Absolute"/> place nothing and fault its render.</summary>
    public PlacementMode? Placement { get; init; }

    /// <summary>Seconds a toast shows when it gives no duration of its own: 4 by default, and more than 0.</summary>
    public float? Duration { get; init; }
}

/// <summary>Shows the <see cref="Toast"/>s it holds, oldest first, 8 apart in a stack as wide as the widest, above the
/// view's other layers and never in the pointer's way, and times them: each reports its
/// <see cref="ToastProps.OnDismiss"/> once it has shown for its duration less its leaving fade, counted on the
/// context's clock from the update it first shows in. The caller removes the toast then, and it fades out as it
/// leaves.</summary>
[Children]
public sealed class Toaster : Component<ToasterProps>
{
    internal static readonly ContextKey<ToasterContext> Context = new("Toaster", default);

    const float DefaultDuration = 4f;
    const float Edge = 16f;
    const float Gap = 8f;

    protected override void Render(Ui ui, in ToasterProps p)
    {
        if (p.Duration is { } duration && !(duration > 0f && float.IsFinite(duration)))
            throw Refused(duration);
        var placement = p.Placement ?? PlacementMode.Top;
        var timer = ui.Model<ToastTimer>();
        timer.Data.Host = ui.Self(p);
        ui.Provide(Context, new ToasterContext(timer, p.Duration ?? DefaultDuration));
        using (
            ui.Layer(
                hit: LayerHit.PassThrough,
                tier: LayerTier.Toast,
                direction: Direction.Column,
                align: Across(placement),
                justify: Along(placement),
                padding: Edge
            )
        )
        using (ui.Box(direction: Direction.Column, gap: Gap))
            ui.Children();
    }

    static Align Across(PlacementMode placement) =>
        placement switch
        {
            PlacementMode.Top or PlacementMode.Bottom => Align.Center,
            PlacementMode.TopStart
            or PlacementMode.BottomStart
            or PlacementMode.Left
            or PlacementMode.LeftStart
            or PlacementMode.LeftEnd => Align.Start,
            PlacementMode.TopEnd
            or PlacementMode.BottomEnd
            or PlacementMode.Right
            or PlacementMode.RightStart
            or PlacementMode.RightEnd => Align.End,
            _ => throw Unplaced(placement),
        };

    static Justify Along(PlacementMode placement) =>
        placement switch
        {
            PlacementMode.Top
            or PlacementMode.TopStart
            or PlacementMode.TopEnd
            or PlacementMode.LeftStart
            or PlacementMode.RightStart => Justify.Start,
            PlacementMode.Left or PlacementMode.Right => Justify.Center,
            _ => Justify.End,
        };

    static ArgumentOutOfRangeException Refused(float duration) =>
        new(
            nameof(ToasterProps.Duration),
            duration,
            "A toaster's duration is more than 0 seconds."
        );

    static ArgumentOutOfRangeException Unplaced(PlacementMode placement) =>
        new(nameof(ToasterProps.Placement), placement, "A toaster keeps to a side of the view.");
}

internal readonly record struct ToasterContext(ToastTimer? Timer, float Duration);

/// <summary>The toasts a <see cref="Toaster"/> times, each from the update it first shows in, on one dispatcher tick
/// posted for when the first still to report is due.</summary>
[FramePath]
internal sealed class ToastTimer : UiModel<ToastTimer.Values>
{
    SharedList<Held<ToastEntry>> _entries;

    Callback Tick => Callback.Of(this, static t => t.OnTick());

    internal void Join(ToastEntry entry) => _entries.Add(new Held<ToastEntry>(entry));

    internal void Leave(ToastEntry entry)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Is(entry))
            {
                _entries.RemoveAt(i);
                return;
            }
        }
    }

    internal void Schedule(UiView view, TimeSpan at) => Data.Tick.Post(view.Context, at, Tick);

    void OnTick()
    {
        ref var d = ref Data;
        if (d.Host.View is not { } view || !d.Tick.Take(view.Context))
            return;
        var now = view.Context.Now;
        var next = TimeSpan.MaxValue;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Item is not { } entry || entry.Report(now) is not { } due)
                continue;
            if (due < next)
                next = due;
        }
        if (next != TimeSpan.MaxValue)
            Schedule(view, next);
    }

    protected override void Reset() => _entries.Release();

    internal struct Values
    {
        public Host<ToasterProps> Host;
        public DueTick Tick;
    }
}

[FramePath]
internal sealed class ToastEntry : UiModel<ToastEntry.Values>
{
    internal void Bind(ToastTimer timer, Host<ToastProps> host, float life, bool leaving)
    {
        ref var d = ref Data;
        if (d.Timer is null)
        {
            d.Timer = timer;
            timer.Join(this);
        }
        d.Host = host;
        d.Life = life;
        d.Leaving = leaving;
    }

    internal void Show(UiView view)
    {
        ref var d = ref Data;
        var shown = d.Shown ??= view.Context.Now;
        d.Timer?.Schedule(view, shown + TimeSpan.FromSeconds(d.Life - Toast.LeaveSeconds));
    }

    internal TimeSpan? Report(TimeSpan now)
    {
        ref var d = ref Data;
        if (d.Reported || d.Leaving || d.Shown is not { } shown)
            return null;
        var life = d.Life - Toast.LeaveSeconds;
        if ((now - shown).TotalSeconds < life)
            return shown + TimeSpan.FromSeconds(life);
        d.Reported = true;
        d.Host.Props.OnDismiss.Invoke();
        return null;
    }

    protected override void Reset() => Data.Timer?.Leave(this);

    internal struct Values
    {
        public ToastTimer? Timer;
        public Host<ToastProps> Host;
        public float Life;
        public bool Leaving;
        public bool Reported;
        public TimeSpan? Shown;
    }
}
