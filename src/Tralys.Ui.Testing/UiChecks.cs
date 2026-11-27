namespace Tralys.Ui.Testing;

/// <summary>The checks every <see cref="UiDriver"/> runs, for a test that drives a context of its own.</summary>
public static class UiChecks
{
    /// <summary>Turns on, for good, the checks on every view of <paramref name="context"/>: a frame kept or patched is
    /// drawn afresh and compared, a kept layout value is worked out again, and each call into the framework ends with
    /// every tree checked whole. Each throws where it finds a difference. <see cref="AllocationGate"/> holds them off
    /// while it measures.</summary>
    public static void Enable(UiContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Checks = Checks.All;
    }
}
