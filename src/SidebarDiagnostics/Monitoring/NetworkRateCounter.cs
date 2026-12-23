namespace SidebarDiagnostics.Monitoring;

/// <summary>Total bytes an adapter has transferred since it came up.</summary>
internal readonly record struct AdapterCounters(long Received, long Sent);

/// <summary>
/// Turns per-adapter byte counters into a combined rate. Only adapters present in two consecutive
/// samples count: a new adapter (VPN, Wi-Fi → LAN) arrives with everything it has ever transferred,
/// which must not show up as traffic of the last second.
/// </summary>
internal sealed class NetworkRateCounter
{
    private IReadOnlyDictionary<string, AdapterCounters>? _previous;

    public NetworkSnapshot Update(IReadOnlyDictionary<string, AdapterCounters> current, double seconds)
    {
        var previous = _previous;
        _previous = current;

        if (previous is null || seconds <= 0)
        {
            return new NetworkSnapshot(0, 0);
        }

        long received = 0;
        long sent = 0;
        foreach (var (id, now) in current)
        {
            if (previous.TryGetValue(id, out var before))
            {
                // A negative difference means the adapter was reset.
                received += Math.Max(0, now.Received - before.Received);
                sent += Math.Max(0, now.Sent - before.Sent);
            }
        }

        return new NetworkSnapshot(received / seconds, sent / seconds);
    }
}
