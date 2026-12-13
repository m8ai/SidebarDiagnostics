using System.Windows;
using System.Windows.Media;
using SidebarDiagnostics.ViewModels;

namespace SidebarDiagnostics.Controls;

/// <summary>
/// Lightweight history graph: a line with a soft gradient fill underneath.
/// New samples enter on the right; the graph is drawn directly in OnRender (no visual tree).
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(HistoryBuffer), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(Sparkline),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(SolidColorBrush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender, OnStrokeChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinimumRangeProperty = DependencyProperty.Register(
        nameof(MinimumRange), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen GridPen = CreateGridPen();

    private Pen? _linePen;
    private Brush? _fill;

    public HistoryBuffer? Data
    {
        get => (HistoryBuffer?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public SolidColorBrush Stroke
    {
        get => (SolidColorBrush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Lower bound of the value axis; NaN = automatic.</summary>
    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>Upper bound of the value axis; NaN = automatic.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Smallest span of the value axis when scaling automatically.</summary>
    public double MinimumRange
    {
        get => (double)GetValue(MinimumRangeProperty);
        set => SetValue(MinimumRangeProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        dc.DrawLine(GridPen, new Point(0, height - 0.5), new Point(width, height - 0.5));

        var data = Data;
        if (data is null || data.Count < 2)
        {
            return;
        }

        (double min, double max) = GetRange(data);
        double step = width / (data.Capacity - 1);
        double offset = width - (data.Count - 1) * step;
        const double topPadding = 2;
        double usable = height - topPadding - 1;

        double Y(double value) => height - 1 - Math.Clamp((value - min) / (max - min), 0, 1) * usable;

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var lineCtx = line.Open())
        using (var areaCtx = area.Open())
        {
            bool inSegment = false;
            double segmentStartX = 0;
            double lastX = 0;

            for (int i = 0; i < data.Count; i++)
            {
                double value = data[i];
                double x = offset + i * step;

                if (double.IsNaN(value))
                {
                    if (inSegment)
                    {
                        CloseArea(areaCtx, lastX, segmentStartX, height);
                        inSegment = false;
                    }

                    continue;
                }

                var point = new Point(x, Y(value));
                if (!inSegment)
                {
                    lineCtx.BeginFigure(point, false, false);
                    areaCtx.BeginFigure(new Point(x, height), true, true);
                    areaCtx.LineTo(point, false, false);
                    segmentStartX = x;
                    inSegment = true;
                }
                else
                {
                    lineCtx.LineTo(point, true, true);
                    areaCtx.LineTo(point, false, false);
                }

                lastX = x;
            }

            if (inSegment)
            {
                CloseArea(areaCtx, lastX, segmentStartX, height);
            }
        }

        line.Freeze();
        area.Freeze();

        EnsureBrushes();
        dc.DrawGeometry(_fill, null, area);
        dc.DrawGeometry(null, _linePen, line);
    }

    private static void CloseArea(StreamGeometryContext ctx, double lastX, double startX, double height)
    {
        ctx.LineTo(new Point(lastX, height), false, false);
        ctx.LineTo(new Point(startX, height), false, false);
    }

    private (double Min, double Max) GetRange(HistoryBuffer data)
    {
        double lo = double.MaxValue;
        double hi = double.MinValue;
        for (int i = 0; i < data.Count; i++)
        {
            double v = data[i];
            if (!double.IsNaN(v))
            {
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
        }

        if (lo > hi)
        {
            lo = 0;
            hi = 1;
        }

        double min = double.IsNaN(Minimum) ? lo : Minimum;
        double max = double.IsNaN(Maximum) ? hi : Maximum;
        double range = Math.Max(MinimumRange, 1e-9);

        if (max - min < range)
        {
            if (double.IsNaN(Maximum) && double.IsNaN(Minimum))
            {
                double center = (lo + hi) / 2;
                min = center - range / 2;
                max = center + range / 2;
            }
            else if (double.IsNaN(Maximum))
            {
                max = min + range;
            }
            else
            {
                min = max - range;
            }
        }
        else if (double.IsNaN(Maximum))
        {
            // A little headroom so peaks don't touch the top edge.
            max += (max - min) * 0.1;
        }

        return (min, max);
    }

    private void EnsureBrushes()
    {
        if (_linePen is not null && _fill is not null)
        {
            return;
        }

        var color = Stroke.Color;

        var stroke = new SolidColorBrush(color);
        stroke.Freeze();
        _linePen = new Pen(stroke, 1.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        _linePen.Freeze();

        var fill = new LinearGradientBrush(
            Color.FromArgb(0x60, color.R, color.G, color.B),
            Color.FromArgb(0x00, color.R, color.G, color.B),
            90);
        fill.Freeze();
        _fill = fill;
    }

    private static void OnStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var sparkline = (Sparkline)d;
        sparkline._linePen = null;
        sparkline._fill = null;
    }

    private static Pen CreateGridPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1);
        pen.Freeze();
        return pen;
    }
}
