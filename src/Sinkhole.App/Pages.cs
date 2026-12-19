using System.Net;
using System.Windows.Input;
using System.Windows.Threading;
using Sinkhole.Core;

namespace Sinkhole.App;

/// <summary>A page beside the overview. Its template is in Views/Pages.xaml.</summary>
public abstract class Page(ShellViewModel shell) : Observable
{
    private int _turn;
    private bool _busy;

    public ShellViewModel Shell { get; } = shell;
    public bool Busy { get => _busy; private set { Set(ref _busy, value); CommandManager.InvalidateRequerySuggested(); } }

    public abstract Task LoadAsync();

    /// <summary>Forget what belonged to another Pi-hole.</summary>
    public abstract void Clear();

    protected Command When(Action run, Func<bool>? can = null) => new(run, () => Shell.CanChange && !Busy && (can?.Invoke() ?? true));
    protected Command<T> When<T>(Action<T> run, Func<T, bool>? can = null) where T : class =>
        new(run, x => Shell.CanChange && !Busy && (can?.Invoke(x) ?? true));

    /// <summary>Reads something. When asked again meanwhile, only the last answer counts.</summary>
    protected async Task Read<T>(Func<PiholeClient, Task<T>> read, Action<T> show)
    {
        if (Shell.Client is not { } client) return;
        var turn = ++_turn;
        try
        {
            var result = await read(client);
            if (turn == _turn && ReferenceEquals(client, Shell.Client)) show(result);
        }
        catch (PiholeException e) { if (turn == _turn && ReferenceEquals(client, Shell.Client)) Shell.Say(e.Message, good: false); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    /// <param name="change">Returns what to tell the user.</param>
    protected async Task Change(Func<PiholeClient, Task<string>> change)
    {
        if (Shell.Client is not { } client || Busy) return;
        Busy = true;
        try { Shell.Say(await change(client), good: true); }
        catch (PiholeException e) { if (ReferenceEquals(client, Shell.Client)) Shell.Say(e.Message, good: false); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
        finally { Busy = false; }
        // Also after a failure, so that a switch that was clicked shows what is really set.
        if (ReferenceEquals(client, Shell.Client)) await LoadAsync();
    }
}

/// <summary>Pausing and resuming, on the overview.</summary>
public sealed class BlockingControl : Page
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private BlockingStatus _status = new(BlockingState.Unknown, null);

    public BlockingControl(ShellViewModel shell) : base(shell)
    {
        _clock.Tick += (_, _) =>
        {
            Changed(nameof(Text));
            if (_status.Until > DateTimeOffset.Now) return;
            _clock.Stop();
            Shell.RefreshNow.Execute(null);
        };
        PauseShort = When(() => Set(false, TimeSpan.FromMinutes(5)));
        PauseLong = When(() => Set(false, TimeSpan.FromMinutes(30)));
        PauseOpen = When(() => Set(false, null));
        Resume = When(() => Set(true, null));
    }

    public Command PauseShort { get; }
    public Command PauseLong { get; }
    public Command PauseOpen { get; }
    public Command Resume { get; }

    public BlockingState State => _status.State;
    public bool IsOn => State == BlockingState.On;
    public bool IsOff => State == BlockingState.Off;
    public string Text => State switch
    {
        BlockingState.On => "Blocking is on",
        BlockingState.Off when _status.Until is { } until && until > DateTimeOffset.Now => $"Paused, back on in {Left(until - DateTimeOffset.Now)}",
        BlockingState.Off when _status.Until is not null => "Coming back on…",
        BlockingState.Off => "Blocking is off",
        _ => "Blocking status unknown",
    };

    private static string Left(TimeSpan time) => time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    public void Show(BlockingStatus status)
    {
        _status = status;
        if (IsOff && status.Until is not null) _clock.Start(); else _clock.Stop();
        Changed(nameof(State), nameof(IsOn), nameof(IsOff), nameof(Text));
    }

    private void Set(bool on, TimeSpan? duration) => _ = Change(async client =>
    {
        var status = await client.SetBlockingAsync(on, duration);
        Shell.ShowBlocking(status);
        return on ? "Blocking is back on." : duration is null ? "Blocking is off until you turn it back on." : $"Blocking is paused for {duration.Value.TotalMinutes:0} minutes.";
    });

    public override Task LoadAsync() => Task.CompletedTask;
    public override void Clear() => Show(new BlockingStatus(BlockingState.Unknown, null));
}

public sealed record QueryRow(Query Query)
{
    public string Time => Query.Time.ToString("T");
    public string Domain => Query.Domain;
    public string Detail => $"{Query.Client} · {Query.Status}";
    public bool IsBlocked => Query.Verdict != Verdict.Allowed;
    public bool OffersAllow => Query is { Verdict: Verdict.Blocked, CanAct: true };
    public bool OffersBlock => Query is { Verdict: Verdict.Allowed, CanAct: true };
    public bool OffersWhy => OffersAllow;
    public string Tip => $"{Query.Domain}\n{Query.Type} query from {Query.Client}\n{Query.Status}";
}

public sealed class QueriesPage : Page
{
    private bool _blockedOnly = true;
    private string _filter = "";
    private IReadOnlyList<QueryRow>? _rows;

    public QueriesPage(ShellViewModel shell) : base(shell)
    {
        Allow = When<QueryRow>(q => _ = Shell.Domains.SetRule(q.Domain, allow: true));
        Block = When<QueryRow>(q => _ = Shell.Domains.SetRule(q.Domain, allow: false));
        Why = new Command<QueryRow>(q => Shell.Domains.LookUp(q.Domain));
    }

    public Command<QueryRow> Allow { get; }
    public Command<QueryRow> Block { get; }
    public Command<QueryRow> Why { get; }

    public bool BlockedOnly
    {
        get => _blockedOnly;
        set { if (Set(ref _blockedOnly, value)) { Changed(nameof(All)); _ = LoadAsync(); } }
    }
    public bool All { get => !BlockedOnly; set => BlockedOnly = !value; }
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) _ = LoadAsync(); } }
    public IReadOnlyList<QueryRow>? Rows { get => _rows; private set { Set(ref _rows, value); Changed(nameof(Empty)); } }
    public string? Empty => _rows is null ? "asking your Pi-hole…" : _rows.Count == 0 ? "nothing found" : null;

    public override Task LoadAsync() => Read(c => c.QueriesAsync(BlockedOnly, Filter), found => Rows = [.. found.Select(q => new QueryRow(q))]);
    public override void Clear() => Rows = null;
}

public sealed record RuleRow(DomainRule Rule)
{
    public string Name => Rule.Name;
    public string Tag => Rule.Allow ? "allow" : "block";
    public bool IsAllow => Rule.Allow;
    public string Detail => string.Join(" · ", new[] { Rule.Regex ? "pattern" : null, Rule.Enabled ? null : "off", Translated(Rule.Comment) }.Where(s => !string.IsNullOrEmpty(s)));
    public bool HasDetail => Detail.Length > 0;
    private static string? Translated(string? comment) => comment?.ReplaceLineEndings(" ");
}

public sealed class DomainsPage : Page
{
    private const int MostRows = 200;
    private string _domain = "";
    private string? _verdict;
    private IReadOnlyList<string> _reasons = [];
    private IReadOnlyList<RuleRow>? _rules;
    private int _total;

    public DomainsPage(ShellViewModel shell) : base(shell)
    {
        Check = new Command(() => { if (Typed() is { } d) LookUp(d); }, () => Shell.Client is not null);
        Allow = When(() => { if (Typed() is { } d) _ = SetRule(d, allow: true); });
        Block = When(() => { if (Typed() is { } d) _ = SetRule(d, allow: false); });
        TopRule = When<RankedRow>(r => _ = SetRule(r.Name, allow: r.Offer == "allow"), r => r.HasOffer && DomainName.Read(r.Name) == r.Name);
        Remove = When<RuleRow>(r => _ = Change(async c =>
        {
            await c.RemoveRuleAsync(r.Rule);
            Verdict = null;
            return $"Removed the rule for {r.Name}.";
        }));
    }

    public Command Check { get; }
    public Command Allow { get; }
    public Command Block { get; }
    public Command<RankedRow> TopRule { get; }
    public Command<RuleRow> Remove { get; }

    public string Domain { get => _domain; set { if (Set(ref _domain, value)) Verdict = null; } }
    public string? Verdict { get => _verdict; private set { Set(ref _verdict, value); Changed(nameof(HasVerdict)); } }
    public bool HasVerdict => _verdict is not null;
    public IReadOnlyList<string> Reasons { get => _reasons; private set => Set(ref _reasons, value); }
    public IReadOnlyList<RuleRow>? Rules { get => _rules; private set { Set(ref _rules, value); Changed(nameof(Empty), nameof(Count)); } }
    public string? Empty => _rules is null ? "asking your Pi-hole…" : _rules.Count == 0 ? "no rules yet" : null;
    public string Count => _rules is null ? "" : _total > MostRows ? $"first {MostRows} of {_total:N0}" : _total.ToString("N0");

    private string? Typed()
    {
        if (DomainName.Read(Domain) is { } name) return name;
        Shell.Say("Enter a domain, such as ads.example.com.", good: false);
        return null;
    }

    public void LookUp(string domain)
    {
        Shell.Tab = Tab.Domains;
        Domain = domain;
        _ = CheckAsync(domain);
    }

    private async Task CheckAsync(string domain)
    {
        // Not through Read, whose last-one-wins would drop the rules that load at the same time.
        if (Shell.Client is not { } client) return;
        try
        {
            var found = await client.LookUpAsync(domain);
            if (!ReferenceEquals(client, Shell.Client) || DomainName.Read(Domain) != domain) return;
            (Reasons, Verdict) = ([.. Explain(found)], Judge(found));
        }
        catch (PiholeException e) { Shell.Say(e.Message, good: false); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    private static string Judge(Lookup found)
    {
        var (rules, lists) = (found.Rules.Where(r => r.Enabled).ToList(), found.Lists.Where(l => l.Enabled).ToList());
        if (rules.Any(r => r.Allow)) return "Allowed by your own rule";
        if (rules.Any(r => r is { Allow: false, Regex: false })) return "Blocked by your own rule";
        if (lists.Any(l => l.Allow)) return "On an allowlist";
        if (lists.Count > 0) return lists.Count == 1 ? "Blocked: it's on a blocklist" : $"Blocked: it's on {lists.Count} blocklists";
        if (rules.Count > 0) return "Blocked by your own pattern";
        return "Not blocked: no rule or list has it";
    }

    private static IEnumerable<string> Explain(Lookup found) =>
        found.Rules.Select(r => $"{(r.Allow ? "allow" : "block")} rule  {r.Name}{(r.Enabled ? "" : "  (off)")}")
            .Concat(found.Lists.Select(l => $"{(l.Allow ? "allowlist" : "blocklist")}  {l.Name}{(l.Enabled ? "" : "  (off)")}"));

    public async Task SetRule(string domain, bool allow)
    {
        await Change(async c => (await c.SetRuleAsync(domain, allow), allow) switch
        {
            (RuleChange.AlreadyThere, _) => $"{domain} already has {(allow ? "an allow" : "a block")} rule.",
            (RuleChange.ReplacedOpposite, _) => $"{domain} is now blocked. Its allow rule was removed.",
            (_, true) => $"{domain} is now allowed. You can undo that under Domains.",
            _ => $"{domain} is now blocked. You can undo that under Domains.",
        });
        if (HasVerdict && DomainName.Read(Domain) == domain) await CheckAsync(domain);
    }

    public override Task LoadAsync() => Read(c => c.RulesAsync(), found =>
    {
        _total = found.Count;
        Rules = [.. found.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Take(MostRows).Select(r => new RuleRow(r))];
    });
    public override void Clear() { Rules = null; Verdict = null; }
}

/// <param name="Switch">Called when the checkbox changes, however that was done: a screen reader doesn't click.</param>
public sealed record ListRow(BlockList List, Action<ListRow> Switch)
{
    public bool Enabled { get => List.Enabled; set { if (value != List.Enabled) Switch(this); } }
    public string Title => string.IsNullOrWhiteSpace(List.Comment) || List.Comment == "Added by SINKHOLE"
        ? Uri.TryCreate(List.Key, UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.Host : List.Name
        : List.Comment.ReplaceLineEndings(" ");
    public string Address => List.Name;
    public bool Failed => List.Failed;
    public string Detail => (List.Allow ? "allowlist · " : "") + (List.Failed ? "last download failed"
        : List.Updated is { } at ? $"{List.Domains:N0} domains · {at:d}" : "not downloaded yet, use Update now");
}

public sealed class ListsPage : Page
{
    private string _address = "";
    private string? _progress;
    private IReadOnlyList<ListRow>? _rows;

    public ListsPage(ShellViewModel shell) : base(shell)
    {
        Add = When(AddList);
        Remove = When<ListRow>(r => _ = Change(async c => { await c.RemoveListAsync(r.List); return $"Removed {r.Title}. Its domains go at the next update."; }));
        Update = When(() => _ = Change(UpdateAsync));
    }

    public Command Add { get; }
    public Command<ListRow> Remove { get; }
    public Command Update { get; }

    public string Address { get => _address; set => Set(ref _address, value); }
    public string? Progress { get => _progress; private set { Set(ref _progress, value); Changed(nameof(Updating)); } }
    public bool Updating => _progress is not null;
    public IReadOnlyList<ListRow>? Rows { get => _rows; private set { Set(ref _rows, value); Changed(nameof(Empty)); } }
    public string? Empty => _rows is null ? "asking your Pi-hole…" : _rows.Count == 0 ? "no lists yet" : null;

    private void Toggle(ListRow row) => _ = Change(async c =>
    {
        await c.SetListEnabledAsync(row.List, !row.List.Enabled);
        return row.List.Enabled ? $"{row.Title} is off." : $"{row.Title} is on. If it was off during the last update, use Update now.";
    });

    private void AddList()
    {
        var address = Address.Trim();
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || address.Any(char.IsWhiteSpace))
        {
            Shell.Say("Enter the list's web address, starting with https://.", good: false);
            return;
        }
        _ = Change(async c =>
        {
            await c.AddListAsync(address);
            Address = "";
            return "List added. Use Update now to download it.";
        });
    }

    private async Task<string> UpdateAsync(PiholeClient client)
    {
        Progress = "starting…";
        try
        {
            var failures = await client.UpdateListsAsync(new Progress<string>(line => { if (Updating) Progress = line; }));
            return failures.Count switch
            {
                0 => "Blocklists updated.",
                1 => $"Updated, with one problem: {failures[0]}",
                _ => $"Updated, with {failures.Count} problems. The first: {failures[0]}",
            };
        }
        finally { Progress = null; }
    }

    public override Task LoadAsync() => Read(c => c.ListsAsync(), found => Rows = [.. found.Select(l => new ListRow(l, Toggle))]);
    public override void Clear() => Rows = null;
}

public sealed record DnsRow(DnsRecord Record)
{
    public string Name => Record.Name;
    public string Target => Record.Target;
    public string Kind => Record.IsAlias ? "alias" : "address";
}

public sealed class DnsPage : Page
{
    private string _name = "";
    private string _target = "";
    private IReadOnlyList<DnsRow>? _rows;

    public DnsPage(ShellViewModel shell) : base(shell)
    {
        Add = When(AddRecord, () => Shell.CanConfigure);
        Remove = When<DnsRow>(r => _ = Change(async c => { await c.RemoveDnsRecordAsync(r.Record); if (r.Record.IsAlias) await RestartedAsync(c); return $"Removed {r.Name}."; }), _ => Shell.CanConfigure);
    }

    public Command Add { get; }
    public Command<DnsRow> Remove { get; }

    public string Name { get => _name; set => Set(ref _name, value); }
    public string Target { get => _target; set { if (Set(ref _target, value)) Changed(nameof(IsAlias)); } }
    public bool IsAlias => Target.Trim().Length > 1 && !IPAddress.TryParse(Target.Trim(), out _) && Target.Any(char.IsLetter) && !Target.Contains(':');
    public IReadOnlyList<DnsRow>? Rows { get => _rows; private set { Set(ref _rows, value); Changed(nameof(Empty)); } }
    public string? Empty => _rows is null ? "asking your Pi-hole…" : _rows.Count == 0 ? "no local names yet" : null;

    private void AddRecord()
    {
        var target = IPAddress.TryParse(Target.Trim(), out var ip) && Target.Any(c => c is '.' or ':') ? ip.ToString() : IsAlias ? DomainName.Read(Target) : null;
        if (DomainName.Read(Name) is not { } name || target is null)
        {
            Shell.Say("Enter a name, such as nas.home, and the address or name it points to.", good: false);
            return;
        }
        _ = Change(async c =>
        {
            await c.AddDnsRecordAsync(name, target);
            if (!IPAddress.TryParse(target, out _)) await RestartedAsync(c);
            (Name, Target) = ("", "");
            return $"{name} now points to {target}.";
        });
    }

    /// <summary>Pi-hole restarts its DNS after a change to an alias. Wait for it, so that isn't reported as an outage.</summary>
    private static async Task RestartedAsync(PiholeClient client)
    {
        for (var tries = 0; tries < 8; tries++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            try { await client.DnsRecordsAsync(); return; }
            catch (PiholeException e) when (!e.NeedsAttention) { }
        }
    }

    public override Task LoadAsync() => Read(c => c.DnsRecordsAsync(), found => Rows = [.. found.Select(r => new DnsRow(r))]);
    public override void Clear() => (Rows, Name, Target) = (null, "", "");
}
