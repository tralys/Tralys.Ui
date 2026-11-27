namespace Tralys.Ui.Mvvm;

/// <summary>Says an <see cref="ObservableObject"/> reports the reads and changes of <paramref name="count"/> observable
/// properties by hand, through <see cref="Observation.Read"/> and <see cref="ObservableObject.NotifyObservers"/>, with
/// the indices that follow those of the types it derives from. The <see cref="ObservablePropertyAttribute"/>
/// properties of it and of every type deriving from it are numbered after them, so none shares a reader with
/// one.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ObservedByHandAttribute(int count) : Attribute
{
    public int Count { get; } = count;
}
