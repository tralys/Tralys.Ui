namespace Tralys.Ui.Mvvm;

internal delegate void ListShapeChanged(ListChangeKind kind, int oldIndex, int newIndex, int count);

internal interface IMirroredList
{
    IDisposable Mirror(ListShapeChanged handler);
}
