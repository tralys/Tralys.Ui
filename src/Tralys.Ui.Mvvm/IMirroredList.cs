namespace Tralys.Ui.Mvvm;

internal interface IShapeMirror
{
    void Reshaped(ListChangeKind kind, int oldIndex, int newIndex, int count);
}

internal interface IMirroredList
{
    IDisposable Mirror(IShapeMirror mirror);
}
