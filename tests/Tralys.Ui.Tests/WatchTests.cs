using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Tests;

public sealed class WatchTests
{
    [Test]
    public async Task A_watch_whose_select_state_was_reused_since_does_not_react()
    {
        var lease = new Lease();
        lease.Switches.A = true;
        var seen = new List<bool>();
        using var watch = Observation.Watch(
            Query<bool>.Of(lease, static l => l.Switches.A),
            Callback<bool>.Of(seen, static (s, a) => s.Add(a))
        );

        lease.Expire();
        lease.Switches.A = false;

        await Assert.That(seen).IsEquivalentTo([true]);
    }
}
