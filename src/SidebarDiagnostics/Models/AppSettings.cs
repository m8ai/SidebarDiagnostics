using System.Text.Json.Serialization;

namespace SidebarDiagnostics.Models;

public enum DockEdge
{
    Left,
    Right,
}

public static class SectionKeys
{
    public const string Clock = "clock";
    public const string Cpu = "cpu";
    public const string Memory = "memory";
    public const string Gpu = "gpu";
    public const string Network = "network";
    public const string Drives = "drives";

    public static readonly string[] All = [Clock, Cpu, Memory, Gpu, Network, Drives];

    public static string DisplayName(string key) => key switch
    {
        Clock => "Uhrzeit",
        Cpu => "Prozessor (CPU)",
        Memory => "Arbeitsspeicher (RAM)",
        Gpu => "Grafikkarte (GPU)",
        Network => "Netzwerk",
        Drives => "Laufwerke",
        _ => key,
    };
}

public sealed class SectionSetting
{
    public string Key { get; set; } = "";

    public bool Enabled { get; set; } = true;

    [JsonIgnore]
    public string DisplayName => SectionKeys.DisplayName(Key);
}

public sealed class AppSettings
{
    public DockEdge Edge { get; set; } = DockEdge.Right;

    /// <summary>Device name of the monitor (e.g. \\.\DISPLAY1). Null means primary monitor.</summary>
    public string? MonitorDeviceName { get; set; }

    /// <summary>Width in device-independent pixels.</summary>
    public double Width { get; set; } = 250;

    public int UpdateIntervalMs { get; set; } = 1000;

    /// <summary>Number of samples kept for the history graphs.</summary>
    public int HistoryLength { get; set; } = 60;

    public double BackgroundOpacity { get; set; } = 0.82;

    public bool AlwaysOnTop { get; set; } = true;

    public bool ReserveScreenSpace { get; set; } = true;

    public bool ClickThrough { get; set; }

    public bool ShowSeconds { get; set; } = true;

    public bool UseFahrenheit { get; set; }

    public bool ShowCoreLoads { get; set; } = true;

    /// <summary>Show a hint in the CPU card while the PawnIO driver is missing.</summary>
    public bool ShowPawnIoHint { get; set; } = true;

    public double CpuTempWarning { get; set; } = 75;

    public double CpuTempCritical { get; set; } = 90;

    public double GpuTempWarning { get; set; } = 75;

    public double GpuTempCritical { get; set; } = 85;

    public List<SectionSetting> Sections { get; set; } = DefaultSections();

    public bool IsEnabled(string key) => Sections.Any(s => s.Key == key && s.Enabled);

    public static List<SectionSetting> DefaultSections() =>
        SectionKeys.All.Select(k => new SectionSetting { Key = k, Enabled = true }).ToList();

    /// <summary>Repairs values coming from an old or hand-edited settings file.</summary>
    public void Normalize()
    {
        Width = Math.Clamp(Width, 160, 600);
        UpdateIntervalMs = Math.Clamp(UpdateIntervalMs, 250, 10_000);
        HistoryLength = Math.Clamp(HistoryLength, 10, 600);
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0.0, 1.0);

        var known = new HashSet<string>(SectionKeys.All);
        var seen = new HashSet<string>();
        Sections = (Sections ?? [])
            .Where(s => s is not null && known.Contains(s.Key) && seen.Add(s.Key))
            .ToList();
        foreach (var key in SectionKeys.All.Where(k => !seen.Contains(k)))
        {
            Sections.Add(new SectionSetting { Key = key, Enabled = true });
        }
    }

    public AppSettings Clone()
    {
        var clone = (AppSettings)MemberwiseClone();
        clone.Sections = Sections.Select(s => new SectionSetting { Key = s.Key, Enabled = s.Enabled }).ToList();
        return clone;
    }
}
