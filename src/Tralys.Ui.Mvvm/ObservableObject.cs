using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tralys.Ui.Mvvm;

/// <summary>A view model base whose change notifications allocate nothing once warm: each raise passes a cached
/// <see cref="PropertyChangedEventArgs"/>. Its <see cref="ObservablePropertyAttribute"/> properties report their reads
/// to <see cref="Observation"/>, and tell the observers that read them of each change.</summary>
public abstract class ObservableObject : INotifyPropertyChanged, IObservable
{
    ObserverSet _observers;

    public event PropertyChangedEventHandler? PropertyChanged;

    ref ObserverSet IObservable.Observers => ref _observers;

    /// <summary>Tells the observers that read observable property <paramref name="property"/> that it changed.</summary>
    protected void NotifyObservers(int property) => _observers.Notify(this, property);

    /// <summary>Stores <paramref name="value"/> in <paramref name="field"/> and raises <paramref name="args"/> when
    /// it differs from what the field held.</summary>
    /// <returns>Whether the value changed.</returns>
    protected bool SetProperty<T>(ref T field, T value, PropertyChangedEventArgs args)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(args);
        return true;
    }

    /// <summary>As <see cref="SetProperty{T}(ref T, T, PropertyChangedEventArgs)"/>, raising the cached args of
    /// <paramref name="propertyName"/>.</summary>
    protected bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string propertyName = ""
    ) => SetProperty(ref field, value, PropertyChangedArgs.For(propertyName));

    /// <summary>As <see cref="SetProperty{T}(ref T, T, string)"/>, raising each of <paramref name="dependents"/> too
    /// when the value changed, for properties derived from this one. Each is raised though one before it throws, and
    /// the first throw no fault sink claims is thrown once all are.</summary>
    protected bool SetProperty<T>(
        ref T field,
        T value,
        ReadOnlySpan<string> dependents,
        [CallerMemberName] string propertyName = ""
    )
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        var held = default(HeldFault);
        Raise(ref held, PropertyChangedArgs.For(propertyName));
        foreach (var dependent in dependents)
            Raise(ref held, PropertyChangedArgs.For(dependent));
        held.Rethrow();
        return true;
    }

    protected void OnPropertyChanged(PropertyChangedEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        UserCode.Raise(PropertyChanged, this, args);
    }

    protected void OnPropertyChanged([CallerMemberName] string propertyName = "") =>
        OnPropertyChanged(PropertyChangedArgs.For(propertyName));

    /// <summary>Tells the observers that read observable property <paramref name="property"/> that it changed, then
    /// raises <paramref name="args"/> and each of <paramref name="dependents"/>. Each is told though one before it
    /// throws, and the first throw no fault sink claims is thrown once all are.</summary>
    protected void OnPropertyChanged(
        int property,
        PropertyChangedEventArgs args,
        ReadOnlySpan<PropertyChangedEventArgs> dependents = default
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        var held = default(HeldFault);
        _observers.Notify(this, property, ref held);
        Raise(ref held, args);
        foreach (var dependent in dependents)
            Raise(ref held, dependent);
        held.Rethrow();
    }

    void Raise(ref HeldFault held, PropertyChangedEventArgs args) =>
        UserCode.Raise(
            ref held,
            PropertyChanged,
            this,
            args,
            static (handler, sender, a) => handler(sender, a)
        );
}

/// <summary>One <see cref="PropertyChangedEventArgs"/> per property name, made the first time the name is asked for and
/// shared from then on.</summary>
public static class PropertyChangedArgs
{
    static readonly ConcurrentDictionary<string, PropertyChangedEventArgs> Cache = new(
        StringComparer.Ordinal
    );

    public static PropertyChangedEventArgs For(string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);
        return Cache.GetOrAdd(propertyName, static name => new PropertyChangedEventArgs(name));
    }
}
