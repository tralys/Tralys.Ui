using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

sealed class ThrowingObserver : IChangeObserver
{
    Dependencies _dependencies;

    public ref Dependencies Dependencies => ref _dependencies;

    public void OnChanged(object source, int property) =>
        throw new InvalidOperationException("The observer failed.");
}
