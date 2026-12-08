using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal static class Traces
{
    public static List<DrawCommand> Drawn(this UiDriver driver, string name, string within = "")
    {
        var drawn = new List<DrawCommand>();
        foreach (var command in driver.Draw().Commands)
        {
            if (command.Name == name && command.Path.Contains(within, StringComparison.Ordinal))
                drawn.Add(command);
        }
        return drawn;
    }

    public static string After(this DrawCommand command, string word)
    {
        var operands = command.Operands.Split(' ');
        var at = Array.IndexOf(operands, word);
        if (at < 0 || at == operands.Length - 1)
            throw new InvalidOperationException($"'{command}' has nothing after '{word}'.");
        return operands[at + 1];
    }
}
