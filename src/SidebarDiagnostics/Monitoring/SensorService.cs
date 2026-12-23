using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace SidebarDiagnostics.Monitoring;

public sealed record MonitorConfig(int IntervalMs, bool Cpu, bool Gpu, bool Memory, bool Network, bool Drives);

/// <summary>
/// Polls all sensors on a background thread and publishes immutable snapshots.
/// LibreHardwareMonitor is only touched from that thread.
/// </summary>
public sealed class SensorService : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly NetworkProbe _network = new();
    private readonly DriveProbe _drives = new();
    private volatile MonitorConfig _config;
    private Task? _loop;
    private Computer? _computer;
    private readonly RetrySchedule _retry = new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
    private readonly PawnIoWatcher _pawnIo = new(PawnIoWatcher.IsDriverInstalled);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string? _lastOpenError;

    public SensorService(MonitorConfig config) => _config = config;

    /// <summary>Raised on a background thread.</summary>
    public event Action<Snapshot>? SnapshotReady;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    public void UpdateConfig(MonitorConfig config)
    {
        _config = config;
        Wake();
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
            // Loop ended with cancellation.
        }

        CloseComputer();
        _cts.Dispose();
        _wake.Dispose();
    }

    private void Wake()
    {
        try
        {
            if (_wake.CurrentCount == 0)
            {
                _wake.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already signalled.
        }
        catch (ObjectDisposedException)
        {
            // Shutting down.
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // Show memory, network and drives immediately; opening the hardware drivers can take a moment.
        Publish(Collect(_config, includeHardware: false));

        while (!ct.IsCancellationRequested)
        {
            long started = Stopwatch.GetTimestamp();
            var config = _config;

            Publish(Collect(config, includeHardware: true));

            var remaining = TimeSpan.FromMilliseconds(config.IntervalMs) - Stopwatch.GetElapsedTime(started);
            if (remaining < TimeSpan.FromMilliseconds(50))
            {
                remaining = TimeSpan.FromMilliseconds(50);
            }

            try
            {
                await _wake.WaitAsync(remaining, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Publish(Snapshot snapshot)
    {
        try
        {
            SnapshotReady?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            App.Log($"Fehler beim Verarbeiten der Messwerte: {ex}");
        }
    }

    private Snapshot Collect(MonitorConfig config, bool includeHardware)
    {
        CpuSnapshot? cpu = null;
        var gpus = new List<GpuSnapshot>();
        var state = SensorState.Loading;

        if (includeHardware && (config.Cpu || config.Gpu))
        {
            try
            {
                var computer = EnsureComputer(config);
                if (computer is null)
                {
                    state = SensorState.Failed;
                }
                else
                {
                    state = SensorState.Ready;
                    foreach (var hardware in computer.Hardware)
                    {
                        switch (hardware.HardwareType)
                        {
                            case HardwareType.Cpu when config.Cpu && cpu is null:
                                Update(hardware);
                                cpu = ReadCpu(hardware);
                                break;
                            case HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel when config.Gpu:
                                Update(hardware);
                                gpus.Add(ReadGpu(hardware));
                                break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.Log($"Fehler beim Lesen der Hardware-Sensoren: {ex}");
            }
        }

        bool pawnIoMissing = false;
        if (cpu is not null)
        {
            if (_pawnIo.Update(cpu.Temperature is not null, _clock.Elapsed))
            {
                // Opened again on the next pass, this time with the driver.
                CloseComputer();
            }

            pawnIoMissing = _pawnIo.IsMissing;
        }

        return new Snapshot(
            cpu,
            gpus,
            config.Memory ? MemoryProbe.Read() : null,
            config.Network ? _network.Read() : null,
            config.Drives ? _drives.Read() : null,
            state,
            pawnIoMissing);
    }

    private Computer? EnsureComputer(MonitorConfig config)
    {
        if (_computer is null)
        {
            if (!_retry.IsDue(_clock.Elapsed))
            {
                return null;
            }

            try
            {
                var computer = new Computer
                {
                    IsCpuEnabled = config.Cpu,
                    IsGpuEnabled = config.Gpu,
                };
                computer.Open();
                _computer = computer;
                _retry.Succeeded();
                _lastOpenError = null;
            }
            catch (Exception ex)
            {
                _retry.Failed(_clock.Elapsed);
                if (ex.Message != _lastOpenError)
                {
                    _lastOpenError = ex.Message;
                    App.Log($"Hardware-Sensoren konnten nicht initialisiert werden, neuer Versuch folgt: {ex}");
                }

                return null;
            }
        }
        else
        {
            if (_computer.IsCpuEnabled != config.Cpu)
            {
                _computer.IsCpuEnabled = config.Cpu;
            }

            if (_computer.IsGpuEnabled != config.Gpu)
            {
                _computer.IsGpuEnabled = config.Gpu;
            }
        }

        return _computer;
    }

    private void CloseComputer()
    {
        try
        {
            _computer?.Close();
        }
        catch (Exception ex)
        {
            App.Log($"Sensoren konnten nicht geschlossen werden: {ex.Message}");
        }

        _computer = null;
    }

    private static void Update(IHardware hardware)
    {
        hardware.Update();
        foreach (var sub in hardware.SubHardware)
        {
            sub.Update();
        }

        // LibreHardwareMonitor keeps its own value history by default; we don't need it.
        foreach (var sensor in AllSensors(hardware))
        {
            if (sensor.ValuesTimeWindow != TimeSpan.Zero)
            {
                sensor.ValuesTimeWindow = TimeSpan.Zero;
            }
        }
    }

    private static CpuSnapshot ReadCpu(IHardware cpu)
    {
        var sensors = AllSensors(cpu).ToList();

        var coreLoads = sensors
            .Where(s => s.SensorType == SensorType.Load
                        && s.Name.StartsWith("CPU Core #", StringComparison.OrdinalIgnoreCase)
                        && s.Value.HasValue)
            .OrderBy(s => s.Index)
            .Select(s => (double)s.Value!.Value)
            .ToArray();

        double? load = Value(Find(sensors, SensorType.Load, "CPU Total"))
                       ?? (coreLoads.Length > 0 ? coreLoads.Average() : null);

        // Without the PawnIO driver some CPUs (Ryzen) report 0 °C and 0 W instead of no value.
        double? temperature = Positive(Find(sensors, SensorType.Temperature,
                                  "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", "Core Average", "CPU Cores"))
                              ?? Value(sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature
                                                                   && s.Value is > 0
                                                                   && !s.Name.Contains("TjMax", StringComparison.OrdinalIgnoreCase)));

        var coreClocks = sensors
            .Where(s => s.SensorType == SensorType.Clock
                        && s.Name.Contains("Core #", StringComparison.OrdinalIgnoreCase)
                        && s.Value is > 0)
            .Select(s => (double)s.Value!.Value)
            .ToList();

        double? clock = coreClocks.Count > 0 ? coreClocks.Average() : null;

        double? power = Positive(Find(sensors, SensorType.Power, "CPU Package", "Package"))
                        ?? Positive(sensors.FirstOrDefault(s => s.SensorType == SensorType.Power && s.Value is > 0));

        return new CpuSnapshot(cpu.Name.Trim(), load, temperature, clock, power, coreLoads);
    }

    private static GpuSnapshot ReadGpu(IHardware gpu)
    {
        var sensors = AllSensors(gpu).ToList();

        double? load = Value(Find(sensors, SensorType.Load, "GPU Core", "D3D 3D"));
        double? temperature = Value(Find(sensors, SensorType.Temperature, "GPU Core"))
                              ?? Value(sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value is > 0));
        double? hotSpot = Value(Find(sensors, SensorType.Temperature, "GPU Hot Spot"));
        double? coreClock = Value(Find(sensors, SensorType.Clock, "GPU Core"));
        double? memoryClock = Value(Find(sensors, SensorType.Clock, "GPU Memory"));

        double? vramUsed = Value(Find(sensors, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"));
        double? vramTotal = Value(Find(sensors, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total"));

        double? fanRpm = Value(sensors.FirstOrDefault(s => s.SensorType == SensorType.Fan && s.Value.HasValue));
        double? fanPercent = Value(sensors.FirstOrDefault(s => s.SensorType == SensorType.Control
                                                               && s.Name.Contains("Fan", StringComparison.OrdinalIgnoreCase)
                                                               && s.Value.HasValue));

        double? power = Value(Find(sensors, SensorType.Power, "GPU Package", "GPU Power", "GPU Board Power"))
                        ?? Value(sensors.FirstOrDefault(s => s.SensorType == SensorType.Power && s.Value.HasValue));

        return new GpuSnapshot(
            gpu.Identifier.ToString(),
            gpu.Name.Trim(),
            load,
            temperature,
            hotSpot,
            coreClock,
            memoryClock,
            vramUsed,
            vramTotal,
            fanRpm,
            fanPercent,
            power);
    }

    private static IEnumerable<ISensor> AllSensors(IHardware hardware) =>
        hardware.Sensors.Concat(hardware.SubHardware.SelectMany(AllSensors));

    private static ISensor? Find(List<ISensor> sensors, SensorType type, params string[] names)
    {
        foreach (var name in names)
        {
            var match = sensors.FirstOrDefault(s => s.SensorType == type
                                                    && s.Value.HasValue
                                                    && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static double? Positive(ISensor? sensor) => Value(sensor) is double value and > 0 ? value : null;

    private static double? Value(ISensor? sensor) =>
        sensor?.Value is float value && float.IsFinite(value) ? value : null;
}
