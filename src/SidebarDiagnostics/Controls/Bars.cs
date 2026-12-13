using System.Windows;
using System.Windows.Media;

namespace SidebarDiagnostics.Controls;

/// <summary>One thin vertical bar per logical core, height = load.</summary>
public sealed class CoreBars : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(CoreBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(CoreBars),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(CoreBars),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Track = FrozenBrush(0x1F, 0xFF, 0xFF, 0xFF);

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values;
        double width = ActualWidth;
        double height = ActualHeight;
        if (values is null || values.Count == 0 || width <= 0 || height <= 0)
        {
            return;
        }

        int count = values.Count;
        double gap = count > 24 ? 1.5 : 3;
        double barWidth = Math.Max(1, (width - gap * (count - 1)) / count);
        double radius = Math.Min(1.5, barWidth / 2);

        for (int i = 0; i < count; i++)
        {
            double x = i * (barWidth + gap);
            dc.DrawRoundedRectangle(Track, null, new Rect(x, 0, barWidth, height), radius, radius);

            double fraction = Math.Clamp(values[i] / 100.0, 0, 1);
            double barHeight = Math.Max(fraction * height, 1);
            dc.DrawRoundedRectangle(Fill, null, new Rect(x, height - barHeight, barWidth, barHeight), radius, radius);
        }
    }

    internal static Brush FrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Rounded horizontal fill bar for a 0…1 value.</summary>
public sealed class FractionBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(FractionBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(FractionBar),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Track = CoreBars.FrozenBrush(0x1F, 0xFF, 0xFF, 0xFF);

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        double radius = height / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, width, height), radius, radius);

        double fill = Math.Clamp(Value, 0, 1) * width;
        if (fill > 0)
        {
            dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Max(fill, height), height), radius, radius);
        }
    }
}
