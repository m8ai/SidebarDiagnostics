using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace SidebarDiagnostics.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Fixed-size ring buffer of samples, oldest first. NaN marks a missing sample.</summary>
public sealed class HistoryBuffer
{
    private double[] _items;
    private int _start;

    public HistoryBuffer(int capacity) => _items = new double[Math.Max(2, capacity)];

    public int Capacity => _items.Length;

    public int Count { get; private set; }

    public double this[int index] => _items[(_start + index) % _items.Length];

    public void Add(double value)
    {
        if (Count < _items.Length)
        {
            _items[(_start + Count) % _items.Length] = value;
            Count++;
        }
        else
        {
            _items[_start] = value;
            _start = (_start + 1) % _items.Length;
        }
    }

    public void Resize(int capacity)
    {
        capacity = Math.Max(2, capacity);
        if (capacity == _items.Length)
        {
            return;
        }

        int keep = Math.Min(Count, capacity);
        var items = new double[capacity];
        for (int i = 0; i < keep; i++)
        {
            items[i] = this[Count - keep + i];
        }

        _items = items;
        _start = 0;
        Count = keep;
    }
}

public enum Severity
{
    Normal,
    Warning,
    Critical,
}

public static class Palette
{
    public static readonly SolidColorBrush Clock = Freeze(0xE6, 0xE8, 0xEE);
    public static readonly SolidColorBrush Cpu = Freeze(0x4F, 0x8E, 0xF7);
    public static readonly SolidColorBrush Memory = Freeze(0xA7, 0x74, 0xF2);
    public static readonly SolidColorBrush Gpu = Freeze(0x3C, 0xCB, 0x8A);
    public static readonly SolidColorBrush Network = Freeze(0xF5, 0xA5, 0x24);
    public static readonly SolidColorBrush NetworkUp = Freeze(0xF2, 0x7A, 0x4A);
    public static readonly SolidColorBrush Drives = Freeze(0x38, 0xC4, 0xD8);
    public static readonly SolidColorBrush Text = Freeze(0xF2, 0xF3, 0xF5);
    public static readonly SolidColorBrush Warning = Freeze(0xF5, 0xC5, 0x18);
    public static readonly SolidColorBrush Critical = Freeze(0xF2, 0x5F, 0x5C);

    public static SolidColorBrush ForSeverity(Severity severity, SolidColorBrush normal) => severity switch
    {
        Severity.Warning => Warning,
        Severity.Critical => Critical,
        _ => normal,
    };

    private static SolidColorBrush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public static class Format
{
    public const string Missing = "–";

    private static CultureInfo Culture => CultureInfo.CurrentCulture;

    public static string Percent(double? value) =>
        value is double v ? v.ToString("0", Culture) + " %" : Missing;

    public static string Temperature(double? celsius, bool fahrenheit)
    {
        if (celsius is not double c)
        {
            return Missing;
        }

        return fahrenheit
            ? (c * 9 / 5 + 32).ToString("0", Culture) + " °F"
            : c.ToString("0", Culture) + " °C";
    }

    public static string Clock(double? mhz)
    {
        if (mhz is not double v)
        {
            return Missing;
        }

        return v >= 1000
            ? (v / 1000).ToString("0.00", Culture) + " GHz"
            : v.ToString("0", Culture) + " MHz";
    }

    public static string Power(double? watts) =>
        watts is double w ? w.ToString(w < 10 ? "0.0" : "0", Culture) + " W" : Missing;

    public static string Rpm(double? rpm) =>
        rpm is double r ? r.ToString("N0", Culture) + " U/min" : Missing;

    public static string Bytes(double bytes)
    {
        const double kb = 1024, mb = kb * 1024, gb = mb * 1024, tb = gb * 1024;
        return bytes switch
        {
            >= tb => (bytes / tb).ToString("0.0#", Culture) + " TB",
            >= gb => (bytes / gb).ToString(bytes >= 100 * gb ? "0" : "0.0", Culture) + " GB",
            >= mb => (bytes / mb).ToString("0", Culture) + " MB",
            _ => (bytes / kb).ToString("0", Culture) + " KB",
        };
    }

    /// <summary>Formats a throughput given in bytes per second as bits per second.</summary>
    public static string BitRate(double bytesPerSecond)
    {
        double bits = bytesPerSecond * 8;
        return bits switch
        {
            >= 1e9 => (bits / 1e9).ToString("0.00", Culture) + " Gbit/s",
            >= 1e6 => (bits / 1e6).ToString(bits >= 1e8 ? "0" : "0.0", Culture) + " Mbit/s",
            >= 1e3 => (bits / 1e3).ToString("0", Culture) + " kbit/s",
            _ => bits.ToString("0", Culture) + " bit/s",
        };
    }

    public static double ToDisplayTemperature(double celsius, bool fahrenheit) =>
        fahrenheit ? celsius * 9 / 5 + 32 : celsius;
}
