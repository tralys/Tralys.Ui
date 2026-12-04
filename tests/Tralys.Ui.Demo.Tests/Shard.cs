using Tralys.Ui.Gallery;

namespace Tralys.Ui.Demo.Tests;

static class Shard
{
    public const string Category = "Sweep";

    const string Variable = "TRALYS_SHARD";

    public static IEnumerable<Story> Stories()
    {
        var (first, count) = Parse(Environment.GetEnvironmentVariable(Variable));
        var stories = StoryRegistry.All;
        for (var i = first; i < stories.Count; i += count)
            yield return stories[i];
    }

    static (int First, int Count) Parse(string? shard)
    {
        if (string.IsNullOrEmpty(shard))
            return (0, 1);

        var slash = shard.IndexOf('/', StringComparison.Ordinal);
        if (
            slash > 0
            && int.TryParse(shard.AsSpan(0, slash), out var index)
            && int.TryParse(shard.AsSpan(slash + 1), out var count)
            && index >= 1
            && index <= count
        )
            return (index - 1, count);

        throw new InvalidOperationException($"{Variable} is '{shard}', not i/n with 1 <= i <= n.");
    }
}
