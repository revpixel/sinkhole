using System.Windows;
using System.Windows.Media;
using Sinkhole.App.Controls;
using Sinkhole.Core;

namespace Sinkhole.App;

public sealed record RankedRow(int Place, string Name, string? Detail, string Count, string Share, double Fraction, bool OffersAllow)
{
    public string Tip => Detail is null ? $"{Name}\n{Count} queries ({Share})" : $"{Name} ({Detail})\n{Count} queries ({Share})";
}

public sealed record LegendRow(string Name, Brush Brush, string Total);

/// <summary>One snapshot, worded and coloured for the screen.</summary>
public sealed class DashboardViewModel : Observable
{
    // Remembered for as long as the app runs, across refreshes.
    private static bool s_rankAll;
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
        Domains = Rows(data.BlockedDomains, data.Totals.Blocked, offersAllow: true);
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
    public IReadOnlyList<RankedRow> Domains { get; }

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

    private static List<LegendRow> Legend(ChartData chart) =>
        [.. chart.Series.Select(s => new LegendRow(s.Name, s.Brush, s.Values.Sum().ToString("N0")))];

    private static List<RankedRow> Rows(IReadOnlyList<Ranked> entries, long total, bool offersAllow = false)
    {
        var most = entries.Count > 0 ? entries[0].Count : 1;
        return [.. entries.Select((e, i) => new RankedRow(i + 1, e.Name, e.Detail, e.Count.ToString("N0"),
            total > 0 ? ((double)e.Count / total).ToString("P1") : "", (double)e.Count / most, offersAllow))];
    }
}
