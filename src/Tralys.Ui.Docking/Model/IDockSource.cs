namespace Tralys.Ui.Docking;

/// <summary>What registers a panel with a <see cref="DockManager"/>: the view model behind it.</summary>
public interface IDockSource
{
    [Trusted]
    string ContentId { get; }

    /// <summary>Copied onto the element at registration; a <see cref="DockSource"/> keeps it in step after.</summary>
    [Trusted]
    string Title { get; }

    /// <summary>The element's <see cref="DockElement.Content"/>, which a <see cref="Dock"/>'s content slot draws.</summary>
    [Trusted]
    object Content { get; }

    /// <summary>Where the element docks when it is shown with no remembered position.</summary>
    [UserCode]
    DockPosition DefaultPosition { get; }

    /// <summary>Copied onto the element at registration, so its tab shows the unsaved-changes dot; a
    /// <see cref="DockSource"/> keeps it in step after.</summary>
    [Trusted]
    bool IsDirty { get; }

    /// <summary>Called once when the element closes: a user close the dock carried out, or an unregister of an element
    /// still open. Only the manager holds a <see cref="DockClosed"/> to call it with.</summary>
    [UserCode]
    void OnClosed(DockClosed closed);

    /// <summary>Called when a closed element is shown again, by whichever path docks or floats it, so a source that
    /// tears down in <see cref="OnClosed"/> rebuilds here.</summary>
    [UserCode]
    void OnReopened() { }
}
