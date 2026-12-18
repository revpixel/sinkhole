using System.Windows;
using System.Windows.Media;

namespace Sinkhole.App.Controls;

/// <summary>A thin bar, filled from the left by <see cref="Fraction"/>.</summary>
public sealed class Meter : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(nameof(Fraction), typeof(double),
        typeof(Meter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush),
        typeof(Meter), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var radius = ActualHeight / 2;
        dc.DrawRoundedRectangle((Brush)FindResource("Line"), null, new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
        var width = ActualWidth * Math.Clamp(Fraction, 0, 1);
        if (width > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Max(width, ActualHeight), ActualHeight), radius, radius);
    }
}
