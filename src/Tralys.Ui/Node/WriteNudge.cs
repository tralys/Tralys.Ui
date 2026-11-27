namespace Tralys.Ui;

/// <summary>Changes a record a node writes before the write takes it, so a test can set one field to a second value
/// on an update and on a fresh mount and compare what each lays out and draws. Only tests set one.</summary>
internal abstract class WriteNudge
{
    [ThreadStatic]
    static WriteNudge? t_current;

    internal static WriteNudge? Current
    {
        get => t_current;
        set => t_current = value;
    }

    internal abstract void Nudge<T>(Node node, ref T record)
        where T : struct;
}
