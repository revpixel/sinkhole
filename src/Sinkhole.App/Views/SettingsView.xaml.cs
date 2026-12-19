using System.Windows;
using System.Windows.Controls;

namespace Sinkhole.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        VersionText.Text = $"SINKHOLE {typeof(App).Assembly.GetName().Version?.ToString(3)}";
        // Never leave a typed password in the box for the next time the settings open.
        DataContextChanged += (_, _) => PasswordField.Clear();
    }

    private void OnLink(object sender, RoutedEventArgs e) =>
        Links.Open((string)((Button)sender).Tag);

    private void OnPassword(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings) settings.Password = PasswordField.Password;
    }
}
