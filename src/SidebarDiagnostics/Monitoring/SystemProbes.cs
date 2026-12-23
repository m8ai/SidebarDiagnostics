using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using SidebarDiagnostics.Interop;

namespace SidebarDiagnostics.Monitoring;

/// <summary>Reads physical memory usage directly from Windows.</summary>
internal static class MemoryProbe
{
    public static MemorySnapshot? Read()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
        {
            return null;
        }

        return new MemorySnapshot(status.ullTotalPhys - status.ullAvailPhys, status.ullTotalPhys);
    }
}

/// <summary>
/// Computes up/down throughput from interface byte counters. Only adapters with a default
/// gateway are counted, which avoids counting virtual switches and VPN adapters twice.
/// </summary>
internal sealed class NetworkProbe
{
    private readonly NetworkRateCounter _counter = new();
    private readonly Stopwatch _clock = new();

    public NetworkSnapshot? Read()
    {
        var counters = new Dictionary<string, AdapterCounters>();

        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .ToList();

            var withGateway = candidates
                .Where(n => n.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any)
                                                                          && !g.Address.Equals(System.Net.IPAddress.IPv6Any)))
                .ToList();

            foreach (var nic in withGateway.Count > 0 ? withGateway : candidates)
            {
                var stats = nic.GetIPStatistics();
                counters[nic.Id] = new AdapterCounters(stats.BytesReceived, stats.BytesSent);
            }
        }
        catch (NetworkInformationException)
        {
            return null;
        }

        double seconds = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        return _counter.Update(counters, seconds);
    }
}

/// <summary>Free space of local fixed drives. Refreshed only every few seconds.</summary>
internal sealed class DriveProbe
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);
    private readonly Stopwatch _sinceRefresh = new();
    private IReadOnlyList<DriveSnapshot>? _cached;

    public IReadOnlyList<DriveSnapshot> Read()
    {
        if (_cached is not null && _sinceRefresh.Elapsed < RefreshInterval)
        {
            return _cached;
        }

        var list = new List<DriveSnapshot>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                {
                    continue;
                }

                list.Add(new DriveSnapshot(
                    drive.Name.TrimEnd('\\'),
                    drive.VolumeLabel,
                    drive.TotalSize,
                    drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Drive vanished or is locked (BitLocker); skip it.
            }
        }

        _cached = list;
        _sinceRefresh.Restart();
        return list;
    }
}
