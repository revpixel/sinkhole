namespace Sinkhole.Core;

/// <summary>Everything the dashboard shows, taken from the Pi-hole in one pass.</summary>
public sealed record Snapshot(
    Totals Totals,
    BlockingStatus Blocking,
    IReadOnlyList<TrafficSlot> Traffic,
    IReadOnlyList<Ranked> BlockedDomains,
    IReadOnlyList<Ranked> ClientsByBlocked,
    IReadOnlyList<Ranked> ClientsByQueries,
    ClientActivity Activity,
    Access Access,
    DateTimeOffset TakenAt);

public sealed record Totals(long Queries, long Blocked, double BlockedPercent, long ListedDomains, long ActiveClients);

public enum BlockingState { Unknown, On, Off }

public sealed record TrafficSlot(DateTimeOffset Start, long Allowed, long Blocked);

/// <param name="Detail">A second line of identity, such as the IP address behind a host name.</param>
public sealed record Ranked(string Name, string? Detail, long Count);

/// <summary>Queries per client over time. Each series has one value per entry in <paramref name="Times"/>.</summary>
public sealed record ClientActivity(IReadOnlyList<DateTimeOffset> Times, IReadOnlyList<ClientSeries> Series)
{
    public static ClientActivity Empty { get; } = new([], []);
}

/// <param name="IsRest">True for the series that adds up every client too small to get its own.</param>
public sealed record ClientSeries(string Name, string? Address, IReadOnlyList<long> Counts, bool IsRest);
