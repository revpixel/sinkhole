using System.Windows;
using System.Windows.Media;
using Sinkhole.App.Controls;
using Sinkhole.Core;

namespace Sinkhole.App;

public sealed record RankedRow(int Place, string Name, string? Detail, string Count, string Share, double Fraction, string? Offer)
{
    /// <summary>"allow", "block" or neither.</summary>
    public bool HasOffer => Offer is not null;
    public string Tip => Detail is null ? $"{Name}\n{Count} queries ({Share})" : $"{Name} ({Detail})\n{Count} queries ({Share})";
}

public sealed record ShareRow(string Name, Brush Brush, string Share, string Tip);

public sealed record Fact(string Label, string Value, string? Tip = null);

public sealed record LegendRow(string Name, Brush Brush, string Total);

/// <summary>One snapshot, worded and coloured for the screen.</summary>
public sealed class DashboardViewModel : Observable
{
    // Remembered for as long as the app runs, across refreshes.
    private static bool s_rankAll;
    private static bool s_showAllowed;
    private readonly Snapshot _data;

    public DashboardViewModel(Snapshot data)
    {
        _data = data;
        Traffic = new ChartData([.. data.Traffic.Select(t => t.Start)],
        [
            new ChartSeries("Blocked", Paint("Series2"), [.. data.Traffic.Select(t => t.Blocked)]),
            new ChartSeries("Allowed", Paint("Series1"), [.. data.Traffic.Select(t => t.Allowed)]),
        ]);
        Activity = new ChartData(data.Activity.Times,
            [.. data.Activity.Series.Select((s, i) => new ChartSeries(s.Name, Paint(s.IsRest ? "SeriesRest" : $"Series{i + 1}"), s.Counts))]);
        TrafficLegend = Legend(Traffic);
        ActivityLegend = Legend(Activity);

        (TypeSlices, TypeRows) = Shares([.. data.QueryTypes.Select(t => new Share(t.Name, t.Count, TypeColor(t.Name), $"{t.Name}\n{t.Count:N0} queries"))]);
        // Big providers give several servers one name. Then the address comes first.
        var shared = data.Upstreams.CountBy(u => u.Name).Where(n => n.Value > 1).Select(n => n.Key).ToHashSet();
        var servers = 0;
        (UpstreamSlices, UpstreamRows) = Shares([.. data.Upstreams.Select(u => u.By switch
        {
            AnsweredBy.Blocklist => new Share("blocked", u.Count, "Series2", $"Blocked by your Pi-hole\n{u.Count:N0} queries"),
            AnsweredBy.Cache => new Share("cache", u.Count, "Series1", $"Answered from your Pi-hole's memory\n{u.Count:N0} queries"),
            _ => new Share(shared.Contains(u.Name) ? $"{u.Address?.Split('#')[0]} · {u.Name}" : u.Name, u.Count, ++servers <= 2 ? $"Series{servers + 2}" : "SeriesRest",
                $"{u.Name}\n{u.Address}\n{u.Count:N0} queries" + (u.Response is { } time ? $"\n{time.TotalMilliseconds:0.#} ms on average" : "")),
        })]);
        Server = [.. Facts(data.Server)];
    }

    public string Percent => _data.Totals.BlockedPercent.ToString("0.0");
    public double PercentFraction => _data.Totals.BlockedPercent / 100;
    public string Queries => _data.Totals.Queries.ToString("N0");
    public string Blocked => _data.Totals.Blocked.ToString("N0");
    public string Listed => _data.Totals.ListedDomains.ToString("N0");
    public string Clients => _data.Totals.ActiveClients.ToString("N0");

    public ChartData Traffic { get; }
    public ChartData Activity { get; }
    public IReadOnlyList<LegendRow> TrafficLegend { get; }
    public IReadOnlyList<LegendRow> ActivityLegend { get; }
    public IReadOnlyList<Slice> TypeSlices { get; }
    public IReadOnlyList<ShareRow> TypeRows { get; }
    public IReadOnlyList<Slice> UpstreamSlices { get; }
    public IReadOnlyList<ShareRow> UpstreamRows { get; }
    public IReadOnlyList<Fact> Server { get; }
    public bool HasServer => Server.Count > 0;

    public bool ShowAllowed
    {
        get => s_showAllowed;
        set { if (Set(ref s_showAllowed, value)) Changed(nameof(ShowBlocked), nameof(Domains), nameof(DomainsColor)); }
    }
    public bool ShowBlocked { get => !ShowAllowed; set => ShowAllowed = !value; }
    public IReadOnlyList<RankedRow> Domains => ShowAllowed
        ? Rows(_data.AllowedDomains, _data.Totals.Queries - _data.Totals.Blocked, "block")
        : Rows(_data.BlockedDomains, _data.Totals.Blocked, "allow");
    public Brush DomainsColor => Paint(ShowAllowed ? "Series1" : "Series2");

    public bool RankAll
    {
        get => s_rankAll;
        set { if (Set(ref s_rankAll, value)) Changed(nameof(RankBlocked), nameof(TopClients), nameof(TopClientsColor)); }
    }
    public bool RankBlocked { get => !RankAll; set => RankAll = !value; }
    public IReadOnlyList<RankedRow> TopClients => RankAll
        ? Rows(_data.ClientsByQueries, _data.Totals.Queries)
        : Rows(_data.ClientsByBlocked, _data.Totals.Blocked);
    public Brush TopClientsColor => Paint(RankAll ? "Series1" : "Series2");

    private static Brush Paint(string key) => (Brush)Application.Current.FindResource(key);

    private sealed record Share(string Name, long Count, string Color, string Tip);

    /// <summary>The common types keep their colour whatever their order. The rest are one slice, but have their own rows.</summary>
    private static string TypeColor(string type) => type switch { "A" => "Series1", "AAAA" => "Series2", "HTTPS" => "Series3", "PTR" => "Series4", _ => "SeriesRest" };

    private static (List<Slice>, List<ShareRow>) Shares(List<Share> parts)
    {
        double total = Math.Max(1, parts.Sum(p => p.Count));
        var slices = parts.Where(p => p.Color != "SeriesRest").Select(p => new Slice(Short(p.Name), Paint(p.Color), p.Count / total)).ToList();
        var rest = parts.Where(p => p.Color == "SeriesRest").ToList();
        if (rest.Count > 0) slices.Add(new Slice(rest.Count == 1 ? Short(rest[0].Name) : "others", Paint("SeriesRest"), rest.Sum(p => p.Count) / total));
        return (slices, [.. parts.Select(p => new ShareRow(p.Name, Paint(p.Color), Percentage(p.Count / total), $"{p.Tip} ({Percentage(p.Count / total)})"))]);
    }

    // For the middle of the ring.
    private static string Short(string name) => name.Length <= 10 ? name : name[..9] + "…";
    private static string Percentage(double share) => share is > 0 and < 0.001 ? "<0.1%" : share.ToString("P1");

    private static IEnumerable<Fact> Facts(ServerStatus? server)
    {
        if (server is null) yield break;
        if (server.Host is { } host) yield return new Fact("NAME", host, host);
        if (server.QueriesPerSecond is { } rate) yield return new Fact("QUERIES A SECOND", rate.ToString("0.0"));
        if (server.Load.Count > 0)
            yield return new Fact("LOAD", string.Join("  ", server.Load.Select(l => l.ToString("0.00"))), "Over the last 1, 5 and 15 minutes");
        if (server.MemoryPercent is { } memory) yield return new Fact("MEMORY USED", (memory / 100).ToString("P1"));
        if (server.Uptime is { } up) yield return new Fact("UP FOR", up.TotalDays >= 1 ? $"{(int)up.TotalDays} d {up.Hours} h" : $"{up.Hours} h {up.Minutes} min");
        var versions = string.Join("  ", new[] { ("core", server.Core), ("FTL", server.Ftl), ("web", server.Web) }
            .Where(v => v.Item2 is not null).Select(v => $"{v.Item1} {v.Item2}"));
        if (versions.Length > 0) yield return new Fact("PI-HOLE VERSION", versions, versions);
    }

    private static List<LegendRow> Legend(ChartData chart) =>
        [.. chart.Series.Select(s => new LegendRow(s.Name, s.Brush, s.Values.Sum().ToString("N0")))];

    private static List<RankedRow> Rows(IReadOnlyList<Ranked> entries, long total, string? offer = null)
    {
        var most = entries.Count > 0 ? entries[0].Count : 1;
        return [.. entries.Select((e, i) => new RankedRow(i + 1, e.Name, e.Detail, e.Count.ToString("N0"),
            total > 0 ? ((double)e.Count / total).ToString("P1") : "", (double)e.Count / most, offer))];
    }
}
