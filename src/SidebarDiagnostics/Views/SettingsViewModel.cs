using System.Collections.ObjectModel;
using SidebarDiagnostics.Models;
using Screen = System.Windows.Forms.Screen;

namespace SidebarDiagnostics.Views;

public sealed record Option<T>(T Value, string Label);

/// <summary>Editable copy of the settings for the settings window.</summary>
public sealed class SettingsViewModel
{
    public SettingsViewModel(AppSettings settings, bool autostart)
    {
        Settings = settings;
        Autostart = autostart;
        Sections = new ObservableCollection<SectionSetting>(settings.Sections);

        Monitors.Add(new Option<string>("", "Hauptbildschirm"));
        var screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            string primary = s.Primary ? " · Hauptbildschirm" : "";
            Monitors.Add(new Option<string>(s.DeviceName, $"Bildschirm {i + 1} ({s.Bounds.Width} × {s.Bounds.Height}){primary}"));
        }

        if (!string.IsNullOrEmpty(settings.MonitorDeviceName) && Monitors.All(m => m.Value != settings.MonitorDeviceName))
        {
            Monitors.Add(new Option<string>(settings.MonitorDeviceName, $"{settings.MonitorDeviceName} (nicht verbunden)"));
        }
    }

    public AppSettings Settings { get; }

    public bool Autostart { get; set; }

    public ObservableCollection<SectionSetting> Sections { get; }

    public List<Option<string>> Monitors { get; } = [];

    public List<Option<DockEdge>> Edges { get; } =
    [
        new(DockEdge.Left, "Links"),
        new(DockEdge.Right, "Rechts"),
    ];

    public List<Option<int>> Intervals { get; } =
    [
        new(500, "0,5 Sekunden"),
        new(1000, "1 Sekunde"),
        new(2000, "2 Sekunden"),
        new(5000, "5 Sekunden"),
    ];

    public List<Option<int>> HistoryLengths { get; } =
    [
        new(30, "30 Messpunkte"),
        new(60, "60 Messpunkte"),
        new(120, "120 Messpunkte"),
        new(300, "300 Messpunkte"),
    ];

    public List<Option<bool>> TemperatureUnits { get; } =
    [
        new(false, "Celsius (°C)"),
        new(true, "Fahrenheit (°F)"),
    ];

    public string MonitorChoice
    {
        get => Settings.MonitorDeviceName ?? "";
        set => Settings.MonitorDeviceName = string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Opacity in percent for the slider.</summary>
    public double OpacityPercent
    {
        get => Math.Round(Settings.BackgroundOpacity * 100);
        set => Settings.BackgroundOpacity = value / 100.0;
    }

    public AppSettings Build()
    {
        Settings.Sections = Sections.ToList();
        Settings.Normalize();
        return Settings;
    }
}
