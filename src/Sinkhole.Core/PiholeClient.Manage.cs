using System.Net;
using System.Text.Json;

namespace Sinkhole.Core;

// Everything beyond the statistics: the query log, and the few things SINKHOLE can change.
public sealed partial class PiholeClient
{
    private const int QueryCount = 100;
    private static readonly TimeSpan LongestUpdate = TimeSpan.FromMinutes(10);

    /// <summary>Off until the user turns it on. While it is off, nothing here can change the Pi-hole.</summary>
    public bool AllowChanges { get; set; }

    public async Task<IReadOnlyList<Query>> QueriesAsync(bool blockedOnly, string? containing, CancellationToken cancel = default)
    {
        var path = $"queries?length={QueryCount}";
        if (blockedOnly) path += "&upstream=blocklist";
        if (!string.IsNullOrWhiteSpace(containing)) path += $"&domain={Uri.EscapeDataString($"*{containing.Trim()}*")}";
        return Translate.Queries(await GetAsync<QueriesReply>(path, cancel));
    }

    public async Task<IReadOnlyList<DomainRule>> RulesAsync(CancellationToken cancel = default) =>
        Translate.Rules((await GetAsync<RulesReply>("domains", cancel)).Domains);

    public async Task<IReadOnlyList<BlockList>> ListsAsync(CancellationToken cancel = default) =>
        Translate.Lists((await GetAsync<ListsReply>("lists", cancel)).Lists);

    /// <summary>Which rules and lists have this exact domain.</summary>
    public async Task<Lookup> LookUpAsync(string domain, CancellationToken cancel = default)
    {
        var found = (await GetAsync<SearchReply>($"search/{Uri.EscapeDataString(domain)}?N=50", cancel)).Search;
        // A list can hold a domain more than once, for example as "||domain^" as well.
        return new Lookup(domain, Translate.Rules(found?.Domains), [.. Translate.Lists(found?.Gravity).DistinctBy(l => (l.Key, l.Allow))]);
    }

    public async Task<IReadOnlyList<DnsRecord>> DnsRecordsAsync(CancellationToken cancel = default)
    {
        var hosts = await GetAsync<DnsReply>("config/dns/hosts", cancel);
        var aliases = await GetAsync<DnsReply>("config/dns/cnameRecords", cancel);
        return Translate.DnsRecords(hosts.Config?.Dns?.Hosts, aliases.Config?.Dns?.CnameRecords);
    }

    public async Task<BlockingStatus> BlockingAsync(CancellationToken cancel = default) =>
        Translate.BlockingStatus(await GetAsync<BlockingReply>("dns/blocking", cancel), DateTimeOffset.Now);

    /// <param name="duration">After this long the Pi-hole switches back by itself. Null for until someone does.</param>
    public async Task<BlockingStatus> SetBlockingAsync(bool on, TimeSpan? duration)
    {
        using var response = await ChangeAsync(HttpMethod.Post, "dns/blocking", new { blocking = on, timer = duration?.TotalSeconds });
        return Translate.BlockingStatus(await ParseAsync<BlockingReply>(response, CancellationToken.None), DateTimeOffset.Now);
    }

    public async Task<RuleChange> SetRuleAsync(string domain, bool allow)
    {
        var exact = (await RulesAsync()).Where(r => !r.Regex && string.Equals(r.Key, domain, StringComparison.OrdinalIgnoreCase)).ToList();
        var same = exact.FirstOrDefault(r => r.Allow == allow);
        var result = same is { Enabled: true } ? RuleChange.AlreadyThere : RuleChange.Added;
        if (same is null)
            (await ChangeAsync(HttpMethod.Post, $"domains/{(allow ? "allow" : "deny")}/exact", new { domain, comment = "Added by SINKHOLE", enabled = true })).Dispose();
        else if (!same.Enabled)
            (await ChangeAsync(HttpMethod.Put, RulePath(same),
                new { type = allow ? "allow" : "deny", kind = "exact", comment = same.Comment, groups = same.Groups, enabled = true })).Dispose();

        // An allow rule beats a deny rule, so a leftover one would make blocking do nothing. The other way round does no harm.
        if (!allow && exact.FirstOrDefault(r => r.Allow) is { } opposite)
        {
            await RemoveRuleAsync(opposite);
            result = RuleChange.ReplacedOpposite;
        }
        return result;
    }

    public async Task RemoveRuleAsync(DomainRule rule) => (await ChangeAsync(HttpMethod.Delete, RulePath(rule))).Dispose();

    public async Task AddListAsync(string address) =>
        (await ChangeAsync(HttpMethod.Post, "lists?type=block", new { address, type = "block", comment = "Added by SINKHOLE", enabled = true })).Dispose();

    // PUT replaces the entry, so its comment and groups have to be sent back too.
    public async Task SetListEnabledAsync(BlockList list, bool enabled) =>
        (await ChangeAsync(HttpMethod.Put, ListPath(list),
            new { type = list.Allow ? "allow" : "block", comment = list.Comment, groups = list.Groups, enabled })).Dispose();

    public async Task RemoveListAsync(BlockList list) => (await ChangeAsync(HttpMethod.Delete, ListPath(list))).Dispose();

    /// <summary>Downloads every list again, which can take minutes.</summary>
    /// <returns>The lines in which the Pi-hole reported a failure.</returns>
    public async Task<IReadOnlyList<string>> UpdateListsAsync(IProgress<string> progress)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        limit.CancelAfter(LongestUpdate);
        using var response = await ChangeAsync(HttpMethod.Post, "action/gravity", streamed: true);
        var failures = new List<string>();
        try
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(limit.Token));
            while (await reader.ReadLineAsync(limit.Token) is { } raw)
            {
                var line = Translate.Clean(raw);
                if (line.Length == 0) continue;
                var text = line.StartsWith('[') && line.IndexOf(']') is > 0 and < 5 and var end ? line[(end + 1)..].Trim() : line;
                if (line.StartsWith("[✗]", StringComparison.Ordinal)) failures.Add(text);
                progress.Report(text);
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException)
        {
            throw new PiholeException(Fault.Unreachable, "The connection was lost during the update. The Pi-hole may still be finishing it.");
        }
        catch (OperationCanceledException) when (!_closing.IsCancellationRequested)
        {
            throw new PiholeException(Fault.TimedOut, "The update is taking very long. The Pi-hole may still be finishing it.");
        }
        return failures;
    }

    /// <param name="target">An IP address, or another name to make an alias (CNAME) for.</param>
    public async Task AddDnsRecordAsync(string name, string target)
    {
        var path = IPAddress.TryParse(target, out _) ? "hosts/" + Uri.EscapeDataString($"{target} {name}") : "cnameRecords/" + Uri.EscapeDataString($"{name},{target}");
        (await ChangeAsync(HttpMethod.Put, "config/dns/" + path)).Dispose();
    }

    public async Task RemoveDnsRecordAsync(DnsRecord record) =>
        (await ChangeAsync(HttpMethod.Delete, $"config/dns/{(record.IsAlias ? "cnameRecords" : "hosts")}/{Uri.EscapeDataString(record.Key)}")).Dispose();

    private static string RulePath(DomainRule rule) =>
        $"domains/{(rule.Allow ? "allow" : "deny")}/{(rule.Regex ? "regex" : "exact")}/{Uri.EscapeDataString(rule.Key)}";

    private static string ListPath(BlockList list) => $"lists/{Uri.EscapeDataString(list.Key)}?type={(list.Allow ? "allow" : "block")}";

    /// <summary>The only way SINKHOLE changes anything on the Pi-hole.</summary>
    private async Task<HttpResponseMessage> ChangeAsync(HttpMethod method, string path, object? body = null, bool streamed = false)
    {
        if (!AllowChanges) throw new PiholeException(Fault.Refused, "Changes are turned off in Settings.");
        var response = await SignedAsync(method, path, body, streamed, CancellationToken.None);
        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) throw new PiholeException(Fault.Refused, "The Pi-hole doesn't have that entry any more.");
            if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Conflict)) ThrowIfUnusable(response);
            var error = (await ParseAsync<AuthReply>(response, CancellationToken.None)).Error;
            var message = Translate.Clean(error?.Message);
            var hint = error?.Hint.ValueKind == JsonValueKind.String ? Translate.Clean(error.Hint.GetString()) : "";
            var said = hint.Length > 0 ? $"{message}: {hint}" : message;
            if (said.Length > 220) said = said[..219] + "…";
            throw new PiholeException(Fault.Refused, said.Length > 0 ? $"The Pi-hole refused: {said}" : "The Pi-hole refused that change.");
        }
    }
}
