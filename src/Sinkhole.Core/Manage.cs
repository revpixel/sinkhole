using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Sinkhole.Core;

/// <summary>What the Pi-hole lets this sign-in change.</summary>
public enum Access
{
    /// <summary>Blocking, rules and lists, but none of the Pi-hole's own settings, such as local DNS.</summary>
    AppPassword,
    Full,
}

public sealed record BlockingStatus(BlockingState State, DateTimeOffset? Until);

public enum Verdict { Allowed, Blocked, BlockedUpstream }

/// <param name="CanAct">False when the name holds hidden characters, so what is shown isn't what a rule would be made for.</param>
public sealed record Query(DateTimeOffset Time, string Domain, string Client, string Type, Verdict Verdict, string Status, bool CanAct);

/// <param name="Key">Exactly as the Pi-hole has it. <paramref name="Name"/> is the same, cleaned for showing.</param>
public sealed record DomainRule(string Key, string Name, bool Allow, bool Regex, bool Enabled, string? Comment, IReadOnlyList<long> Groups);

public sealed record BlockList(string Key, string Name, bool Allow, bool Enabled, string? Comment, IReadOnlyList<long> Groups,
    long Domains, DateTimeOffset? Updated, bool Failed);

public sealed record Lookup(string Domain, IReadOnlyList<DomainRule> Rules, IReadOnlyList<BlockList> Lists);

/// <param name="Key">The whole entry as the Pi-hole has it, which is what removing it needs.</param>
/// <param name="IsAlias">A CNAME: one name pointing to another, rather than to an address.</param>
public sealed record DnsRecord(string Key, string Name, string Target, bool IsAlias);

public enum RuleChange { Added, AlreadyThere, ReplacedOpposite }

/// <summary>Reads what people type or paste: a name, or a whole web address.</summary>
public static partial class DomainName
{
    [GeneratedRegex(@"^(?=.{1,253}$)[a-z0-9_]([a-z0-9_-]{0,61}[a-z0-9_])?(\.[a-z0-9_]([a-z0-9_-]{0,61}[a-z0-9_])?)*$")]
    private static partial Regex Valid();

    public static string? Read(string? text)
    {
        var name = (text ?? "").Trim();
        if (name.IndexOf("://", StringComparison.Ordinal) is >= 0 and var scheme) name = name[(scheme + 3)..];
        name = name.Split('/', '?', '#')[0].Split(':')[0].TrimEnd('.');
        try { name = new IdnMapping().GetAscii(name).ToLowerInvariant(); }
        catch (ArgumentException) { return null; }
        return Valid().IsMatch(name) && !IPAddress.TryParse(name, out _) ? name : null;
    }
}
