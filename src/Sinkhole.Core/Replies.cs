using System.Text.Json;

namespace Sinkhole.Core;

// The parts of the Pi-hole's JSON replies that SINKHOLE uses. Anything may be missing.

internal sealed record AuthReply(AuthReply.SessionPart? Session, AuthReply.ErrorPart? Error)
{
    internal sealed record SessionPart(bool Valid, bool Totp, string? Sid, string? Message);
    internal sealed record ErrorPart(string? Key, string? Message, JsonElement Hint);
}

internal sealed record SummaryReply(SummaryReply.QueryPart? Queries, SummaryReply.ClientPart? Clients, SummaryReply.GravityPart? Gravity)
{
    internal sealed record QueryPart(long? Total, long? Blocked, double? PercentBlocked, Dictionary<string, long>? Types);
    internal sealed record ClientPart(long Active);
    internal sealed record GravityPart(long DomainsBeingBlocked);
}

internal sealed record UpstreamsReply(List<UpstreamsReply.Entry>? Upstreams)
{
    internal sealed record Entry(string? Ip, string? Name, int Port, long Count, Times? Statistics);
    /// <param name="Response">In seconds.</param>
    internal sealed record Times(double? Response);
}

/// <summary>Made for Pi-hole's little status screens: much of what they show, in one request.</summary>
internal sealed record PaddReply(string? NodeName, PaddReply.QueryPart? Queries, PaddReply.SystemPart? System, VersionReply.Parts? Version)
{
    internal sealed record QueryPart(double? QueryFrequency);
    internal sealed record SystemPart(double? Uptime, MemoryPart? Memory, CpuPart? Cpu);
    internal sealed record MemoryPart(RamPart? Ram);
    internal sealed record RamPart([property: System.Text.Json.Serialization.JsonPropertyName("%used")] double? Used);
    internal sealed record CpuPart(LoadPart? Load);
    internal sealed record LoadPart(List<double>? Raw);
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
internal sealed record BlockingReply(JsonElement Blocking, double? Timer);

internal sealed record AppSudoReply(AppSudoReply.ConfigPart? Config)
{
    internal sealed record ConfigPart(WebserverPart? Webserver);
    internal sealed record WebserverPart(ApiPart? Api);
    internal sealed record ApiPart(bool? AppSudo);
}

internal sealed record DnsReply(DnsReply.ConfigPart? Config)
{
    internal sealed record ConfigPart(DnsPart? Dns);
    // Pi-hole writes this one name in camel case.
    internal sealed record DnsPart(List<string>? Hosts, [property: System.Text.Json.Serialization.JsonPropertyName("cnameRecords")] List<string>? CnameRecords);
}

internal sealed record QueriesReply(List<QueriesReply.Entry>? Queries)
{
    internal sealed record Entry(double Time, string? Type, string? Domain, string? Status, ClientPart? Client);
    internal sealed record ClientPart(string? Ip, string? Name);
}

internal sealed record RulesReply(List<RulesReply.Entry>? Domains)
{
    internal sealed record Entry(string? Domain, string? Type, string? Kind, bool Enabled, string? Comment, List<long>? Groups);
}

internal sealed record ListsReply(List<ListsReply.Entry>? Lists)
{
    internal sealed record Entry(string? Address, string? Type, bool Enabled, string? Comment, List<long>? Groups, long? Number, double? DateUpdated, int? Status);
}

internal sealed record SearchReply(SearchReply.Found? Search)
{
    internal sealed record Found(List<RulesReply.Entry>? Domains, List<ListsReply.Entry>? Gravity);
}

internal sealed record VersionReply(VersionReply.Parts? Version)
{
    internal sealed record Parts(Part? Core, Part? Ftl, Part? Web);
    internal sealed record Part(Build? Local);
    internal sealed record Build(string? Version);
}
