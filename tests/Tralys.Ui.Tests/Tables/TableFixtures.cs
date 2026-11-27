using System.Globalization;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal sealed record Member(string Name, string Role, int Level);

internal static class Team
{
    public static readonly KeyOf<Member> ByName = static m => m.Name;

    public static readonly TextOf<Member> Name = static m => m.Name;

    public static readonly TextOf<Member> Role = static m => m.Role;

    public static readonly Comparison<Member> Levels = static (a, b) => a.Level.CompareTo(b.Level);

    public static readonly Slot<Member> Level = Slot<Member>.Of(
        static (ui, m, _) => ui.Text(ui.Format($"{m.Level}"))
    );

    public static Member[] Five() =>
        [
            new("Alice", "Engineer", 120),
            new("Bram", "Designer", 98),
            new("Cyra", "Writer", 104),
            new("Doran", "Analyst", 87),
            new("Elin", "Manager", 112),
        ];

    public static Member[] Many(int count)
    {
        string[] roles = ["Engineer", "Designer", "Writer", "Analyst", "Manager"];
        var members = new Member[count];
        for (var i = 0; i < members.Length; i++)
            members[i] = new Member(
                $"Member {i + 1:D5}",
                roles[i % roles.Length],
                i * 37 % 150 + 1
            );
        return members;
    }

    public static TableColumn<Member>[] Columns(
        float? name = 160,
        float? role = 120,
        float? level = 80
    ) =>
        [
            new()
            {
                Header = "Name",
                SortKey = "Name",
                Width = name,
                Text = Name,
            },
            new()
            {
                Header = "Role",
                SortKey = "Role",
                Width = role,
                Text = Role,
            },
            new()
            {
                Header = "Level",
                SortKey = "Level",
                Width = level,
                Cell = Level,
                Compare = Levels,
            },
        ];
}

/// <summary>What a table reported, fed back as its props the way an app's state would be.</summary>
internal partial class TableState : ObservableObject
{
    public readonly List<UiKey> Values = [];
    public readonly List<TableSort> Sorts = [];

    /// <summary>Whether each report joins its list; off, reports only count, allocating nothing.</summary>
    public bool Records = true;

    public int Reports;
    public readonly Callback<UiKey> OnValueChange;
    public readonly Callback<TableSort> OnSortChange;

    public TableState()
    {
        OnValueChange = Callback<UiKey>.Of(
            this,
            static (s, v) =>
            {
                s.Reports++;
                if (s.Records)
                    s.Values.Add(v);
                s.Value = v;
            }
        );
        OnSortChange = Callback<TableSort>.Of(
            this,
            static (s, v) =>
            {
                s.Reports++;
                if (s.Records)
                    s.Sorts.Add(v);
                s.Sort = v;
            }
        );
    }

    [ObservableProperty]
    public partial UiKey Value { get; set; }

    [ObservableProperty]
    public partial TableSort Sort { get; set; }
}

/// <summary>What a data table reported, fed back as its props the way an app's state would be.</summary>
internal sealed partial class DataTableState : TableState
{
    public readonly List<int> Pages = [];

    public DataTableState() =>
        OnPageChange = Callback<int>.Of(
            this,
            static (s, page) =>
            {
                s.Reports++;
                if (s.Records)
                    s.Pages.Add(page);
                s.Page = page;
            }
        );

    public Callback<int> OnPageChange { get; }

    [ObservableProperty]
    public partial int Page { get; set; }

    [ObservableProperty]
    public partial int? PageSize { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial Predicate<Member>? Filter { get; set; }

    [ObservableProperty]
    public partial bool Loading { get; set; }

    [ObservableProperty]
    public partial IItemsSource<Member>? Items { get; set; }
}

internal static class TableNodes
{
    public static Node Header(UiDriver driver, string text) =>
        driver
            .All<TableHeaderCell>()
            .Single(n => n.Props<TableHeaderCellProps>().Header.ToString() == text);

    public static string[] Headers(UiDriver driver) =>
        [
            .. driver
                .All<TableHeaderCell>()
                .OrderBy(n => UiDriver.RootOf(n).ViewBounds.X)
                .Select(n => n.Props<TableHeaderCellProps>().Header.ToString()),
        ];

    public static Node Gripper(UiDriver driver, string header)
    {
        var index = Header(driver, header).Props<TableHeaderCellProps>().Index;
        return driver.All<TableGripper>().Single(n => n.Props<TableGripperProps>().Index == index);
    }

    public static Node Row(UiDriver driver, string name) =>
        driver
            .All<Table.Row<Member>>()
            .Single(n => n.Props<TableRowProps<Member>>().Item.Name == name);

    public static Node Step(UiDriver driver, IconRole icon) =>
        driver.All<IconButton>().Single(n => n.Props<IconButtonProps>().Icon.Role == icon);

    /// <summary>The names of the rows shown, top to bottom.</summary>
    public static string[] Shown(UiDriver driver) =>
        [
            .. driver
                .All<Table.Row<Member>>()
                .Where(n => !UiDriver.RootOf(n).Placement.Collapsed)
                .OrderBy(n => UiDriver.RootOf(n).ViewBounds.Y)
                .Select(n => n.Props<TableRowProps<Member>>().Item.Name),
        ];

    /// <summary>The line drawn where a dragged header would drop, as its x in view space and its colour as the draw
    /// list writes it, or null while none shows.</summary>
    public static (float X, string Color)? DropLine(UiDriver driver)
    {
        var row = UiDriver.RootOf(driver.Get<Table.HeaderRow<Member>>()).ViewBounds;
        foreach (var line in driver.Draw().Lines)
        {
            var at = line.IndexOf(": line ", StringComparison.Ordinal);
            if (at < 0 || !line.Contains("/HeaderRow[", StringComparison.Ordinal))
                continue;
            var from = at + ": line ".Length;
            var x = float.Parse(
                line.AsSpan(from, line.IndexOf(',', from) - from),
                CultureInfo.InvariantCulture
            );
            return (row.X + x, line[(line.LastIndexOf(' ') + 1)..]);
        }
        return null;
    }

    /// <summary>A colour as the draw list writes it.</summary>
    public static string Drawn(Color color) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"#{color.R:x2}{color.G:x2}{color.B:x2}{(color.A == 255 ? "" : color.A.ToString("x2", CultureInfo.InvariantCulture))}"
        );

    /// <summary>The box scrolling a table's columns sideways.</summary>
    public static ScrollHandle Sideways(UiDriver driver)
    {
        if (Kids.Of(UiDriver.RootOf(driver.Get<Table<Member>>()))[0].Scroller is not { } sideways)
            throw new InvalidOperationException("The table scrolls no columns sideways.");
        return sideways.Handle;
    }

    /// <summary>The text of <paramref name="row"/>'s cell showing <paramref name="text"/>.</summary>
    public static Node Cell(Node row, string text) =>
        Walk(row).First(n => n.Kind == NodeKind.Text && n.Text.SequenceEqual(text));

    public static IEnumerable<Node> Walk(Node node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var below in Walk(child))
                yield return below;
        }
    }
}
