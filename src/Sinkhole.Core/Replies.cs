using System.Text.Json;

namespace Sinkhole.Core;

// The parts of the Pi-hole's JSON replies that SINKHOLE uses. Anything may be missing.

internal sealed record AuthReply(AuthReply.SessionPart? Session, AuthReply.ErrorPart? Error)
{
    internal sealed record SessionPart(bool Valid, bool Totp, string? Sid);
    internal sealed record ErrorPart(string? Key, string? Message);
}

internal sealed record SummaryReply(SummaryReply.QueryPart? Queries, SummaryReply.ClientPart? Clients, SummaryReply.GravityPart? Gravity)
{
    internal sealed record QueryPart(long? Total, long? Blocked, double? PercentBlocked);
    internal sealed record ClientPart(long Active);
    internal sealed record GravityPart(long DomainsBeingBlocked);
}

internal sealed record HistoryReply(List<HistoryReply.Slot>? History)
{
    internal sealed record Slot(double Timestamp, long Total, long Blocked);
}

internal sealed record DomainsReply(List<DomainsReply.Entry>? Domains)
{
    internal sealed record Entry(string? Domain, long Count);
}

internal sealed record ClientsReply(List<ClientsReply.Entry>? Clients)
{
    internal sealed record Entry(string? Ip, string? Name, long Count);
}

internal sealed record ClientHistoryReply(Dictionary<string, ClientHistoryReply.Client>? Clients, List<ClientHistoryReply.Slot>? History)
{
    internal sealed record Client(string? Name, long Total);
    internal sealed record Slot(double Timestamp, Dictionary<string, long>? Data);
}

/// <param name="Blocking">The specification says text ("enabled"); the overview page shows true or false. Both work.</param>
internal sealed record BlockingReply(JsonElement Blocking);

internal sealed record VersionReply(VersionReply.Parts? Version)
{
    internal sealed record Parts(Part? Core, Part? Ftl);
    internal sealed record Part(Build? Local);
    internal sealed record Build(string? Version);
}
