namespace SidebarDiagnostics.Monitoring;

public sealed record CpuSnapshot(
    string Name,
    double? Load,
    double? Temperature,
    double? ClockMhz,
    double? PowerWatts,
    double[] CoreLoads);

public sealed record GpuSnapshot(
    string Id,
    string Name,
    double? Load,
    double? Temperature,
    double? HotSpot,
    double? CoreClockMhz,
    double? MemoryClockMhz,
    double? VramUsedMb,
    double? VramTotalMb,
    double? FanRpm,
    double? FanPercent,
    double? PowerWatts);

public sealed record MemorySnapshot(double UsedBytes, double TotalBytes)
{
    public double LoadPercent => TotalBytes > 0 ? UsedBytes / TotalBytes * 100.0 : 0;
}

/// <summary>Throughput in bytes per second.</summary>
public sealed record NetworkSnapshot(double DownloadBytesPerSec, double UploadBytesPerSec);

public sealed record DriveSnapshot(string Name, string Label, long TotalBytes, long FreeBytes)
{
    public double UsedFraction => TotalBytes > 0 ? (TotalBytes - FreeBytes) / (double)TotalBytes : 0;
}

public enum SensorState
{
    /// <summary>The hardware sensors have not been read yet.</summary>
    Loading,
    Ready,

    /// <summary>The hardware sensors could not be opened; the service keeps trying.</summary>
    Failed,
}

public sealed record Snapshot(
    CpuSnapshot? Cpu,
    IReadOnlyList<GpuSnapshot> Gpus,
    MemorySnapshot? Memory,
    NetworkSnapshot? Network,
    IReadOnlyList<DriveSnapshot>? Drives,
    SensorState SensorState,
    bool PawnIoMissing);
