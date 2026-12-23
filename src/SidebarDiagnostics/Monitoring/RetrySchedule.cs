namespace SidebarDiagnostics.Monitoring;

/// <summary>Decides when a failed operation may be tried again; the delay doubles up to a maximum.</summary>
internal sealed class RetrySchedule
{
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _maximumDelay;
    private TimeSpan _delay;
    private TimeSpan _nextAttempt = TimeSpan.Zero;

    public RetrySchedule(TimeSpan initialDelay, TimeSpan maximumDelay)
    {
        _initialDelay = initialDelay;
        _maximumDelay = maximumDelay;
        _delay = initialDelay;
    }

    /// <param name="now">Time on a monotonic clock.</param>
    public bool IsDue(TimeSpan now) => now >= _nextAttempt;

    public void Failed(TimeSpan now)
    {
        _nextAttempt = now + _delay;
        _delay = _delay * 2 < _maximumDelay ? _delay * 2 : _maximumDelay;
    }

    public void Succeeded()
    {
        _delay = _initialDelay;
        _nextAttempt = TimeSpan.Zero;
    }
}
