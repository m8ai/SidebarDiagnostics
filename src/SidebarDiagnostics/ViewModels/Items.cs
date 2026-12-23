using System.Windows.Input;
using System.Windows.Media;
using SidebarDiagnostics.Services;

namespace SidebarDiagnostics.ViewModels;

/// <summary>A row inside a section card.</summary>
public abstract class SidebarItem : ObservableObject
{
    private bool _isAvailable;

    /// <summary>Rows stay hidden until their sensor has delivered at least one value.</summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        protected set => Set(ref _isAvailable, value);
    }

    public void Hide() => IsAvailable = false;
}

/// <summary>Label + value, optionally with a history graph underneath.</summary>
public sealed class MetricItem : SidebarItem
{
    private string _valueText = Format.Missing;
    private string? _detail;
    private Severity _severity;
    private int _revision;

    public MetricItem(string label, SolidColorBrush accent, bool showGraph, int historyLength)
    {
        Label = label;
        Accent = accent;
        ShowGraph = showGraph;
        History = new HistoryBuffer(historyLength);
    }

    public string Label { get; }

    public SolidColorBrush Accent { get; }

    public bool ShowGraph { get; }

    public HistoryBuffer History { get; }

    /// <summary>Fixed lower bound of the graph; NaN = automatic.</summary>
    public double GraphMinimum { get; init; } = 0;

    /// <summary>Fixed upper bound of the graph; NaN = automatic.</summary>
    public double GraphMaximum { get; init; } = double.NaN;

    /// <summary>Smallest span shown when the graph scales automatically.</summary>
    public double GraphMinimumRange { get; init; } = 1;

    public string ValueText
    {
        get => _valueText;
        private set => Set(ref _valueText, value);
    }

    public string? Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    public Severity Severity
    {
        get => _severity;
        private set
        {
            if (Set(ref _severity, value))
            {
                OnPropertyChanged(nameof(ValueBrush));
                OnPropertyChanged(nameof(GraphBrush));
            }
        }
    }

    public SolidColorBrush ValueBrush => Palette.ForSeverity(Severity, Palette.Text);

    public SolidColorBrush GraphBrush => Palette.ForSeverity(Severity, Accent);

    /// <summary>Incremented on each new sample so the graph knows when to redraw.</summary>
    public int Revision
    {
        get => _revision;
        private set => Set(ref _revision, value);
    }

    public void Update(double? value, string text, string? detail = null, Severity severity = Severity.Normal)
    {
        if (value.HasValue)
        {
            IsAvailable = true;
        }

        ValueText = text;
        Detail = detail;
        Severity = severity;

        if (ShowGraph)
        {
            History.Add(value ?? double.NaN);
            Revision++;
        }
    }

    public void ResizeHistory(int length)
    {
        History.Resize(length);
        Revision++;
    }
}

/// <summary>Label + value with a horizontal fill bar (used for drives).</summary>
public sealed class BarItem : SidebarItem
{
    private string _valueText = Format.Missing;
    private string? _detail;
    private double _fraction;
    private Severity _severity;

    public BarItem(string label, SolidColorBrush accent)
    {
        Label = label;
        Accent = accent;
    }

    public string Label { get; }

    public SolidColorBrush Accent { get; }

    public string ValueText
    {
        get => _valueText;
        private set => Set(ref _valueText, value);
    }

    public string? Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    public double Fraction
    {
        get => _fraction;
        private set => Set(ref _fraction, value);
    }

    public Severity Severity
    {
        get => _severity;
        private set
        {
            if (Set(ref _severity, value))
            {
                OnPropertyChanged(nameof(BarBrush));
            }
        }
    }

    public SolidColorBrush BarBrush => Palette.ForSeverity(Severity, Accent);

    public void Update(double fraction, string text, string? detail, Severity severity)
    {
        IsAvailable = true;
        Fraction = Math.Clamp(fraction, 0, 1);
        ValueText = text;
        Detail = detail;
        Severity = severity;
    }
}

/// <summary>A message inside a section card, optionally with a link.</summary>
public sealed class HintItem : SidebarItem
{
    private string? _text;
    private string? _linkText;
    private string? _url;

    public HintItem() => OpenLink = new LinkCommand(this);

    public string? Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    public string? LinkText
    {
        get => _linkText;
        private set => Set(ref _linkText, value);
    }

    public ICommand OpenLink { get; }

    public void Show(string text, string? linkText = null, string? url = null)
    {
        Text = text;
        LinkText = linkText;
        _url = url;
        IsAvailable = true;
    }

    private sealed class LinkCommand(HintItem owner) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            if (owner._url is string url)
            {
                Shell.Open(url);
            }
        }
    }
}

/// <summary>Small vertical bars, one per logical core.</summary>
public sealed class CoreLoadsItem : SidebarItem
{
    private double[] _loads = [];
    private int _revision;

    public CoreLoadsItem(SolidColorBrush accent) => Accent = accent;

    public SolidColorBrush Accent { get; }

    public double[] Loads
    {
        get => _loads;
        private set => Set(ref _loads, value);
    }

    public int Revision
    {
        get => _revision;
        private set => Set(ref _revision, value);
    }

    public void Update(double[] loads, bool visible)
    {
        IsAvailable = visible && loads.Length > 0;
        Loads = loads;
        Revision++;
    }
}
