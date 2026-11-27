using System.ComponentModel;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Docking;

/// <summary>A panel of a <see cref="DockManager"/>: a tab in one of its groups while docked or floating, else hidden.
/// The manager alone moves it, through <see cref="DockManager.Show"/>, <see cref="DockManager.Hide"/>,
/// <see cref="DockManager.Activate"/> and its other operations. It raises
/// <see cref="ObservableObject.PropertyChanged"/> with cached args, so following an element allocates nothing per
/// change, once the operation that changed it is whole, so a move between groups never reports it
/// <see cref="DockState.Hidden"/> on the way. <see cref="Title"/>, <see cref="State"/>, <see cref="IsDirty"/>,
/// <see cref="CanClose"/> and <see cref="Content"/> also report their reads, so a component that read one renders again
/// as it changes.</summary>
public sealed partial class DockElement : ObservableObject
{
    // The generated properties take bits 0 to 2.
    const int StateBit = 3;
    const int ContentBit = 4;

    internal static readonly PropertyChangedEventArgs StateArgs = PropertyChangedArgs.For(
        nameof(State)
    );
    internal static readonly PropertyChangedEventArgs PositionArgs = PropertyChangedArgs.For(
        nameof(Position)
    );
    private static readonly PropertyChangedEventArgs ContentArgs = PropertyChangedArgs.For(
        nameof(Content)
    );
    private static readonly PropertyChangedEventArgs ManagerArgs = PropertyChangedArgs.For(
        nameof(Manager)
    );

    private DockState _state = DockState.Hidden;
    private DockPosition _position = DockPosition.None;
    private DockManager? _manager;
    private ActiveElementChangedEventArgs? _activated;
    private DockClosed? _closed;
    private object? _content;

    public string Id { get; }

    internal ActiveElementChangedEventArgs Activated => _activated ??= new(this);

    internal DockClosed ClosedToken => _closed ??= new(this);

    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>Drives the tab's unsaved-changes dot.</summary>
    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial bool CanClose { get; set; }

    public DockState State
    {
        get
        {
            Observation.Read(this, StateBit);
            return _state;
        }
    }

    internal DockState CurrentState => _state;

    /// <summary>Where the element sits, or last sat while hidden.</summary>
    public DockPosition Position => _position;

    // The manager raises what changed once its operation is whole.
    internal void Place(
        DockState state,
        DockPosition position,
        out bool stateChanged,
        out bool positionChanged
    )
    {
        stateChanged = state != _state;
        positionChanged = position != _position;
        _state = state;
        _position = position;
        if (stateChanged)
            NotifyObservers(StateBit);
    }

    internal DockLifecycle Lifecycle { get; set; }

    public DockType DockType { get; }

    public object? Content
    {
        get
        {
            Observation.Read(this, ContentBit);
            return _content;
        }
        set
        {
            if (!ReferenceEquals(_content, value))
            {
                _content = value;
                NotifyObservers(ContentBit);
                OnPropertyChanged(ContentArgs);
            }
        }
    }

    public DockManager? Manager
    {
        get => _manager;
        internal set
        {
            if (_manager != value)
            {
                _manager = value;
                OnPropertyChanged(ManagerArgs);
            }
        }
    }

    public IDockSource? Source { get; internal set; }

    public DockElement(string id, string title, DockType type = DockType.Tool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
        Title = title;
        CanClose = true;
        DockType = type;
    }

    public DockElement(string title, DockType type = DockType.Tool)
        : this(Guid.NewGuid().ToString("N"), title, type) { }

    internal void RaisePropertyChanged(PropertyChangedEventArgs args) => OnPropertyChanged(args);

    // None and Floating have no root group to dock into.
    internal DockPosition ResolveShowPosition(DockPosition lastSat)
    {
        if (lastSat.IsRootRegion())
            return lastSat;
        if (Source?.DefaultPosition is { } preferred && preferred.IsRootRegion())
            return preferred;
        return DockType == DockType.Document ? DockPosition.Center : DockPosition.Right;
    }

    public override string ToString() => $"DockElement[{Id}]: {Title} ({DockType}, {State})";
}
