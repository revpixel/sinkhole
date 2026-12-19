using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Microsoft.Win32;
using Sinkhole.App.Shell;
using Sinkhole.App.Views;
using Sinkhole.Core;
using Forms = System.Windows.Forms;

namespace Sinkhole.App;

public partial class App : Application
{
    private EventWaitHandle? _callForward;
    private RegisteredWaitHandle? _listening;
    private Forms.NotifyIcon? _tray;
    private ShellViewModel _shell = null!;
    private ShellWindow? _window;
    private bool _quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // SINKHOLE_DATA_DIR lets a development copy run beside the real one.
        var folder = Environment.GetEnvironmentVariable("SINKHOLE_DATA_DIR") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sinkhole");

        // One copy per user and data folder. A second start brings the first to the front instead.
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..16];
        _callForward = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Sinkhole-{id}", out var first);
        if (!first)
        {
            _callForward.Set();
            Shutdown();
            return;
        }
        _listening = ThreadPool.RegisterWaitForSingleObject(_callForward,
            (_, _) => Dispatcher.BeginInvoke(() => _window?.Peek()), null, Timeout.Infinite, executeOnlyOnce: false);

        _shell = new ShellViewModel(new SettingsFile(Path.Combine(folder, "settings.json")), new PasswordVault(new Dpapi()));
        using (var icon = GetResourceStream(new Uri("pack://application:,,,/Assets/Sinkhole.ico")).Stream)
            _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "SINKHOLE", Visible = true };
        _tray.MouseUp += (_, click) =>
        {
            if (click.Button == Forms.MouseButtons.Left) _window?.Peek();
            else if (click.Button == Forms.MouseButtons.Right) ShowMenu(null);
        };
        SystemEvents.SessionSwitch += OnSessionSwitch;

        OpenWindow();
        _shell.Start();
    }

    private void OpenWindow()
    {
        _window = new ShellWindow(_shell, ShowMenu, Quit);
        _window.Closed += async (_, _) =>
        {
            _window = null;
            if (_quitting) return;
            // Nothing here closes the window except Quit. A pinned window belongs to Explorer's desktop, though, so in case
            // Windows ever takes it down along with Explorer, put it back once Explorer has had time to return.
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (!_quitting && _window is null) OpenWindow();
        };
        _window.Appear();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            Dispatcher.BeginInvoke(() => _shell.Pause(e.Reason == SessionSwitchReason.SessionLock));
    }

    /// <param name="button">The header button the menu belongs under, or null for the notification-area icon.</param>
    private async void ShowMenu(UIElement? button)
    {
        var autoStart = await AutoStart.ReadAsync();
        var menu = new ContextMenu();
        void Add(string text, Action run, bool ticked = false, bool enabled = true)
        {
            var item = new MenuItem { Header = text, IsChecked = ticked, IsEnabled = enabled };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        // In the window's own menu this would be pointless.
        if (button is null) Add("Bring to front", () => _window?.Peek());
        Add("Refresh now", () => _shell.RefreshNow.Execute(null));
        if (button is not null) Add("Customize dashboard", () => _shell.Customize.Execute(null), enabled: _shell.Customize.CanExecute(null));
        menu.Items.Add(new Separator());
        // One or the other, or neither for an ordinary window.
        Add("Stay on top", () => _window?.SetLayer(pinned: false, onTop: !_shell.OnTop), _shell.OnTop);
        Add("Pin to desktop", () => _window?.SetLayer(pinned: !_shell.Pinned, onTop: false), _shell.Pinned);
        Add(autoStart == AutoStartState.OffInWindows ? "Start with Windows…" : "Start with Windows", () => _ = AutoStart.SwitchAsync(autoStart),
            autoStart == AutoStartState.On, autoStart != AutoStartState.Unavailable);
        menu.Items.Add(new Separator());
        Add("Help", () => _shell.OpenHelp.Execute(null));
        Add("Quit", Quit);

        menu.PlacementTarget = button;
        menu.Placement = button is null ? PlacementMode.MousePoint : PlacementMode.Bottom;
        menu.IsOpen = true;
        // Windows only closes a menu on an outside click if the menu's window is in the foreground.
        if (button is null && PresentationSource.FromVisual(menu) is HwndSource source) Native.SetForegroundWindow(source.Handle);
    }

    private async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        if (_tray is not null) _tray.Visible = false;
        if (_window is { } window) { window.Quitting = true; window.Close(); }
        await _shell.CloseAsync();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _tray?.Dispose();
        _listening?.Unregister(null);
        _callForward?.Dispose();
        base.OnExit(e);
    }
}
