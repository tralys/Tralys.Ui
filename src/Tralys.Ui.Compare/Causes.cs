namespace Tralys.Ui.Compare;

/// <summary>Differences that read alike wherever they occur: the one thing a fix or an acceptance acts on.</summary>
internal sealed record Cause(
    string Id,
    DiffClass Class,
    string Subject,
    string What,
    string Why,
    Strength Strength,
    List<int> Members
);

internal static class Causes
{
    /// <summary>Folds findings on the same part with the same words, largest first, the classes a reader leaves for
    /// last after all the others. A cause is as strong as its strongest member. Members index the input.</summary>
    public static List<Cause> Fold(IReadOnlyList<Finding> findings)
    {
        var causes = new Dictionary<string, Cause>(StringComparer.Ordinal);
        for (var i = 0; i < findings.Count; i++)
        {
            var finding = findings[i];
            var subject = Subject(finding);
            var id = finding.Signature(subject);
            if (causes.TryGetValue(id, out var cause))
            {
                cause.Members.Add(i);
                if (finding.Strength > cause.Strength)
                    causes[id] = cause with { Strength = finding.Strength };
            }
            else
            {
                causes[id] = new Cause(
                    id,
                    finding.Class,
                    subject,
                    finding.Grouped,
                    finding.Cause,
                    finding.Strength,
                    [i]
                );
            }
        }

        return
        [
            .. causes
                .Values.OrderBy(static c => c.Class.StartsCollapsed())
                .ThenByDescending(static c => c.Members.Count)
                .ThenBy(static c => c.Id, StringComparer.Ordinal),
        ];
    }

    /// <summary>What a reader would call the element: the control it belongs to, its named part, and what it is when
    /// that draws something of its own.</summary>
    public static string Subject(Finding finding)
    {
        if (finding.ElementType is "route" or "capture")
            return "Whole screen";
        if (finding.ElementType == "view")
            return "Empty space";

        var steps = (finding.PathA ?? finding.PathB ?? finding.Element).Split('/');
        var named = Array.FindLastIndex(steps, static step => Name(step) is not null);
        var words = new List<string>();
        if (Control(steps, named >= 0 ? named : steps.Length - 1) is { } control)
            words.AddRange(Words(control));
        if (named >= 0 && Name(steps[named]) is { } name)
        {
            var part = Words(name).ToList();
            if (!part.TrueForAll(words.Contains))
                words.AddRange(part);
        }
        var leafIsNamed = named == steps.Length - 1;
        if (words.Count == 0 || (!leafIsNamed && !Kinds.IsStructural(finding.ElementType)))
            words.AddRange(Words(finding.ElementType));
        return Phrase(words);
    }

    static string? Control(string[] steps, int from)
    {
        for (var i = from; i > 0; i--)
        {
            var type = TypeOf(steps[i]);
            if (!Kinds.IsNodeKind(type))
                return type;
        }
        return null;
    }

    static string TypeOf(string step)
    {
        var open = step.IndexOfAny(['[', '#']);
        return open < 0 ? step : step[..open];
    }

    /// <summary>The element as a reader finds it in either tree: its own id when that tells it apart, else the last
    /// three steps of its path.</summary>
    public static string Node(Finding finding)
    {
        foreach (var path in (ReadOnlySpan<string?>)[finding.PathB, finding.PathA])
        {
            var leaf = path?[(path.LastIndexOf('/') + 1)..];
            if (leaf is not null && Given(leaf) is { } given && given != "Root")
                return leaf;
        }

        var steps = finding.Element.Split('/');
        return string.Join('/', steps[Math.Max(0, steps.Length - 3)..]);
    }

    static string? Given(string step)
    {
        var open = step.IndexOfAny(['[', '#']);
        if (open < 0)
            return null;

        var inner = step[open] == '#' ? step[(open + 1)..] : step[(open + 1)..^1];
        return int.TryParse(inner, out _) ? null : inner;
    }

    static string? Name(string step)
    {
        if (Given(step) is not { } inner)
            return null;

        return inner == "Root" || inner == TypeOf(step) ? null : inner;
    }

    static IEnumerable<string> Words(string name)
    {
        var word = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c is '_' or ' ' || (i > 0 && char.IsUpper(c) && char.IsLower(name[i - 1])))
            {
                if (word.Length > 0)
                    yield return word.ToString();
                word.Clear();
            }
            if (c is not ('_' or ' '))
                word.Append(char.ToLowerInvariant(c));
        }
        if (word.Length > 0)
            yield return word.ToString();
    }

    static string Phrase(List<string> words)
    {
        var kept = new List<string>();
        foreach (var word in words)
            if (kept.Count == 0 || kept[^1] != word)
                kept.Add(word);
        var phrase = string.Join(' ', kept);
        return char.ToUpperInvariant(phrase[0]) + phrase[1..];
    }
}
