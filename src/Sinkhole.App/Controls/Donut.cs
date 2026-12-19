using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Sinkhole.App.Controls;

public sealed record Slice(string Name, Brush Brush, double Fraction);

/// <summary>Shares of a whole. The middle names the biggest slice, or the one pointed at; the list beside it has them all.</summary>
public sealed class Donut : FrameworkElement
{
    private const double Thickness = 17;

    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(nameof(Slices), typeof(IReadOnlyList<Slice>),
        typeof(Donut), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Donut)d)._pointed = null));

    public IReadOnlyList<Slice>? Slices { get => (IReadOnlyList<Slice>?)GetValue(SlicesProperty); set => SetValue(SlicesProperty, value); }

    private Slice? _pointed;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Donut donut) : FrameworkElementAutomationPeer(donut)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(Donut);
        protected override string GetHelpTextCore() => string.Join(", ", (donut.Slices ?? []).Select(s => $"{s.Name} {s.Fraction:P1}"));
    }

    private Point Middle => new(ActualWidth / 2, ActualHeight / 2);
    private double Outer => Math.Max(Thickness + 1, Math.Min(ActualWidth, ActualHeight) / 2);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var at = e.GetPosition(this) - Middle;
        Slice? found = null;
        if (at.Length <= Outer && at.Length >= Outer - Thickness - 4)
        {
            var turn = (Math.Atan2(at.X, -at.Y) / (2 * Math.PI) + 1) % 1;
            foreach (var slice in Slices ?? [])
            {
                turn -= slice.Fraction;
                if (turn < 0) { found = slice; break; }
            }
        }
        Point(found);
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Point(null);

    private void Point(Slice? slice)
    {
        if (ReferenceEquals(_pointed, slice)) return;
        _pointed = slice;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var radius = Outer - Thickness / 2;
        var slices = (Slices ?? []).Where(s => s.Fraction > 0).ToList();
        if (slices.Count == 0)
        {
            dc.DrawEllipse(null, new Pen((Brush)FindResource("Line"), Thickness), Middle, radius, radius);
            return;
        }

        // About two pixels of card between neighbours, so they don't rely on their colours to be told apart.
        var gap = slices.Count > 1 ? 2 / (2 * Math.PI * radius) : 0;
        var start = 0.0;
        foreach (var slice in slices)
        {
            var pen = new Pen(slice.Brush, Thickness);
            if (_pointed is not null && !ReferenceEquals(slice, _pointed)) dc.PushOpacity(0.4); else dc.PushOpacity(1);
            // An arc can't end where it starts. Tiny slices keep a sliver instead of vanishing into the gap.
            if (slice.Fraction > 0.9999) dc.DrawEllipse(null, pen, Middle, radius, radius);
            else
            {
                var length = Math.Max(slice.Fraction - gap, Math.Min(slice.Fraction, 0.002));
                var arc = new StreamGeometry();
                using (var a = arc.Open())
                {
                    a.BeginFigure(At(start, radius), isFilled: false, isClosed: false);
                    a.ArcTo(At(start + length, radius), new Size(radius, radius), 0, length > 0.5, SweepDirection.Clockwise, true, false);
                }
                dc.DrawGeometry(null, pen, arc);
            }
            dc.Pop();
            start += slice.Fraction;
        }

        var shown = _pointed ?? slices.MaxBy(s => s.Fraction)!;
        var share = Text(shown.Fraction.ToString("P0"), 17, "Text", bold: true);
        var name = Text(shown.Name, 10, "Muted", bold: false);
        dc.DrawText(share, new Point(Middle.X, Middle.Y - share.Height + 3));
        dc.DrawText(name, new Point(Middle.X, Middle.Y + 3));
    }

    private Point At(double turn, double radius) =>
        new(Middle.X + radius * Math.Sin(turn * 2 * Math.PI), Middle.Y - radius * Math.Cos(turn * 2 * Math.PI));

    private FormattedText Text(string text, double size, string brush, bool bold) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)FindResource("Mono"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
        size, (Brush)FindResource(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip)
    {
        TextAlignment = TextAlignment.Center, MaxTextWidth = 0, MaxLineCount = 1,
    };
}
