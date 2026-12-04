using System.Numerics;
using System.Reflection;
using Tralys.Ui.Gallery;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Demo.Tests;

public sealed class PayloadWriteSweepTests
{
    // What only input or focus reads, which neither a layout nor a draw shows.
    static readonly Type[] Unread =
    [
        typeof(Callback),
        typeof(Callback<>),
        typeof(Handler<>),
        typeof(NodeRef),
        typeof(InteractionProps),
    ];

    static readonly FieldInfo[] Fields =
    [
        .. typeof(Node)
            .Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<ComparedAttribute>() is not null && !IsUnread(t))
            .SelectMany(t =>
                t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            )
            .Where(f => !IsUnread(f.FieldType)),
    ];

    static readonly string[] Records = [.. Fields.Select(Record).Distinct()];

    public static IEnumerable<(string Story, string Record)> Cases()
    {
        foreach (var story in Shard.Stories())
        {
            foreach (var record in Records)
                yield return (story.Key, record);
        }
    }

    [Test]
    [Category(Shard.Category)]
    [MethodDataSource(nameof(Cases))]
    public async Task Each_field_changed_on_an_update_lays_out_and_draws_as_the_same_tree_laid_out_afresh(
        string key,
        string record
    )
    {
        var story = await Assert.That(DemoOptions.Find(key)).IsNotNull();
        var stale = new List<string>();
        foreach (var field in Fields)
        {
            if (Record(field) != record)
                continue;

            var nudge = new FieldNudge(field);
            if (Swept(story, field, nudge) is { } failure)
                stale.Add(failure);
            // The nudge picks its writes by record alone, so a run it never reached is every field's run.
            if (!nudge.Reached)
                break;
        }

        await Assert.That(string.Join("; ", stale)).IsEqualTo("");
    }

    static string? Swept(Story story, FieldInfo field, FieldNudge nudge)
    {
        var name = FieldNudge.Name(field);
        using var stage = new StoryStage();
        stage.Context.ReducedMotion = true;
        var faults = new List<Exception>();
        stage.Context.OnFault = faults.Add;
        stage.Settle(story);
        WriteNudge.Current = nudge;
        try
        {
            stage.View.RerenderAll();
            if (!stage.Settled())
                return $"{name} (never settles)";
            if (faults.Count > 0)
                return null;
            var (layout, drawn) = (stage.Layout().ToJson(), stage.Draw().ToString());
            stage.View.RelayoutAll();
            if (!stage.Settled())
                return $"{name} (never settles laid out afresh)";
            var (afreshLayout, afreshDrawn) = (stage.Layout().ToJson(), stage.Draw().ToString());
            return layout != afreshLayout || drawn != afreshDrawn ? name : null;
        }
        catch (CheckFailure fault)
        {
            return $"{name} ({fault.Message})";
        }
        finally
        {
            WriteNudge.Current = null;
        }
    }

    static string Record(FieldInfo field) =>
        field.DeclaringType?.Name
        ?? throw new InvalidOperationException($"{field.Name} has no record.");

    [Test]
    public async Task Each_record_the_sweep_changes_is_nudged_where_a_story_writes_it()
    {
        var swept = Fields.Select(f => f.DeclaringType).OfType<Type>().ToHashSet();
        var seen = new SeenNudge();
        foreach (var story in StoryRegistry.All)
        {
            if (seen.Types.IsSupersetOf(swept))
                break;
            using var stage = new StoryStage();
            WriteNudge.Current = seen;
            try
            {
                stage.Settle(story);
            }
            finally
            {
                WriteNudge.Current = null;
            }
        }

        await Assert
            .That(string.Join(", ", swept.Where(t => !seen.Types.Contains(t)).Select(t => t.Name)))
            .IsEqualTo("");
    }

    static bool IsUnread(Type type)
    {
        var shape = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        return Unread.Contains(shape);
    }

    sealed class SeenNudge : WriteNudge
    {
        public readonly HashSet<Type> Types = [];

        internal override void Nudge<T>(Node node, ref T record) => Types.Add(typeof(T));
    }

    sealed class FieldNudge(FieldInfo field) : WriteNudge
    {
        public bool Reached { get; private set; }

        public static string Name(FieldInfo field) =>
            $"{field.DeclaringType?.Name}.{field.Name.Replace("<", "", StringComparison.Ordinal).Replace(">k__BackingField", "", StringComparison.Ordinal)}";

        internal override void Nudge<T>(Node node, ref T record)
        {
            if (typeof(T) != field.DeclaringType || InScrollbar(node))
                return;
            Reached = true;
            object boxed = record;
            var value = field.GetValue(boxed);
            field.SetValue(boxed, Second(value, field.FieldType, Name(field)));
            record = (T)boxed;
        }

        // No app styles a scrollbar's parts; a size forced onto them makes its show/hide resize its scroller.
        static bool InScrollbar(Node node)
        {
            for (var at = node; at is not null; at = at.Parent)
                if (at.Component == typeof(Components.Scrollbar))
                    return true;
            return false;
        }
    }

    // A value other than the one written, of every type a compared record holds; a type missing here fails the sweep.
    static object? Second(object? value, Type type, string field)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
            return value is null ? Second(Activator.CreateInstance(inner), inner, field) : null;
        if (type.IsEnum)
            return NextOf(value, type);
        return value switch
        {
            bool b => !b,
            byte b => (byte)(b + 1),
            int i => i + 1,
            float f => float.IsFinite(f) ? f + 3f : 1f,
            string s => s + "x",
            Length l => l == Length.Px(40f) ? Length.Px(64f) : Length.Px(40f),
            Thickness t => new Thickness(t.Left + 2f, t.Top + 1f, t.Right + 3f, t.Bottom + 4f),
            Size s => new Size(s.Width + 5f, s.Height + 6f),
            Vector2 v => v + new Vector2(0.25f, 0.5f),
            Paint p => p == Paint.Solid(Color.FromRgb(200, 30, 60))
                ? Paint.Solid(Color.FromRgb(30, 200, 60))
                : Paint.Solid(Color.FromRgb(200, 30, 60)),
            CornerRadius r => new CornerRadius(
                r.TopLeft + 3f,
                r.TopRight + 1f,
                r.BottomRight + 2f,
                r.BottomLeft + 4f
            ),
            BoxShadow s => s with
            {
                OffsetX = s.OffsetX + 2f,
                Blur = s.Blur + 3f,
                Color = Color.FromRgb(10, 20, 30),
            },
            DropShadow s => s with
            {
                ShadowDepth = s.ShadowDepth + 2f,
                Color = Color.FromRgb(10, 20, 30),
            },
            Transform t => t == Transform.Translate(3f, 2f)
                ? Transform.Rotate(5f)
                : Transform.Translate(3f, 2f),
            GridTracks g => g.Count == 2
                ? GridTracks.Repeat(3, Track.Px(40f))
                : GridTracks.Repeat(2, Track.Px(40f)),
            Theme t => ReferenceEquals(t, Themes.Light) ? Themes.Dark : Themes.Light,
            Type t => t == typeof(Node) ? typeof(object) : typeof(Node),
            null when type == typeof(string) => "x",
            null when type == typeof(Theme) => Themes.Light,
            null when type == typeof(Type) => typeof(Node),
            _ => throw new InvalidOperationException(
                $"{field} holds a {type.Name}, which the sweep has no second value for."
            ),
        };
    }

    static object NextOf(object? value, Type type)
    {
        var values = Enum.GetValues(type);
        var at = Array.IndexOf(values, value);
        if (at >= 0)
            return values.GetValue((at + 1) % values.Length)
                ?? throw new InvalidOperationException();
        var raw = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
        return Enum.ToObject(type, raw ^ 1);
    }
}
