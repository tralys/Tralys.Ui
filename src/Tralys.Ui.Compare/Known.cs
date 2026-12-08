using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tralys.Ui.Compare;

internal sealed record KnownEntry(
    string Route,
    string Class,
    string Element,
    string Aspect,
    string Fingerprint,
    string Reason,
    string? Arm = null
);

internal sealed record KnownFile(List<KnownEntry> Entries);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true
)]
[JsonSerializable(typeof(KnownFile))]
internal sealed partial class KnownJson : JsonSerializerContext;

internal enum FindingState
{
    Open,
    Accepted,
    Reopened,
}

/// <summary>Accepted differences: an entry stands while its fingerprint matches what was measured, and reopens the
/// moment that changes.</summary>
internal sealed class KnownDifferences
{
    readonly Dictionary<
        (string Route, string Class, string Element, string Aspect, string? Arm),
        KnownEntry
    > _entries = [];
    readonly HashSet<(
        string Route,
        string Class,
        string Element,
        string Aspect,
        string? Arm
    )> _seen = [];

    public static KnownDifferences Load(string? path)
    {
        var known = new KnownDifferences();
        if (path is null || !File.Exists(path))
            return known;

        var file = JsonSerializer.Deserialize(File.ReadAllBytes(path), KnownJson.Default.KnownFile);
        foreach (var entry in file?.Entries ?? [])
            known._entries[(entry.Route, entry.Class, entry.Element, entry.Aspect, entry.Arm)] =
                entry;
        return known;
    }

    public IEnumerable<KnownEntry> Entries => _entries.Values;

    public (FindingState State, string? Reason) Judge(
        string route,
        string diffClass,
        string element,
        string aspect,
        string? arm,
        string fingerprint
    )
    {
        var key = (route, diffClass, element, aspect, arm);
        if (arm is not null && !_entries.ContainsKey(key))
            key = (route, diffClass, element, aspect, null);
        lock (_seen)
            _seen.Add(key);
        if (!_entries.TryGetValue(key, out var entry))
            return (FindingState.Open, null);
        return entry.Fingerprint == fingerprint
            ? (FindingState.Accepted, entry.Reason)
            : (FindingState.Reopened, entry.Reason);
    }

    /// <summary>Entries no finding of this run looked up: the difference is gone, or its route was not compared.</summary>
    public IEnumerable<KnownEntry> Unmatched() =>
        _entries.Where(pair => !_seen.Contains(pair.Key)).Select(static pair => pair.Value);
}
