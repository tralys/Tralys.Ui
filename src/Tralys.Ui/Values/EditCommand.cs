namespace Tralys.Ui;

/// <summary>An edit a focused text field performs, through its key gestures or <c>ui.Command</c>.</summary>
public enum EditCommand : byte
{
    Cut,
    Copy,
    Paste,
    Undo,
    Redo,
    SelectAll,
    Delete,
}

[FramePath]
internal static class EditCommands
{
    public static Chord Gesture(EditCommand command) =>
        command switch
        {
            EditCommand.Cut => Chord.Of(Key.X, ModifierKeys.Control),
            EditCommand.Copy => Chord.Of(Key.C, ModifierKeys.Control),
            EditCommand.Paste => Chord.Of(Key.V, ModifierKeys.Control),
            EditCommand.Undo => Chord.Of(Key.Z, ModifierKeys.Control),
            EditCommand.Redo => Chord.Of(Key.Y, ModifierKeys.Control),
            EditCommand.SelectAll => Chord.Of(Key.A, ModifierKeys.Control),
            _ => Chord.Of(Key.Delete, ModifierKeys.None),
        };

    public static bool Of(Key key, ModifierKeys modifiers, out EditCommand command)
    {
        for (command = EditCommand.Cut; command < EditCommand.Delete; command++)
        {
            var gesture = Gesture(command);
            if (gesture.Key == key && gesture.Modifiers == modifiers)
                return true;
        }
        return false;
    }
}
