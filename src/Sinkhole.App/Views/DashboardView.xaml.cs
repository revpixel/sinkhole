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
            SecondColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetColumn(ClientsCard, wide ? 1 : 0);
            Grid.SetRow(ClientsCard, wide ? 0 : 1);
            ClientsCard.Margin = new Thickness(wide ? 12 : 0, 12, 0, 0);
        };
    }
}
