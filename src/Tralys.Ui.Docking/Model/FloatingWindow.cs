using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Docking;

/// <summary>A floating group of tabs' place: in the dock's own layer, or in a window of its own once torn out. Its
/// bounds report their reads, so a component that read them renders again as they change.</summary>
public sealed class FloatingWindow : IObservable
{
    const float MinWidth = 120f;
    const float MinHeight = 80f;

    private ObserverSet _observers;

    ref ObserverSet IObservable.Observers => ref _observers;

    /// <summary>The tabs the window holds; none once it has closed.</summary>
    public DockTabs? Tabs => Manager?.Layout.TabsOf(this);

    /// <summary>The tab the window shows, which titles it; none once it has closed.</summary>
    public DockElement? ActiveTab =>
        Manager is { } manager && Tabs is { } tabs ? manager.ActiveTabOf(tabs) : null;

    private float _x;
    private float _y;
    private float _width;
    private float _height;

    public float X
    {
        get
        {
            Observation.Read(this, 0);
            return _x;
        }
        set => SetBoundsValue(ref _x, value);
    }

    public float Y
    {
        get
        {
            Observation.Read(this, 0);
            return _y;
        }
        set => SetBoundsValue(ref _y, value);
    }

    public float Width
    {
        get
        {
            Observation.Read(this, 0);
            return _width;
        }
        set => SetBoundsValue(ref _width, value);
    }

    public float Height
    {
        get
        {
            Observation.Read(this, 0);
            return _height;
        }
        set => SetBoundsValue(ref _height, value);
    }

    internal Rect CurrentBounds => new(_x, _y, _width, _height);

    /// <summary>The dock's extent once it has laid out, which a drag or a resize keeps the window inside.</summary>
    public float BoundsWidth { get; private set; }

    /// <inheritdoc cref="BoundsWidth"/>
    public float BoundsHeight { get; private set; }

    public float ClampWidth(float width) => MathF.Max(width, MinWidth);

    public float ClampHeight(float height) => MathF.Max(height, MinHeight);

    internal DockManager? Manager { get; set; }

    public event EventHandler? BoundsChanged;

    internal FloatingWindow(float x, float y, float width, float height)
    {
        _x = x;
        _y = y;
        _width = width;
        _height = height;
    }

    [FramePath]
    internal void KeepWithin(float width, float height)
    {
        BoundsWidth = width;
        BoundsHeight = height;
        X = ClampOrigin(_x, ClampWidth(_width), width);
        Y = ClampOrigin(_y, ClampHeight(_height), height);
    }

    static float ClampOrigin(float origin, float extent, float bound) =>
        bound <= 0f ? origin : Math.Clamp(origin, 0f, MathF.Max(0f, bound - extent));

    private void SetBoundsValue(ref float field, float value)
    {
        if (field == value)
            return;

        field = value;
        var held = default(HeldFault);
        try
        {
            _observers.Notify(this, 0);
        }
        catch (Exception fault)
        {
            held.Hold(fault);
        }
        UserCode.Raise(
            ref held,
            BoundsChanged,
            this,
            EventArgs.Empty,
            static (handler, sender, args) => handler(sender, args)
        );
        held.Rethrow();
    }

    /// <inheritdoc cref="DockManager.CloseWindow"/>
    public void RequestClose() => Manager?.CloseWindow(this);

    public override string ToString() => $"FloatingWindow: ({X}, {Y}) {Width}x{Height}";
}
