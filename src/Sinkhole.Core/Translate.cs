using System.Text.Json;

namespace Sinkhole.Core;

/// <summary>Turns the Pi-hole's replies into the shapes the dashboard draws.</summary>
internal static class Translate
{
    /// <summary>Clients that get their own colour; everyone else is added together.</summary>
    public const int NamedClients = 4;

    /// <summary>The address Pi-hole uses for its own "other clients" total.</summary>
    private const string PiholeRest = "0.0.0.0";

    /// <summary>A day in ten-minute slots is 144. Far more than that isn't a Pi-hole's history.</summary>
    private const int MostSlots = 2000;

    public static Snapshot Snapshot(SummaryReply summary, HistoryReply history, ClientHistoryReply activity, DomainsReply domains,
        DomainsReply allowed, UpstreamsReply? upstreams, PaddReply? padd,
        ClientsReply byBlocked, ClientsReply byQueries, BlockingReply blocking, Access access, DateTimeOffset now) => new(
            Totals(summary),
            BlockingStatus(blocking, now),
            Traffic(history),
            Domains(domains),
            Domains(allowed),
            Rank(Clients(byBlocked)),
            Rank(Clients(byQueries)),
            Activity(activity),
            [.. (summary.Queries?.Types ?? []).Where(t => t.Value > 0).OrderByDescending(t => t.Value).Select(t => new Ranked(Clean(t.Key), null, t.Value))],
            Upstreams(upstreams),
            padd is null ? null : Server(padd),
            access,
            now);

    private static List<Ranked> Domains(DomainsReply reply) => Rank((reply.Domains ?? []).Select(d => new Ranked(Clean(d.Domain), null, d.Count)));

    private static List<Upstream> Upstreams(UpstreamsReply? reply) => [.. (reply?.Upstreams ?? []).Where(u => u.Count > 0).Select(u =>
    {
        var (ip, name) = (Clean(u.Ip), Clean(u.Name));
        if (u.Port < 0 && ip is "blocklist" or "cache")
            return new Upstream(ip == "cache" ? AnsweredBy.Cache : AnsweredBy.Blocklist, ip, null, u.Count, null);
        var address = u.Port > 0 ? $"{ip}#{u.Port}" : ip;
        return new Upstream(AnsweredBy.Server, name.Length > 0 ? name : address, address, u.Count,
            u.Statistics?.Response is > 0 and < 3600 ? TimeSpan.FromSeconds(u.Statistics.Response.Value) : null);
    }).OrderBy(u => u.By).ThenByDescending(u => u.Count)];

    private static ServerStatus Server(PaddReply reply)
    {
        static string? Word(string? text) => Clean(text) is { Length: > 0 } clean ? clean : null;
        return new ServerStatus(Word(reply.NodeName), reply.Queries?.QueryFrequency, reply.System?.Cpu?.Load?.Raw ?? [], reply.System?.Memory?.Ram?.Used,
            reply.System?.Uptime is > 0 and < 1e10 ? TimeSpan.FromSeconds(reply.System.Uptime.Value) : null,
            Word(reply.Version?.Core?.Local?.Version), Word(reply.Version?.Ftl?.Local?.Version), Word(reply.Version?.Web?.Local?.Version));
    }

    public static BlockingStatus BlockingStatus(BlockingReply reply, DateTimeOffset now) =>
        new(Blocking(reply), reply.Timer is > 0 and < 1e8 ? now.AddSeconds(reply.Timer.Value) : null);

    public static List<Query> Queries(QueriesReply reply) => [.. (reply.Queries ?? []).OrderByDescending(q => q.Time).Select(q =>
    {
        var (name, domain, status) = (Clean(q.Client?.Name), Clean(q.Domain), q.Status ?? "");
        var (verdict, words) = status switch
        {
            "GRAVITY" => (Verdict.Blocked, "on a blocklist"),
            "GRAVITY_CNAME" => (Verdict.Blocked, "points to a name on a blocklist"),
            "DENYLIST" or "REGEX" => (Verdict.Blocked, "blocked by your rule"),
            "DENYLIST_CNAME" or "REGEX_CNAME" => (Verdict.Blocked, "points to a name your rule blocks"),
            // No rule of this Pi-hole's can undo these.
            "SPECIAL_DOMAIN" => (Verdict.BlockedUpstream, "blocked by a Pi-hole setting"),
            _ when status.StartsWith("EXTERNAL_BLOCKED", StringComparison.Ordinal) => (Verdict.BlockedUpstream, "blocked by your DNS provider"),
            "CACHE" or "CACHE_STALE" => (Verdict.Allowed, "answered from memory"),
            _ => (Verdict.Allowed, "allowed"),
        };
        return new Query(Time(q.Time), domain, name.Length > 0 ? name : Clean(q.Client?.Ip), Clean(q.Type), verdict, words,
            CanAct: domain == q.Domain && DomainName.Read(domain) == domain);
    })];

    public static List<DomainRule> Rules(List<RulesReply.Entry>? entries) => [.. (entries ?? []).Where(e => !string.IsNullOrEmpty(e.Domain))
        .Select(e => new DomainRule(e.Domain!, Clean(e.Domain), e.Type == "allow", e.Kind == "regex", e.Enabled, e.Comment, e.Groups ?? []))];

    public static List<BlockList> Lists(List<ListsReply.Entry>? entries) => [.. (entries ?? []).Where(e => !string.IsNullOrEmpty(e.Address))
        .Select(e => new BlockList(e.Address!, Clean(e.Address), e.Type == "allow", e.Enabled, e.Comment, e.Groups ?? [], e.Number ?? 0,
            e.DateUpdated is > 0 ? Time(e.DateUpdated.Value) : null, Failed: e.Status is 3 or 4))];

    public static List<DnsRecord> DnsRecords(List<string>? hosts, List<string>? aliases)
    {
        var records = new List<DnsRecord>();
        foreach (var line in hosts ?? [])
        {
            // "192.168.1.5 nas nas.home # comment"
            var parts = Clean(line.Replace('\t', ' ')).Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0) records.Add(new DnsRecord(line, string.Join(' ', parts.Skip(1)), parts[0], IsAlias: false));
        }
        foreach (var line in aliases ?? [])
        {
            // "alias[,alias...],target[,seconds]"
            var parts = Clean(line).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
            if (parts.Count > 2 && parts[^1].All(char.IsAsciiDigit)) parts.RemoveAt(parts.Count - 1);
            if (parts.Count > 1) records.Add(new DnsRecord(line, string.Join(' ', parts.SkipLast(1)), parts[^1], IsAlias: true));
        }
        return [.. records.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private static Totals Totals(SummaryReply reply)
    {
        if (reply.Queries is not { Total: { } total, Blocked: { } blocked } queries) throw PiholeClient.NotPihole();
        var percent = queries.PercentBlocked ?? (total > 0 ? 100.0 * blocked / total : 0);
        return new Totals(total, blocked, Math.Clamp(percent, 0, 100), reply.Gravity?.DomainsBeingBlocked ?? 0, reply.Clients?.Active ?? 0);
    }

    private static BlockingState Blocking(BlockingReply reply) => reply.Blocking.ValueKind switch
    {
        JsonValueKind.True => BlockingState.On,
        JsonValueKind.False => BlockingState.Off,
        JsonValueKind.String => reply.Blocking.GetString() switch
        {
            "enabled" => BlockingState.On,
            "disabled" => BlockingState.Off,
            _ => BlockingState.Unknown,
        },
        _ => BlockingState.Unknown,
    };

    private static List<TrafficSlot> Traffic(HistoryReply reply) =>
        [.. (reply.History ?? []).OrderBy(s => s.Timestamp).TakeLast(MostSlots)
            .Select(s => new TrafficSlot(Time(s.Timestamp), Math.Max(0, s.Total - s.Blocked), Math.Max(0, s.Blocked)))];

    private static IEnumerable<Ranked> Clients(ClientsReply reply) => (reply.Clients ?? []).Select(c =>
    {
        var (name, address) = (Clean(c.Name), Clean(c.Ip));
        return name.Length == 0 || name == address ? new Ranked(address, null, c.Count) : new Ranked(name, address, c.Count);
    });

    private static List<Ranked> Rank(IEnumerable<Ranked> entries) =>
        [.. entries.Where(e => e.Name.Length > 0 && e.Count > 0).OrderByDescending(e => e.Count).Take(10)];

    private static ClientActivity Activity(ClientHistoryReply reply)
    {
        var slots = (reply.History ?? []).OrderBy(s => s.Timestamp).TakeLast(MostSlots).ToList();
        var known = reply.Clients ?? [];
        var totals = new Dictionary<string, long>();
        foreach (var (address, count) in slots.SelectMany(s => s.Data ?? []))
            totals[address] = totals.GetValueOrDefault(address) + count;

        // Ties go by address, so a client doesn't swap colours between refreshes for no reason.
        var named = totals.Where(t => t.Key != PiholeRest && t.Value > 0)
            .OrderByDescending(t => t.Value).ThenBy(t => t.Key, StringComparer.Ordinal)
            .Take(NamedClients).Select(t => t.Key).ToList();

        var series = named.Select(address =>
        {
            var name = Clean(known.GetValueOrDefault(address)?.Name);
            return new ClientSeries(name.Length > 0 ? name : address, name.Length > 0 && name != address ? address : null,
                [.. slots.Select(s => s.Data?.GetValueOrDefault(address) ?? 0)], IsRest: false);
        }).ToList();

        var rest = slots.Select(s => (s.Data ?? []).Where(d => !named.Contains(d.Key)).Sum(d => d.Value)).ToList();
        if (rest.Any(count => count > 0)) series.Add(new ClientSeries("Everyone else", null, rest, IsRest: true));
        return new ClientActivity([.. slots.Select(s => Time(s.Timestamp))], series);
    }

    private static DateTimeOffset Time(double unixSeconds) =>
        DateTimeOffset.FromUnixTimeSeconds((long)Math.Clamp(unixSeconds, 0, 253402300799)).ToLocalTime();

    /// <summary>
    /// Names come from devices on the network. Control and direction-changing characters could disguise one name as
    /// another, so they're removed.
    /// </summary>
    public static string Clean(string? text) =>
        new string([.. (text ?? "").Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)]).Trim();
}
