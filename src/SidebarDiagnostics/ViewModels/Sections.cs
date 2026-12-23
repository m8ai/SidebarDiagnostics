using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using SidebarDiagnostics.Models;
using SidebarDiagnostics.Monitoring;

namespace SidebarDiagnostics.ViewModels;

public static class Icons
{
    // 16×16 stroke icons.
    public static readonly Geometry Clock = Make("M8,1 A7,7 0 1 1 7.99,1 Z M8,4 V8 L10.5,9.5");
    public static readonly Geometry Cpu = Make("M4,4 H12 V12 H4 Z M6.5,6.5 H9.5 V9.5 H6.5 Z M6,1.5 V4 M10,1.5 V4 M6,12 V14.5 M10,12 V14.5 M1.5,6 H4 M1.5,10 H4 M12,6 H14.5 M12,10 H14.5");
    public static readonly Geometry Memory = Make("M1,4.5 H15 V11 H1 Z M3.5,7 H5.5 V8.5 H3.5 Z M7,7 H9 V8.5 H7 Z M10.5,7 H12.5 V8.5 H10.5 Z M3,11 V13 M5.5,11 V13 M8,11 V13 M10.5,11 V13 M13,11 V13");
    public static readonly Geometry Gpu = Make("M1,3.5 H15 V11.5 H1 Z M6,5.5 A2,2 0 1 1 5.99,5.5 Z M11,5.5 A2,2 0 1 1 10.99,5.5 Z M3,11.5 V14 H9 V11.5");
    public static readonly Geometry Network = Make("M5,14 V2 M2,5 L5,2 L8,5 M11,2 V14 M8,11 L11,14 L14,11");
    public static readonly Geometry Drives = Make("M1,9 H15 V14 H1 Z M2.5,9 L4.5,3 H11.5 L13.5,9 M11,11.5 H12.5");

    private static Geometry Make(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }
}

public abstract class SectionViewModel : ObservableObject
{
    private string? _subtitle;

    protected SectionViewModel(string title, Geometry icon, SolidColorBrush accent)
    {
        Title = title;
        Icon = icon;
        Accent = accent;
    }

    public string Title { get; }

    public Geometry Icon { get; }

    public SolidColorBrush Accent { get; }

    public string? Subtitle
    {
        get => _subtitle;
        protected set => Set(ref _subtitle, value);
    }

    public ObservableCollection<SidebarItem> Items { get; } = [];

    public virtual void ApplySettings(AppSettings settings)
    {
        foreach (var metric in Items.OfType<MetricItem>())
        {
            metric.ResizeHistory(settings.HistoryLength);
        }
    }

    protected static Severity TemperatureSeverity(double? celsius, double warning, double critical)
    {
        if (celsius is not double c)
        {
            return Severity.Normal;
        }

        return c >= critical ? Severity.Critical : c >= warning ? Severity.Warning : Severity.Normal;
    }

    protected static double? ToDisplay(double? celsius, AppSettings settings) =>
        celsius is double c ? Format.ToDisplayTemperature(c, settings.UseFahrenheit) : null;
}

public sealed class ClockSection : SectionViewModel
{
    private string _timeText = "";
    private string _dateText = "";

    public ClockSection()
        : base("Uhrzeit", Icons.Clock, Palette.Clock)
    {
    }

    public string TimeText
    {
        get => _timeText;
        private set => Set(ref _timeText, value);
    }

    public string DateText
    {
        get => _dateText;
        private set => Set(ref _dateText, value);
    }

    public void Tick(DateTime now, bool showSeconds)
    {
        var culture = CultureInfo.CurrentCulture;
        TimeText = now.ToString(showSeconds ? culture.DateTimeFormat.LongTimePattern : culture.DateTimeFormat.ShortTimePattern, culture);
        DateText = now.ToString("dddd, d. MMMM", culture);
    }
}

public sealed class CpuSection : SectionViewModel
{
    private readonly MetricItem _load;
    private readonly MetricItem _temperature;
    private readonly MetricItem _clock;
    private readonly MetricItem _power;
    private readonly CoreLoadsItem _cores;
    private readonly HintItem _hint = new();

    public CpuSection(int historyLength)
        : base("CPU", Icons.Cpu, Palette.Cpu)
    {
        _load = new MetricItem("Auslastung", Accent, true, historyLength) { GraphMaximum = 100 };
        _temperature = new MetricItem("Temperatur", Accent, true, historyLength) { GraphMinimum = double.NaN, GraphMinimumRange = 10 };
        _clock = new MetricItem("Takt", Accent, false, historyLength);
        _power = new MetricItem("Leistung", Accent, false, historyLength);
        _cores = new CoreLoadsItem(Accent);
        Items.Add(_load);
        Items.Add(_cores);
        Items.Add(_temperature);
        Items.Add(_clock);
        Items.Add(_power);
        Items.Add(_hint);
        Subtitle = "Sensoren werden geladen …";
    }

    public void Update(CpuSnapshot? cpu, SensorState state, bool pawnIoMissing, AppSettings settings)
    {
        if (state == SensorState.Loading)
        {
            return;
        }

        if (cpu is null)
        {
            // Don't leave old readings standing as if they were current.
            _load.Update(null, Format.Missing);
            _cores.Update([], false);
            _temperature.Update(null, Format.Missing);
            _clock.Update(null, Format.Missing);
            _power.Update(null, Format.Missing);

            if (state == SensorState.Failed)
            {
                Subtitle = SensorHints.FailedTitle;
                _hint.Show(SensorHints.FailedText);
            }
            else
            {
                Subtitle = "Keine Sensordaten verfügbar";
                _hint.Hide();
            }

            return;
        }

        Subtitle = cpu.Name;
        if (pawnIoMissing && settings.ShowPawnIoHint)
        {
            _hint.Show(
                "PawnIO ist nicht installiert. Ohne diesen Treiber fehlen Temperatur, Takt und Leistung der CPU.",
                "pawnio.eu öffnen",
                "https://pawnio.eu/");
        }
        else
        {
            _hint.Hide();
        }

        _load.Update(cpu.Load, Format.Percent(cpu.Load));
        _cores.Update(cpu.CoreLoads, settings.ShowCoreLoads);
        _temperature.Update(
            ToDisplay(cpu.Temperature, settings),
            Format.Temperature(cpu.Temperature, settings.UseFahrenheit),
            severity: TemperatureSeverity(cpu.Temperature, settings.CpuTempWarning, settings.CpuTempCritical));
        _clock.Update(cpu.ClockMhz, Format.Clock(cpu.ClockMhz));
        _power.Update(cpu.PowerWatts, Format.Power(cpu.PowerWatts));
    }
}

internal static class SensorHints
{
    public const string FailedTitle = "Sensoren nicht verfügbar";

    public const string FailedText =
        "Die Hardware-Sensoren ließen sich nicht starten. Die App versucht es automatisch weiter. Details stehen in log.txt.";
}

/// <summary>Stands in for the GPU cards while the sensors cannot be opened.</summary>
public sealed class GpuUnavailableSection : SectionViewModel
{
    public GpuUnavailableSection()
        : base("GPU", Icons.Gpu, Palette.Gpu)
    {
        var hint = new HintItem();
        hint.Show(SensorHints.FailedText);
        Items.Add(hint);
        Subtitle = SensorHints.FailedTitle;
    }
}

public sealed class MemorySection : SectionViewModel
{
    private readonly MetricItem _load;

    public MemorySection(int historyLength)
        : base("RAM", Icons.Memory, Palette.Memory)
    {
        _load = new MetricItem("Belegt", Accent, true, historyLength) { GraphMaximum = 100 };
        Items.Add(_load);
    }

    public void Update(MemorySnapshot? memory)
    {
        if (memory is null)
        {
            return;
        }

        double percent = memory.LoadPercent;
        var severity = percent >= 97 ? Severity.Critical : percent >= 90 ? Severity.Warning : Severity.Normal;
        _load.Update(
            percent,
            Format.Percent(percent),
            $"{Format.Bytes(memory.UsedBytes)} von {Format.Bytes(memory.TotalBytes)}",
            severity);
    }
}

public sealed class GpuSection : SectionViewModel
{
    private readonly MetricItem _load;
    private readonly MetricItem _temperature;
    private readonly MetricItem _vram;
    private readonly MetricItem _clock;
    private readonly MetricItem _memoryClock;
    private readonly MetricItem _fan;
    private readonly MetricItem _power;

    public GpuSection(string id, string name, int historyLength)
        : base("GPU", Icons.Gpu, Palette.Gpu)
    {
        Id = id;
        Subtitle = name;
        _load = new MetricItem("Auslastung", Accent, true, historyLength) { GraphMaximum = 100 };
        _temperature = new MetricItem("Temperatur", Accent, true, historyLength) { GraphMinimum = double.NaN, GraphMinimumRange = 10 };
        _vram = new MetricItem("VRAM", Accent, true, historyLength) { GraphMaximum = 100 };
        _clock = new MetricItem("Kerntakt", Accent, false, historyLength);
        _memoryClock = new MetricItem("Speichertakt", Accent, false, historyLength);
        _fan = new MetricItem("Lüfter", Accent, false, historyLength);
        _power = new MetricItem("Leistung", Accent, false, historyLength);
        Items.Add(_load);
        Items.Add(_temperature);
        Items.Add(_vram);
        Items.Add(_clock);
        Items.Add(_memoryClock);
        Items.Add(_fan);
        Items.Add(_power);
    }

    public string Id { get; }

    public void Update(GpuSnapshot gpu, AppSettings settings)
    {
        Subtitle = gpu.Name;
        _load.Update(gpu.Load, Format.Percent(gpu.Load));

        string? hotSpot = gpu.HotSpot is double h ? $"Hotspot {Format.Temperature(h, settings.UseFahrenheit)}" : null;
        _temperature.Update(
            ToDisplay(gpu.Temperature, settings),
            Format.Temperature(gpu.Temperature, settings.UseFahrenheit),
            hotSpot,
            TemperatureSeverity(gpu.Temperature, settings.GpuTempWarning, settings.GpuTempCritical));

        if (gpu.VramUsedMb is double used && gpu.VramTotalMb is double total && total > 0)
        {
            double percent = used / total * 100;
            const double mb = 1024 * 1024;
            _vram.Update(percent, Format.Percent(percent), $"{Format.Bytes(used * mb)} von {Format.Bytes(total * mb)}");
        }
        else
        {
            _vram.Update(null, Format.Missing);
        }

        _clock.Update(gpu.CoreClockMhz, Format.Clock(gpu.CoreClockMhz));
        _memoryClock.Update(gpu.MemoryClockMhz, Format.Clock(gpu.MemoryClockMhz));

        double? fanValue = gpu.FanRpm ?? gpu.FanPercent;
        string fanText = (gpu.FanRpm, gpu.FanPercent) switch
        {
            (double rpm, double pct) => $"{Format.Rpm(rpm)} · {Format.Percent(pct)}",
            (double rpm, null) => Format.Rpm(rpm),
            (null, double pct) => Format.Percent(pct),
            _ => Format.Missing,
        };
        _fan.Update(fanValue, fanText);

        _power.Update(gpu.PowerWatts, Format.Power(gpu.PowerWatts));
    }
}

public sealed class NetworkSection : SectionViewModel
{
    // 1 Mbit/s: keeps idle noise from filling the whole graph.
    private const double MinimumRangeBytes = 125_000;

    private readonly MetricItem _download;
    private readonly MetricItem _upload;

    public NetworkSection(int historyLength)
        : base("Netzwerk", Icons.Network, Palette.Network)
    {
        _download = new MetricItem("Download", Palette.Network, true, historyLength) { GraphMinimumRange = MinimumRangeBytes };
        _upload = new MetricItem("Upload", Palette.NetworkUp, true, historyLength) { GraphMinimumRange = MinimumRangeBytes };
        Items.Add(_download);
        Items.Add(_upload);
    }

    public void Update(NetworkSnapshot? network)
    {
        if (network is null)
        {
            return;
        }

        _download.Update(network.DownloadBytesPerSec, Format.BitRate(network.DownloadBytesPerSec));
        _upload.Update(network.UploadBytesPerSec, Format.BitRate(network.UploadBytesPerSec));
    }
}

public sealed class DrivesSection : SectionViewModel
{
    private readonly Dictionary<string, BarItem> _drives = new(StringComparer.OrdinalIgnoreCase);

    public DrivesSection()
        : base("Laufwerke", Icons.Drives, Palette.Drives)
    {
    }

    public void Update(IReadOnlyList<DriveSnapshot>? drives)
    {
        if (drives is null)
        {
            return;
        }

        var current = drives.Select(d => d.Name).ToList();
        if (!current.SequenceEqual(_drives.Keys))
        {
            _drives.Clear();
            Items.Clear();
            foreach (var drive in drives)
            {
                string label = string.IsNullOrWhiteSpace(drive.Label) ? drive.Name : $"{drive.Name}  {drive.Label}";
                var item = new BarItem(label, Accent);
                _drives[drive.Name] = item;
                Items.Add(item);
            }
        }

        foreach (var drive in drives)
        {
            double freeFraction = drive.TotalBytes > 0 ? drive.FreeBytes / (double)drive.TotalBytes : 1;
            var severity = freeFraction < 0.05 ? Severity.Critical : freeFraction < 0.10 ? Severity.Warning : Severity.Normal;
            _drives[drive.Name].Update(
                drive.UsedFraction,
                Format.Percent(drive.UsedFraction * 100),
                $"{Format.Bytes(drive.FreeBytes)} frei von {Format.Bytes(drive.TotalBytes)}",
                severity);
        }
    }
}
