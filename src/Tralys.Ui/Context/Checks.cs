namespace Tralys.Ui;

[Flags]
internal enum Checks
{
    None = 0,
    Frames = 1,
    Memos = 2,
    Integrity = 4,
    All = Frames | Memos | Integrity,
}
