using System.Windows;
using System.Windows.Controls;

namespace Sinkhole.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // Never leave a typed password in the box for the next time the settings open.
        DataContextChanged += (_, _) => PasswordField.Clear();
    }

    private void OnPassword(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings) settings.Password = PasswordField.Password;
    }
}
