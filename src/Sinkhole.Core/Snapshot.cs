namespace Sinkhole.Core;

/// <summary>Everything the dashboard shows, taken from the Pi-hole in one pass.</summary>
public sealed record Snapshot(
    Totals Totals,
    BlockingStatus Blocking,
    IReadOnlyList<TrafficSlot> Traffic,
    IReadOnlyList<Ranked> BlockedDomains,
    IReadOnlyList<Ranked> AllowedDomains,
    IReadOnlyList<Ranked> ClientsByBlocked,
    IReadOnlyList<Ranked> ClientsByQueries,
    ClientActivity Activity,
    IReadOnlyList<Ranked> QueryTypes,
    IReadOnlyList<Upstream> Upstreams,
    ServerStatus? Server,
    Access Access,
    DateTimeOffset TakenAt);

public sealed record Totals(long Queries, long Blocked, double BlockedPercent, long ListedDomains, long ActiveClients);

public enum AnsweredBy { Blocklist, Cache, Server }

/// <summary>Where answers came from.</summary>
/// <param name="Address">Such as 1.1.1.1#53. Null for the Pi-hole itself.</param>
/// <param name="Response">How long it takes on average.</param>
public sealed record Upstream(AnsweredBy By, string Name, string? Address, long Count, TimeSpan? Response);

/// <summary>How the Pi-hole itself is doing. Null for whatever it doesn't say.</summary>
public sealed record ServerStatus(string? Host, double? QueriesPerSecond, IReadOnlyList<double> Load, double? MemoryPercent, TimeSpan? Uptime,
    string? Core, string? Ftl, string? Web);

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
