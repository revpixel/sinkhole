using System.Windows;
using System.Windows.Controls;

namespace Sinkhole.App.Views;

public partial class DashboardView : UserControl
{
    private const double TwoColumns = 760;

    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            var wide = e.NewSize.Width >= TwoColumns;
            Pair(SecondColumn, ClientsCard, wide);
            Pair(SecondRingColumn, UpstreamsCard, wide);
        };
    }

    /// <summary>Puts the second card of a pair beside the first, or under it.</summary>
    private static void Pair(ColumnDefinition column, FrameworkElement card, bool wide)
    {
        column.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(card, wide ? 1 : 0);
        Grid.SetRow(card, wide ? 0 : 1);
        card.Margin = new Thickness(wide ? 12 : 0, 12, 0, 0);
    }
}
