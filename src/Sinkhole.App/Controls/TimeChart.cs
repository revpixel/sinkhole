using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Sinkhole.App.Controls;

/// <param name="Values">One per time.</param>
public sealed record ChartSeries(string Name, Brush Brush, IReadOnlyList<long> Values);

public sealed record ChartData(IReadOnlyList<DateTimeOffset> Times, IReadOnlyList<ChartSeries> Series);

/// <summary>
/// Stacked areas over time, first series at the bottom. Point at it, or focus it and use the arrow keys, to read the
/// values of one slot.
/// </summary>
public sealed class TimeChart : FrameworkElement
{
    private const double LeftGutter = 40, BottomGutter = 20, TopGutter = 6, RightGutter = 4;

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(ChartData),
        typeof(TimeChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((TimeChart)d).OnData()));

    public ChartData? Data { get => (ChartData?)GetValue(DataProperty); set => SetValue(DataProperty, value); }

    private readonly Brush _text, _muted, _line, _card, _raised, _edge;
    private readonly Typeface _mono, _monoBold;
    private int? _slot;

    public TimeChart()
    {
        Focusable = true;
        var app = Application.Current;
        Brush Find(string key) => (Brush)app.FindResource(key);
        (_text, _muted, _line, _card, _raised, _edge) = (Find("Text"), Find("Muted"), Find("Line"), Find("CardFill"), Find("Raised"), Find("LineStrong"));
        var family = (FontFamily)app.FindResource("Mono");
        _mono = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        _monoBold = new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        FocusVisualStyle = (Style)app.FindResource("FocusRing");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(TimeChart chart) : FrameworkElementAutomationPeer(chart)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(TimeChart);
    }

    private void OnData()
    {
        if (_slot >= (Data?.Times.Count ?? 0)) _slot = null;
        Describe();
    }

    /// <summary>Keeps what a screen reader says in step with the chart.</summary>
    private void Describe()
    {
        if (Data is not { Times.Count: > 0 } data) return;
        var text = _slot is { } i
            ? $"{data.Times[i]:t}: " + string.Join(", ", data.Series.Select(s => $"{s.Name} {s.Values[i]:N0}"))
            : "Last 24 hours: " + string.Join(", ", data.Series.Select(s => $"{s.Name} {s.Values.Sum():N0}"));
        AutomationProperties.SetHelpText(this, text);
    }

    private Rect Plot => new(LeftGutter, TopGutter, Math.Max(1, ActualWidth - LeftGutter - RightGutter), Math.Max(1, ActualHeight - TopGutter - BottomGutter));

    private void Select(int? slot)
    {
        if (_slot == slot) return;
        _slot = slot;
        Describe();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Data is not { Times.Count: > 0 } data) return;
        var x = (e.GetPosition(this).X - Plot.Left) / Plot.Width;
        Select((int)Math.Round(Math.Clamp(x, 0, 1) * (data.Times.Count - 1)));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Select(null);
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => Select(null);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Data is not { Times.Count: > 0 } data || e.Key is not (Key.Left or Key.Right)) return;
        Select(Math.Clamp((_slot ?? data.Times.Count) + (e.Key == Key.Left ? -1 : 1), 0, data.Times.Count - 1));
        e.Handled = true;
    }

    private FormattedText Text(string text, double size, Brush brush, bool bold = false) => new(text, CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight, bold ? _monoBold : _mono, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        // Without this, the mouse only counts where something is drawn.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var plot = Plot;
        if (Data is not { Times.Count: > 1, Series.Count: > 0 } data)
        {
            var empty = Text("no queries yet", 12, _muted);
            dc.DrawText(empty, new Point((ActualWidth - empty.Width) / 2, (ActualHeight - empty.Height) / 2));
            return;
        }

        var count = data.Times.Count;
        var tops = new double[data.Series.Count + 1][];
        tops[0] = new double[count];
        for (var s = 0; s < data.Series.Count; s++)
            tops[s + 1] = [.. tops[s].Select((below, i) => below + data.Series[s].Values[i])];
        var (max, step) = Scale(tops[^1].Max());
        double X(int i) => plot.Left + plot.Width * i / (count - 1);
        double Y(double v) => plot.Bottom - plot.Height * v / max;

        var grid = new Pen(_line, 1);
        for (var v = 0.0; v <= max + step / 2; v += step)
        {
            var y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text(Short(v), 10, _muted);
            dc.DrawText(label, new Point(plot.Left - 8 - label.Width, y - label.Height / 2));
        }

        // A line in the card's colour along each top keeps neighbouring areas apart without relying on their colours.
        var gap = new Pen(_card, 1.5) { LineJoin = PenLineJoin.Round };
        for (var s = data.Series.Count; s >= 1; s--)
        {
            var (area, edge) = (new StreamGeometry(), new StreamGeometry());
            using (var a = area.Open())
            using (var l = edge.Open())
            {
                a.BeginFigure(new Point(X(0), Y(tops[s - 1][0])), isFilled: true, isClosed: true);
                l.BeginFigure(new Point(X(0), Y(tops[s][0])), isFilled: false, isClosed: false);
                for (var i = 0; i < count; i++)
                {
                    a.LineTo(new Point(X(i), Y(tops[s][i])), false, false);
                    if (i > 0) l.LineTo(new Point(X(i), Y(tops[s][i])), true, true);
                }
                for (var i = count - 1; i > 0; i--) a.LineTo(new Point(X(i), Y(tops[s - 1][i])), false, false);
            }
            dc.DrawGeometry(data.Series[s - 1].Brush, null, area);
            dc.DrawGeometry(null, gap, edge);
        }

        DrawHours(dc, data, plot, X);
        if (_slot is { } slot) DrawReading(dc, data, plot, X(slot), slot);
    }

    private void DrawHours(DrawingContext dc, ChartData data, Rect plot, Func<int, double> x)
    {
        var every = plot.Width > 520 ? 3 : 6;
        for (var i = 1; i < data.Times.Count; i++)
        {
            var time = data.Times[i];
            if (time.Hour % every != 0 || data.Times[i - 1].Hour == time.Hour) continue;
            var label = Text(time.ToString("t", CultureInfo.CurrentCulture), 10, _muted);
            var left = x(i) - label.Width / 2;
            if (left < plot.Left - 4 || left + label.Width > ActualWidth) continue;
            dc.DrawText(label, new Point(left, plot.Bottom + 5));
        }
    }

    private void DrawReading(DrawingContext dc, ChartData data, Rect plot, double x, int slot)
    {
        dc.DrawLine(new Pen(_text, 1), new Point(Math.Round(x) + 0.5, plot.Top), new Point(Math.Round(x) + 0.5, plot.Bottom));

        // Top of the stack first, as it is drawn.
        var rows = data.Series.Reverse()
            .Select(s => (s.Brush, Name: Text(Trim(s.Name), 11, _text), Value: Text(s.Values[slot].ToString("N0"), 11, _text, true))).ToList();
        var title = Text(data.Times[slot].ToString("ddd ", CultureInfo.CurrentCulture) + data.Times[slot].ToString("t", CultureInfo.CurrentCulture), 11, _muted);
        const double pad = 9, swatch = 14, row = 16;
        var width = Math.Max(title.Width, rows.Max(r => swatch + r.Name.Width + 14 + r.Value.Width)) + pad * 2;
        var height = pad * 2 + row * (rows.Count + 1);
        var left = x + 12 + width <= ActualWidth ? x + 12 : Math.Max(0, x - 12 - width);
        var top = Math.Max(0, Math.Min(plot.Top + 4, ActualHeight - height));

        dc.DrawRoundedRectangle(_raised, new Pen(_edge, 1), new Rect(left, top, width, height), 8, 8);
        dc.DrawText(title, new Point(left + pad, top + pad - 1));
        for (var i = 0; i < rows.Count; i++)
        {
            var y = top + pad + row * (i + 1);
            dc.DrawRoundedRectangle(rows[i].Brush, null, new Rect(left + pad, y + 3, 8, 8), 2, 2);
            dc.DrawText(rows[i].Name, new Point(left + pad + swatch, y));
            dc.DrawText(rows[i].Value, new Point(left + width - pad - rows[i].Value.Width, y));
        }
    }

    private static string Trim(string name) => name.Length <= 22 ? name : name[..21] + "…";

    /// <summary>A round top for the axis, and a step of 1, 2 or 5 times a power of ten that gives about three lines.</summary>
    private static (double Max, double Step) Scale(double highest)
    {
        if (highest <= 0) return (1, 1);
        var rough = highest / 3;
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = Math.Max(1, new[] { 1, 2, 5, 10 }.First(m => m * power >= rough) * power);
        return (Math.Ceiling(highest / step) * step, step);
    }

    private static string Short(double value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000).ToString("0.#") + "M",
        >= 1_000 => (value / 1_000).ToString("0.#") + "k",
        _ => value.ToString("0"),
    };
}
