using System.Windows;
using System.Windows.Controls;
using Sinkhole.Core;

namespace Sinkhole.App.Controls;

/// <summary>Stacks the overview's sections, with willing neighbours side by side when it is <see cref="Wide"/>.</summary>
public sealed class SectionPanel : Panel
{
    private const double Gap = 12;

    public static readonly DependencyProperty SectionProperty = DependencyProperty.RegisterAttached("Section", typeof(DashboardSection),
        typeof(SectionPanel), new PropertyMetadata(DashboardSection.Summary));
    public static DashboardSection GetSection(DependencyObject o) => (DashboardSection)o.GetValue(SectionProperty);
    public static void SetSection(DependencyObject o, DashboardSection value) => o.SetValue(SectionProperty, value);

    private DashboardLayout _layout = DashboardLayout.Default;
    private bool _wide;

    public bool Wide { get => _wide; set { if (_wide != value) { _wide = value; InvalidateMeasure(); } } }

    /// <param name="available">False for a section that has nothing to show.</param>
    public void Arrange(DashboardLayout layout, Func<DashboardSection, bool> available)
    {
        _layout = layout;
        // Really reorder them, so the Tab key and screen readers follow what is on screen.
        for (var i = 0; i < layout.Sections.Count; i++)
        {
            var (id, visible, _) = layout.Sections[i];
            var card = InternalChildren.Cast<UIElement>().Single(c => GetSection(c) == id);
            if (!ReferenceEquals(InternalChildren[i], card))
            {
                InternalChildren.Remove(card);
                InternalChildren.Insert(i, card);
            }
            // Collapsed sections aren't measured or drawn.
            card.Visibility = visible && available(id) ? Visibility.Visible : Visibility.Collapsed;
        }
        InvalidateMeasure();
    }

    private IEnumerable<UIElement[]> Rows()
    {
        var cards = InternalChildren.Cast<UIElement>().Where(c => c.Visibility == Visibility.Visible).ToList();
        var rows = DashboardLayout.Rows([.. cards.Select(c => _layout.Sections.Single(s => s.Id == GetSection(c)).Full)], Wide);
        var next = 0;
        foreach (var count in rows)
        {
            yield return [.. cards.GetRange(next, count)];
            next += count;
        }
    }

    private static double CellWidth(UIElement[] row, int i, double width) =>
        row.Length == 1 ? width : i == 0 ? width / 2 : Math.Max(0, width / 2 - Gap);

    protected override Size MeasureOverride(Size available)
    {
        var height = 0.0;
        foreach (var row in Rows())
        {
            for (var i = 0; i < row.Length; i++) row[i].Measure(new Size(CellWidth(row, i, available.Width), double.PositiveInfinity));
            height += (height > 0 ? Gap : 0) + row.Max(c => c.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(available.Width) ? 0 : available.Width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var top = 0.0;
        foreach (var row in Rows())
        {
            var height = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Length; i++)
                row[i].Arrange(new Rect(i == 0 ? 0 : final.Width / 2 + Gap, top, CellWidth(row, i, final.Width), height));
            top += height + Gap;
        }
        return final;
    }
}
