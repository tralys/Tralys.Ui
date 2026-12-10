namespace Tralys.Ui.Testing;

internal static class FaultSweep
{
    const int Runs = 8;

    // A fault injected into the test's own run would skip code its asserts read, so the sweep mounts afresh.
    public static void Run(UiDriver.Setup setup, TimeProvider clock)
    {
        var faulted = false;
        long calls;
        long retried;
        string clean;
        var time = new FrozenTime(clock.GetUtcNow(), clock.LocalTimeZone);
        try
        {
            UserCode.Inject(0, 0);
            using (var twin = UiDriver.Twin(setup, _ => faulted = true, time))
            {
                twin.Settled(UiDriver.MostFrames);
                clean = Shown(twin);
            }
            calls = UserCode.Calls;
            retried = UserCode.RetriedCalls;
        }
        catch (CheckFailure broken)
        {
            throw new InvalidOperationException(
                $"Mounted afresh with no fault injected, the framework broke: {broken.Message}",
                broken
            );
        }
        catch (Exception)
        {
            return;
        }
        if (faulted)
            return;
        Sweep(setup, time, calls, retriedOnly: false, clean: null);
        Sweep(setup, time, retried, retriedOnly: true, clean);
    }

    // Only a call the framework makes again can promise the view comes back once the faults stop.
    static void Sweep(
        UiDriver.Setup setup,
        TimeProvider time,
        long calls,
        bool retriedOnly,
        string? clean
    )
    {
        var runs = (int)Math.Min(calls, Runs);
        var which = retriedOnly ? "retried call" : "call";
        for (var first = 1; first <= runs; first++)
        {
            UserCode.Inject(first, runs, retriedOnly);
            string? differs = null;
            try
            {
                using var faulty = UiDriver.Twin(setup, static _ => { }, time);
                try
                {
                    faulty.Settled(UiDriver.MostFrames);
                }
                // A trusted read's fault goes unclaimed to the host, whose next frames must find the view whole.
                catch (InjectedFault fault) when (fault.Trusted)
                {
                    UserCode.Inject(0, 0);
                    faulty.Settled(UiDriver.MostFrames);
                }
                UserCode.Inject(0, 0);
                if (clean is not null)
                {
                    faulty.View.RerenderAll();
                    faulty.View.RelayoutAll();
                    faulty.Settled(UiDriver.MostFrames);
                    differs = FirstDifference(clean, Shown(faulty));
                }
            }
            catch (Exception broken)
            {
                throw new InvalidOperationException(
                    $"Mounted afresh with a fault injected in place of {which} {first} of user code and of every {runs}th after it, the framework broke: {broken.Message}",
                    broken
                );
            }
            finally
            {
                UserCode.Inject(0, 0);
            }
            if (differs is not null)
                throw new InvalidOperationException(
                    $"Mounted afresh with a fault injected in place of {which} {first} of user code and of every {runs}th after it, then rendered again with none, the view differs from one mounted without faults: {differs}"
                );
        }
    }

    static string Shown(UiDriver twin)
    {
        twin.View.ForgetHistory();
        twin.Settled(UiDriver.MostFrames);
        return $"{LayoutDump.Of(twin.View).ToJson()}\n{DrawCommandStream.Of(twin.View)}";
    }

    static string? FirstDifference(string expected, string actual)
    {
        var want = expected.Split('\n');
        var got = actual.Split('\n');
        for (var i = 0; i < Math.Max(want.Length, got.Length); i++)
        {
            var w = i < want.Length ? want[i] : "(nothing)";
            var g = i < got.Length ? got[i] : "(nothing)";
            if (w != g)
                return $"line {i + 1} is '{g.Trim()}' where it was '{w.Trim()}'";
        }
        return null;
    }

    sealed class FrozenTime(DateTimeOffset now, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
