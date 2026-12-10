namespace Tralys.Ui.Controls;

/// <summary>Which rows a <c>DataTable</c> holding its rows, or a <see cref="TreeRows{T}"/>, shows. What it matches
/// is the view model's to change, which then calls <see cref="Refresh"/> for every table or tree showing it to filter
/// again.</summary>
public abstract class RowFilter
{
    internal event Action? Refreshed;

    [FramePath]
    [UserCode]
    public abstract bool Matches(object? row);

    /// <summary>Has every table in a view showing the filter filter its rows again, once its layout settles, and every
    /// tree with listeners lay its rows out again at once.</summary>
    [FramePath]
    public void Refresh()
    {
        var held = default(HeldFault);
        held.Raise(Refreshed);
        held.Rethrow();
    }
}

/// <summary>A <see cref="RowFilter"/> showing the <typeparamref name="TRow"/> rows <c>matches</c> accepts; one it
/// throws for is hidden.</summary>
public sealed class RowFilter<TRow>(Query<TRow, bool> matches) : RowFilter
    where TRow : class
{
    readonly Query<TRow, bool> _matches = matches.IsEmpty
        ? throw new ArgumentException("A row filter matches with something.", nameof(matches))
        : matches;

    [FramePath]
    public override bool Matches(object? row) => row is TRow typed && _matches.Ask(typed, false);
}
