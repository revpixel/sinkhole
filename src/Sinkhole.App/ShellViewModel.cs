using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using Sinkhole.Core;

namespace Sinkhole.App;

/// <summary>Owns the connection and decides when to refresh.</summary>
public sealed class ShellViewModel : Observable
{
    private readonly SettingsFile _file;
    private readonly PasswordVault _vault;
    private readonly DispatcherTimer _timer = new();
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

    public ShellViewModel(SettingsFile file, PasswordVault vault)
    {
        (_file, _vault, _settings) = (file, vault, file.Load());
        _timer.Tick += (_, _) => _ = RefreshAsync();
        RefreshNow = new Command(() => _ = RefreshAsync(), () => _client is not null && !_busy);
        OpenSettings = new Command(() => Editing = new SettingsViewModel(_settings, _vault, Apply, () => Editing = null));
    }

    public Command RefreshNow { get; }
    public Command OpenSettings { get; }

    public void Start()
    {
        if (PiholeAddress.TryParse(_settings.Address, out _)) Connect();
        else OpenSettings.Execute(null);
    }

    public DashboardViewModel? Dashboard { get => _dashboard; private set { Set(ref _dashboard, value); Changed(nameof(Waiting)); } }
    public SettingsViewModel? Editing { get => _editing; private set { Set(ref _editing, value); Changed(nameof(ShowsDashboard)); } }
    public bool ShowsDashboard => _editing is null;
    public bool Waiting => _dashboard is null && _problem is null;

    public string? Problem => _problem?.Message;
    public bool HasProblem => _problem is not null;
    public string ProblemTitle => _dashboard is null ? "Can't show your Pi-hole" : "Showing older numbers";

    public BlockingState Blocking { get => _blocking; private set { Set(ref _blocking, value); Changed(nameof(BlockingText)); } }
    public string BlockingText => _problem is not null ? "offline" : _blocking switch
    {
        BlockingState.On => "blocking on",
        BlockingState.Off => "blocking off",
        _ => _dashboard is null ? "not connected" : "connected",
    };
    public string Status
    {
        get
        {
            var where = PiholeAddress.TryParse(_settings.Address, out var a) ? a.Root.Authority : "pi-hole";
            return _updated is { } at ? $"~/{where} · {at:T}" : $"~/{where}";
        }
    }

    public bool Pinned => _settings.Pinned;
    public WindowPlace? Window => _settings.Window;

    /// <summary>Losing the widget's position is never worth an error.</summary>
    public void Remember(bool pinned, WindowPlace? window)
    {
        _settings = _settings with { Pinned = pinned, Window = window };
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
        _timer.Stop();
        var client = _client;
        _client = null;
        if (client is not null) await client.DisposeAsync();
    }

    private void Apply(Settings changed)
    {
        // The window may have moved while the settings were open.
        changed = changed with { Pinned = _settings.Pinned, Window = _settings.Window };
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

        (_failures, _updated, _busy) = (0, null, false);
        Dashboard = null;
        Blocking = BlockingState.Unknown;
        Report(null);
        if (!PiholeAddress.TryParse(_settings.Address, out var address)) return;
        try
        {
            _client = new PiholeClient(address, _vault.Open(_settings, address), _settings.TrustedCertificate);
            _ = RefreshAsync();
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
            Blocking = snapshot.Blocking;
        }
        Report(failure);
        CommandManager.InvalidateRequerySuggested();

        if (!_paused && RefreshPlan.Next(_settings.RefreshSeconds, _failures, failure) is { } wait)
        {
            _timer.Interval = wait;
            _timer.Start();
        }
    }

    private void Report(PiholeException? problem)
    {
        _problem = problem;
        Changed(nameof(Problem), nameof(HasProblem), nameof(ProblemTitle), nameof(BlockingText), nameof(Status), nameof(Waiting));
    }
}
