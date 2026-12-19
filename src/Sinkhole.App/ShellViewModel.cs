using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using Sinkhole.Core;

namespace Sinkhole.App;

public enum Tab { Overview, Queries, Domains, Lists, Dns }

/// <summary>Owns the connection and decides when to refresh.</summary>
public sealed class ShellViewModel : Observable
{
    private readonly SettingsFile _file;
    private readonly PasswordVault _vault;
    private readonly DispatcherTimer _timer = new();
    private readonly DispatcherTimer _blockingTimer = new() { Interval = RefreshPlan.BlockingCheck };
    private Settings _settings;
    private PiholeClient? _client;
    private int _failures;
    private bool _paused;
    private bool _busy;
    private PiholeException? _problem;
    private DashboardViewModel? _dashboard;
    private SettingsViewModel? _editing;
    private BlockingState _blocking;
    private DateTimeOffset? _updated;
    private Access? _access;
    private Tab _tab;
    private string? _notice;
    private bool _noticeGood;
    private readonly DispatcherTimer _noticeTimer = new();

    public ShellViewModel(SettingsFile file, PasswordVault vault)
    {
        (_file, _vault, _settings) = (file, vault, file.Load());
        _timer.Tick += (_, _) => _ = RefreshAsync();
        _blockingTimer.Tick += (_, _) => _ = CheckBlockingAsync();
        _blockingTimer.Start();
        _noticeTimer.Tick += (_, _) => Say(null, true);
        Control = new BlockingControl(this);
        Queries = new QueriesPage(this);
        Domains = new DomainsPage(this);
        Lists = new ListsPage(this);
        Dns = new DnsPage(this);
        Layout = new LayoutEditor(_settings.Dashboard, layout => Store(_settings with { Dashboard = layout }));
        Customize = new Command(() => { Tab = Tab.Overview; Layout.Active = true; }, () => _dashboard is not null && ShowsDashboard);
        TurnOnChanges = new Command(() =>
        {
            Store(_settings with { AllowChanges = true });
            if (_client is not null) _client.AllowChanges = true;
            RightsChanged();
        });
        OpenAllQueries = new Command(() => { Queries.BlockedOnly = false; Tab = Tab.Queries; });
        OpenBlockedQueries = new Command(() => { Queries.BlockedOnly = true; Tab = Tab.Queries; });
        OpenLists = new Command(() => Tab = Tab.Lists);
        RefreshNow = new Command(() => _ = RefreshAsync(), () => _client is not null && !_busy);
        OpenSettings = new Command(() =>
        {
            Layout.Active = false;
            Editing = new SettingsViewModel(_settings, _vault, Apply, () => Editing = null);
        });
    }

    public Command RefreshNow { get; }
    public Command OpenSettings { get; }
    public Command OpenHelp { get; } = new(() => Links.Open(Links.Help));

    public Command TurnOnChanges { get; }
    public Command Customize { get; }
    public LayoutEditor Layout { get; }
    public Command OpenAllQueries { get; }
    public Command OpenBlockedQueries { get; }
    public Command OpenLists { get; }

    public BlockingControl Control { get; }
    public QueriesPage Queries { get; }
    public DomainsPage Domains { get; }
    public ListsPage Lists { get; }
    public DnsPage Dns { get; }
    private Page[] Pages => [Control, Queries, Domains, Lists, Dns];

    public Tab Tab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, value)) return;
            Layout.Active = false;
            Changed(nameof(Page), nameof(ShowsOverview), nameof(ShowsPage), nameof(ShowsViewOnly), nameof(WaitingOverview));
            _ = Page?.LoadAsync();
        }
    }
    public Page? Page => _tab switch { Tab.Queries => Queries, Tab.Domains => Domains, Tab.Lists => Lists, Tab.Dns => Dns, _ => null };
    public bool ShowsOverview => _tab == Tab.Overview;
    public bool ShowsPage => _tab != Tab.Overview;

    internal PiholeClient? Client => _client;

    /// <summary>The user has allowed changes, and the Pi-hole is there to make them on.</summary>
    public bool CanChange => _settings.AllowChanges && _client is not null && _access is not null;
    /// <summary>The Pi-hole also lets this password change its settings.</summary>
    public bool CanConfigure => CanChange && _access == Access.Full;
    public bool IsAppPassword => _access == Access.AppPassword;
    public bool ShowsViewOnly => !_settings.AllowChanges && ShowsPage && _client is not null;
    /// <summary>Why a button is grey. Null when it isn't.</summary>
    public string? ChangeHint => _settings.AllowChanges ? null : "Changes are turned off. Allow them in Settings.";
    public string? ConfigureHint => ChangeHint ?? (IsAppPassword ? "An app password can't change this." : null);
    private void RightsChanged()
    {
        Changed(nameof(CanChange), nameof(CanConfigure), nameof(IsAppPassword), nameof(ShowsViewOnly), nameof(ChangeHint), nameof(ConfigureHint));
        CommandManager.InvalidateRequerySuggested();
    }

    public string? Notice => _notice;
    public bool HasNotice => _notice is not null;
    public bool NoticeGood => _noticeGood;

    /// <summary>Shows one line at the bottom for a while.</summary>
    internal void Say(string? text, bool good)
    {
        _noticeTimer.Stop();
        (_notice, _noticeGood) = (text, good);
        Changed(nameof(Notice), nameof(HasNotice), nameof(NoticeGood));
        if (text is null) return;
        _noticeTimer.Interval = TimeSpan.FromSeconds(good ? 6 : 12);
        _noticeTimer.Start();
    }

    internal void ShowBlocking(BlockingStatus status)
    {
        Blocking = status.State;
        Control.Show(status);
    }

    public void Start()
    {
        if (PiholeAddress.TryParse(_settings.Address, out _)) Connect();
        else OpenSettings.Execute(null);
    }

    public DashboardViewModel? Dashboard { get => _dashboard; private set { Set(ref _dashboard, value); Changed(nameof(WaitingOverview)); } }
    public SettingsViewModel? Editing { get => _editing; private set { Set(ref _editing, value); Changed(nameof(ShowsDashboard)); } }
    public bool ShowsDashboard => _editing is null;
    public bool WaitingOverview => _dashboard is null && _problem is null && ShowsOverview;

    public string? Problem => _problem?.Message;
    public bool HasProblem => _problem is not null;
    public string ProblemTitle => _dashboard is null ? "Can't show your Pi-hole" : "Showing older numbers";

    public BlockingState Blocking { get => _blocking; private set { Set(ref _blocking, value); Changed(nameof(BlockingText)); } }
    public string BlockingText => _problem is not null ? "offline"
        : _blocking != BlockingState.Unknown ? Control.Text
        : _dashboard is null ? "not connected" : "connected";
    /// <summary>There is a blocking state to change. Whether the user lets SINKHOLE do so is up to the menu.</summary>
    public bool CanSwitchBlocking => _problem is null && _blocking != BlockingState.Unknown && _client is not null;
    internal void BlockingTextChanged() => Changed(nameof(BlockingText), nameof(CanSwitchBlocking));
    public string Status
    {
        get
        {
            var where = PiholeAddress.TryParse(_settings.Address, out var a) ? a.Root.Authority : "pi-hole";
            return _updated is { } at ? $"~/{where} · {at:T}" : $"~/{where}";
        }
    }

    public bool Pinned => _settings.Pinned;
    public bool OnTop => _settings.OnTop;
    public bool CloseToTray => _settings.CloseToTray;
    public WindowPlace? Window => _settings.Window;

    public void Remember(bool pinned, bool onTop, WindowPlace? window)
    {
        Store(_settings with { Pinned = pinned, OnTop = onTop, Window = window });
    }

    /// <summary>For small choices. Not being able to save those is never worth an error.</summary>
    private void Store(Settings settings)
    {
        _settings = settings;
        try { _file.Save(_settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>No refreshing while the PC is locked; the first thing after unlocking is fresh numbers.</summary>
    public void Pause(bool paused)
    {
        _paused = paused;
        if (paused) _timer.Stop();
        else if (_problem is not { NeedsAttention: true }) _ = RefreshAsync();
    }

    public async Task CloseAsync()
    {
        _blockingTimer.Stop();
        _timer.Stop();
        var client = _client;
        _client = null;
        if (client is not null) await client.DisposeAsync();
    }

    private void Apply(Settings changed)
    {
        // The window may have moved while the settings were open.
        changed = changed with { Pinned = _settings.Pinned, OnTop = _settings.OnTop, Window = _settings.Window, Dashboard = _settings.Dashboard };
        _file.Save(changed);
        _settings = changed;
        Editing = null;
        Connect();
    }

    private void Connect()
    {
        _timer.Stop();
        var old = _client;
        _client = null;
        if (old is not null) _ = old.DisposeAsync().AsTask();

        (_failures, _updated, _busy, _access) = (0, null, false, null);
        foreach (var page in Pages) page.Clear();
        Say(null, true);
        RightsChanged();
        Dashboard = null;
        Blocking = BlockingState.Unknown;
        Report(null);
        if (!PiholeAddress.TryParse(_settings.Address, out var address)) return;
        try
        {
            _client = new PiholeClient(address, _vault.Open(_settings, address), _settings.TrustedCertificate) { AllowChanges = _settings.AllowChanges };
            RightsChanged();
            _ = RefreshAsync();
            _ = Page?.LoadAsync();
        }
        catch (PiholeException e) { Report(e); }
    }

    private async Task RefreshAsync()
    {
        if (_client is not { } client || _busy || _paused) return;
        _timer.Stop();
        _busy = true;
        PiholeException? failure = null;
        Snapshot? snapshot = null;
        try { snapshot = await client.ReadAsync(); }
        catch (PiholeException e) { failure = e; }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
            failure = new PiholeException(Fault.Unreachable, "The connection was interrupted.");
        }

        // New settings replaced this connection while it was answering.
        if (!ReferenceEquals(client, _client)) return;

        _busy = false;
        _failures = failure is null ? 0 : _failures + 1;
        if (snapshot is not null)
        {
            _updated = snapshot.TakenAt;
            Dashboard = new DashboardViewModel(snapshot);
            ShowBlocking(snapshot.Blocking);
            if (_access != snapshot.Access)
            {
                _access = snapshot.Access;
                RightsChanged();
            }
            // The query log goes stale as fast as the numbers. The other pages only change when someone changes them.
            if (_tab == Tab.Queries) _ = Queries.LoadAsync();
        }
        Report(failure);
        CommandManager.InvalidateRequerySuggested();

        if (!_paused && RefreshPlan.Next(_settings.RefreshSeconds, _failures, failure) is { } wait)
        {
            _timer.Interval = wait;
            _timer.Start();
        }
    }

    /// <summary>Catches blocking being switched from elsewhere without waiting for the next refresh.</summary>
    private async Task CheckBlockingAsync()
    {
        if (_client is not { } client || _busy || _paused || _problem is not null || _dashboard is null || Control.Busy
            || _settings.RefreshSeconds == RefreshPlan.Off) return;
        try
        {
            var status = await client.BlockingAsync();
            if (ReferenceEquals(client, _client) && !Control.Busy) ShowBlocking(status);
        }
        // The next full refresh says what is wrong, if it still is.
        catch (Exception e) when (e is PiholeException or OperationCanceledException or ObjectDisposedException) { }
    }

    private void Report(PiholeException? problem)
    {
        _problem = problem;
        Changed(nameof(Problem), nameof(HasProblem), nameof(ProblemTitle), nameof(BlockingText), nameof(CanSwitchBlocking), nameof(Status), nameof(WaitingOverview));
    }
}
