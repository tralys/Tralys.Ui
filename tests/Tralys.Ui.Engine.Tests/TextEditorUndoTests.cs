using System.Globalization;

namespace Tralys.Ui.Engine.Tests;

public sealed class TextEditorUndoTests
{
    [Test]
    public async Task AHistoryPastItsCap_StillUndoesItsRecentStepsToTheTextsTheyReplaced()
    {
        var editor = new TextEditor();
        for (var i = 0; i < 120; i++)
        {
            editor.SelectAll();
            editor.Insert(i.ToString(CultureInfo.InvariantCulture));
        }

        for (var i = 0; i < 50; i++)
            editor.Undo();
        var undone = editor.Text.ToString();
        editor.Release();

        await Assert.That(undone).IsEqualTo("69");
    }
}
