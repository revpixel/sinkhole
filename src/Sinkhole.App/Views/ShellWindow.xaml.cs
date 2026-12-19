using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sinkhole.App.Shell;
using Sinkhole.Core;

namespace Sinkhole.App.Views;

public partial class ShellWindow : Window
{
    private readonly ShellViewModel _shell;
    private readonly Action<UIElement> _showMenu;
    private readonly Action _quit;
    private readonly DispatcherTimer _settled = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private DesktopPin? _pin;

    internal ShellWindow(ShellViewModel shell, Action<UIElement> showMenu, Action quit)
    {
        (_shell, _showMenu, _quit) = (shell, showMenu, quit);
        DataContext = shell;
        InitializeComponent();
        // In a narrow window the blocking button needs the room, and the title bar has the name too.
        SizeChanged += (_, e) => Wordmark.Visibility = e.NewSize.Width < 480 ? Visibility.Collapsed : Visibility.Visible;
        _settled.Tick += (_, _) =>
        {
            _settled.Stop();
            if (WindowState == WindowState.Normal) _shell.Remember(_shell.Pinned, _shell.OnTop, Place);
        };
    }

    internal void Appear()
    {
        var place = OnScreen(_shell.Window) ?? Corner();
        (Left, Top, Width, Height) = (place.Left, place.Top, place.Width, place.Height);

        ShowInTaskbar = !_shell.Pinned;
        Topmost = _shell.OnTop;
        _pin = new DesktopPin(this);
        TitleBar.Paint(this);
        TitleBar.OfferSizing(this, !_shell.Pinned);
        Show();
        _pin.Pinned = _shell.Pinned;

        // Only moves from here on are the user's, and worth saving.
        LocationChanged += (_, _) => Moved();
        SizeChanged += (_, _) => Moved();
        StateChanged += (_, _) => { if (_shell.Pinned && WindowState != WindowState.Normal) WindowState = WindowState.Normal; };
        _shell.PropertyChanged += OnShell;
        Closed += (_, _) => { _settled.Stop(); _shell.PropertyChanged -= OnShell; };
    }

    internal void Peek() => _pin?.Peek();

    /// <summary>Set when the app quits. Until then, closing the window hides it or quits, as the user chose.</summary>
    internal bool Quitting { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Quitting)
        {
            e.Cancel = true;
            // Quitting closes the window itself, which can't be done from inside its own closing.
            if (_shell.CloseToTray) Hide(); else Dispatcher.BeginInvoke(_quit);
        }
        base.OnClosing(e);
    }

    internal void SetLayer(bool pinned, bool onTop)
    {
        _shell.Remember(pinned, onTop, Place);
        if (pinned) WindowState = WindowState.Normal;
        ShowInTaskbar = !pinned;
        if (_pin is null) return;
        // Unpin before going on top, and leave the top before pinning: a pinned window refuses to be raised.
        if (pinned) Topmost = false;
        _pin.Pinned = pinned;
        TitleBar.OfferSizing(this, !pinned);
        Topmost = onTop;
        if (!pinned) _pin.Peek();
    }

    private void OnShell(object? sender, PropertyChangedEventArgs e)
    {
        // Nobody should have to type a password behind another window.
        if (e.PropertyName == nameof(ShellViewModel.Editing) && _shell.Editing is not null) Peek();
    }

    private WindowPlace Place => WindowState == WindowState.Normal ? new(Left, Top, ActualWidth, ActualHeight)
        : new(RestoreBounds.Left, RestoreBounds.Top, RestoreBounds.Width, RestoreBounds.Height);
    private void Moved() { _settled.Stop(); _settled.Start(); }

    /// <summary>The saved place, unless a screen has gone and too little of it would show.</summary>
    private static WindowPlace? OnScreen(WindowPlace? place)
    {
        if (place is null || !double.IsFinite(place.Left + place.Top + place.Width + place.Height)) return null;
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var window = new Rect(place.Left, place.Top, Math.Max(396, place.Width), Math.Max(300, place.Height));
        var visible = Rect.Intersect(screens, window);
        // The header has to be reachable, or the window couldn't be moved back.
        return !visible.IsEmpty && visible is { Width: >= 120, Height: >= 60 } && window.Top >= screens.Top
            ? new WindowPlace(window.Left, window.Top, window.Width, window.Height) : null;
    }

    private static WindowPlace Corner()
    {
        var area = SystemParameters.WorkArea;
        return new WindowPlace(area.Right - 496 - 24, area.Top + 24, 496, Math.Max(300, Math.Min(800, area.Height - 48)));
    }

    private void OnDrag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    private void OnBlocking(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        void Add(string text, ICommand command) => menu.Items.Add(new MenuItem { Header = text, Command = command });
        var control = _shell.Control;
        if (_shell.ChangeHint is not null)
        {
            menu.Items.Add(new MenuItem { Header = "SINKHOLE is only looking for now", IsEnabled = false });
            Add("Allow changes", _shell.TurnOnChanges);
        }
        else
        {
            if (control.IsOff)
            {
                Add("Resume blocking", control.Resume);
                menu.Items.Add(new Separator());
            }
            Add("Pause for 5 minutes", control.PauseShort);
            Add("Pause for 30 minutes", control.PauseLong);
            Add("Pause until I resume", control.PauseOpen);
        }
        menu.IsOpen = true;
    }

    private void OnMenu(object sender, RoutedEventArgs e) => _showMenu((UIElement)sender);
}
