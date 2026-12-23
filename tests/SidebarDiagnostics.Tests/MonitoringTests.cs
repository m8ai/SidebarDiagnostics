using SidebarDiagnostics.Monitoring;

namespace SidebarDiagnostics.Tests;

public class NetworkRateCounterTests
{
    private readonly NetworkRateCounter _counter = new();

    [Fact]
    public void FirstSampleHasNoRate() =>
        Assert.Equal(new NetworkSnapshot(0, 0), _counter.Update(Sample(("lan", 5_000_000, 1_000)), 1));

    [Fact]
    public void RateIsSummedOverAdaptersAndDividedByTime()
    {
        _counter.Update(Sample(("lan", 1000, 100), ("wifi", 50, 5)), 1);
        Assert.Equal(new NetworkSnapshot(1050, 105), _counter.Update(Sample(("lan", 3000, 300), ("wifi", 150, 15)), 2));
    }

    [Fact]
    public void NewAdapterDoesNotCauseASpike()
    {
        _counter.Update(Sample(("wifi", 1000, 100)), 1);
        Assert.Equal(
            new NetworkSnapshot(10, 1),
            _counter.Update(Sample(("wifi", 1010, 101), ("vpn", 40_000_000_000, 9_000_000_000)), 1));
        Assert.Equal(
            new NetworkSnapshot(25, 0),
            _counter.Update(Sample(("wifi", 1010, 101), ("vpn", 40_000_000_025, 9_000_000_000)), 1));
    }

    [Fact]
    public void SwitchingAdaptersStartsFresh()
    {
        _counter.Update(Sample(("wifi", 1000, 100)), 1);
        Assert.Equal(new NetworkSnapshot(0, 0), _counter.Update(Sample(("lan", 9_000_000, 9_000)), 1));
        Assert.Equal(new NetworkSnapshot(0, 0), _counter.Update(Sample(("wifi", 8_000_000, 100)), 1));
    }

    [Fact]
    public void ResetOfOneAdapterDoesNotHideTheOthers()
    {
        _counter.Update(Sample(("lan", 1000, 1000), ("wifi", 5000, 5000)), 1);
        Assert.Equal(new NetworkSnapshot(200, 300), _counter.Update(Sample(("lan", 1200, 1300), ("wifi", 0, 0)), 1));
    }

    private static Dictionary<string, AdapterCounters> Sample(params (string Id, long Received, long Sent)[] adapters) =>
        adapters.ToDictionary(a => a.Id, a => new AdapterCounters(a.Received, a.Sent));
}

public class RetryScheduleTests
{
    [Fact]
    public void DelayDoublesUpToTheMaximumAndResetsAfterSuccess()
    {
        var retry = new RetrySchedule(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(12));
        var now = TimeSpan.Zero;
        Assert.True(retry.IsDue(now));

        foreach (int expected in new[] { 5, 10, 12, 12 })
        {
            retry.Failed(now);
            Assert.False(retry.IsDue(now + TimeSpan.FromSeconds(expected - 1)));
            now += TimeSpan.FromSeconds(expected);
            Assert.True(retry.IsDue(now));
        }

        retry.Succeeded();
        Assert.True(retry.IsDue(now));
        retry.Failed(now);
        Assert.True(retry.IsDue(now + TimeSpan.FromSeconds(5)));
    }
}

public class PawnIoWatcherTests
{
    private bool _installed;

    [Fact]
    public void ReportsMissingDriverAndReopensOnceItIsInstalled()
    {
        var watcher = new PawnIoWatcher(() => _installed);

        Assert.False(Update(watcher, false, 0));
        Assert.True(watcher.IsMissing);
        Assert.False(Update(watcher, false, 60));

        _installed = true;
        Assert.True(Update(watcher, false, 66));
        Assert.False(watcher.IsMissing);

        // Still no temperature: the driver may not be ready yet, but don't try forever.
        Assert.False(Update(watcher, false, 67));
        Assert.True(Update(watcher, false, 76));
        Assert.True(Update(watcher, false, 86));
        Assert.False(Update(watcher, false, 96));
        Assert.False(Update(watcher, false, 1000));
    }

    [Fact]
    public void WorkingTemperatureNeedsNoDriverCheck()
    {
        var watcher = new PawnIoWatcher(() => throw new InvalidOperationException("must not be called"));
        Assert.False(Update(watcher, true, 0));
        Assert.False(watcher.IsMissing);
    }

    private static bool Update(PawnIoWatcher watcher, bool hasTemperature, int seconds) =>
        watcher.Update(hasTemperature, TimeSpan.FromSeconds(seconds));
}
