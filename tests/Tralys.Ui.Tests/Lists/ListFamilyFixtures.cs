using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

/// <summary>A list family test's controlled values, fed back as the app would, and what was reported.</summary>
public sealed partial class ListPick : ObservableObject
{
    public readonly List<string> Reports = [];
    public readonly List<string> Activated = [];
    public readonly List<SelectionChange> Toggled = [];
    public readonly SelectionSet Selection = new();
    public IItemsSource<string> Items = Words.Of("a", "b", "c", "d");

    [ObservableProperty]
    public partial UiKey Value { get; set; }

    [ObservableProperty]
    public partial bool Open { get; set; }

    public Callback<UiKey> OnValueChange =>
        Callback<UiKey>.Of(
            this,
            static (p, key) =>
            {
                p.Reports.Add(key.ToString());
                p.Value = key;
            }
        );

    public Callback<UiKey> OnActivate =>
        Callback<UiKey>.Of(this, static (p, key) => p.Activated.Add(key.ToString()));

    public Callback<SelectionChange> OnSelectionChange =>
        Callback<SelectionChange>.Of(
            this,
            static (p, change) =>
            {
                p.Toggled.Add(change);
                p.Selection.Apply(change, p.Items, Words.ByText);
            }
        );

    public Callback<bool> OnOpenChange =>
        Callback<bool>.Of(
            this,
            static (p, open) =>
            {
                p.Reports.Add(open ? "open" : "close");
                p.Open = open;
            }
        );

    public string Selected()
    {
        var keys = new List<string>();
        foreach (var key in Selection)
            keys.Add(key.ToString());
        keys.Sort(StringComparer.Ordinal);
        return string.Join(" ", keys);
    }
}

internal static class Words
{
    public static readonly KeyOf<string> ByText = KeyOf<string>.Of(static text => text);

    public static readonly Query<string, TextValue> Text = Query<string, TextValue>.Of(
        static text => text
    );

    public static ObservableList<string> List(params string[] words)
    {
        var list = new ObservableList<string>(words.Length);
        foreach (var word in words)
            list.Add(word);
        return list;
    }

    public static IItemsSource<string> Of(params string[] words) => ItemsSource.From(List(words));

    public static ObservableList<string> Numbered(int count)
    {
        var list = new ObservableList<string>(count);
        for (var i = 0; i < count; i++)
            list.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return list;
    }
}

internal static class Rows
{
    /// <summary>The node a list flags for the row showing <paramref name="text"/>.</summary>
    public static Node Of(UiDriver driver, string text) => Holding(driver.GetText(text));

    /// <summary>The node a list flags for the row at or above <paramref name="node"/>.</summary>
    public static Node Holding(Node? node)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            if (n.RowFocusable)
                return n;
        }
        throw new InvalidOperationException("The node is in no row.");
    }

    public static bool IsSelected(UiDriver driver, string text) =>
        (Of(driver, text).States & InputStates.Selected) != 0;

    public static Node List(UiDriver driver) => Nodes.Find(driver.Root, NodeKind.VirtualList);

    public static List<Node> Realized(Node list)
    {
        var rows = new List<Node>();
        foreach (var row in list.Children)
        {
            if (!row.IsSpareRow)
                rows.Add(row);
        }
        return rows;
    }

    public static List<Node> Roots(Node list)
    {
        var roots = new List<Node>();
        foreach (var row in Realized(list))
        {
            if (row.Host?.Root is { } root)
                roots.Add(root);
        }
        return roots;
    }

    public static List<string?> Ids(Node list) =>
        [.. Realized(list).Select(static row => row.Host?.Root?.Id)];

    /// <summary>The texts the realized rows show, in order, spares left out.</summary>
    public static List<string> Shown(UiDriver driver)
    {
        var texts = new List<string>();
        Collect(List(driver), texts);
        return texts;
    }

    static void Collect(Node node, List<string> texts)
    {
        foreach (var child in node.Children)
        {
            if (child.IsSpareRow)
                continue;
            if (child.Kind == NodeKind.Text)
                texts.Add(child.Text.ToString());
            Collect(child, texts);
        }
    }
}

/// <summary>Items that can be put back in reverse, as one reset, or matched against a filter.</summary>
internal sealed class Shelf : IItemsSource<string>
{
    readonly List<string> _items = [];
    ItemsSourceListeners _listeners;
    Func<string, bool>? _filter;
    readonly List<string> _all = [];

    public Shelf(int count)
    {
        for (var i = 0; i < count; i++)
            _all.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Apply();
    }

    public int Count => _items.Count;

    public object? this[int index] => _items[index];

    public string ItemAt(int index) => _items[index];

    public int IndexOf(object? item) => item is string s ? _items.IndexOf(s) : -1;

    public void AddListener(IItemsSourceListener listener) => _listeners.Add(listener);

    public void RemoveListener(IItemsSourceListener listener) => _listeners.Remove(listener);

    public void Reverse()
    {
        _all.Reverse();
        Apply();
    }

    public void Filter(Func<string, bool>? filter)
    {
        _filter = filter;
        Apply();
    }

    void Apply()
    {
        _items.Clear();
        foreach (var item in _all)
        {
            if (_filter is null || _filter(item))
                _items.Add(item);
        }
        _listeners.Raise(this, ItemsChange.Reset);
    }
}

/// <summary>A group of a grouped list test, keyed and headed by its name.</summary>
internal sealed class Crew(string name, IItemsSource<string> members)
{
    public Crew(string name, params string[] members)
        : this(name, Words.Of(members)) { }

    public Crew(string name, ObservableList<string> members)
        : this(name, ItemsSource.From(members)) { }

    public string Name { get; } = name;

    public IItemsSource<string> People { get; } = members;

    public static readonly KeyOf<Crew> ByName = KeyOf<Crew>.Of(static crew => crew.Name);

    public static readonly Query<Crew, TextValue> Named = Query<Crew, TextValue>.Of(static crew =>
        crew.Name
    );

    public static readonly Query<Crew, IItemsSource<string>?> Members = Query<
        Crew,
        IItemsSource<string>?
    >.Of(static crew => crew.People);
}
