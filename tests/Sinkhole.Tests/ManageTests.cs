using Sinkhole.Core;
using Mock = Sinkhole.MockPihole.MockPihole;

namespace Sinkhole.Tests;

public sealed class ManageTests
{
    private static PiholeClient Client(Mock mock, string password = "", bool changes = true)
    {
        Assert.True(PiholeAddress.TryParse(mock.Url, out var address));
        return new PiholeClient(address, password) { AllowChanges = changes };
    }

    private static async Task<PiholeException> Refused(Func<Task> action)
    {
        var e = await Assert.ThrowsAsync<PiholeException>(action);
        Assert.Equal(Fault.Refused, e.Fault);
        return e;
    }

    private sealed class Lines : IProgress<string>
    {
        public List<string> All { get; } = [];
        public void Report(string value) => All.Add(value);
    }

    [Fact]
    public async Task Nothing_can_change_until_changes_are_allowed()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock, changes: false);
        var (rule, list, record) = ((await client.RulesAsync())[0], (await client.ListsAsync())[0], (await client.DnsRecordsAsync())[0]);
        foreach (var change in new Func<Task>[]
        {
            () => client.SetBlockingAsync(false, null), () => client.SetRuleAsync("a.example", true), () => client.RemoveRuleAsync(rule),
            () => client.AddListAsync("https://a.example/l"), () => client.SetListEnabledAsync(list, false), () => client.RemoveListAsync(list),
            () => client.UpdateListsAsync(new Lines()), () => client.AddDnsRecordAsync("a.home", "10.0.0.1"), () => client.RemoveDnsRecordAsync(record),
        }) await Refused(change);
        Assert.All(mock.Requests, r => Assert.StartsWith("GET ", r));
    }

    [Fact]
    public async Task Blocking_pauses_for_a_while_or_until_resumed()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        var paused = await client.SetBlockingAsync(false, TimeSpan.FromMinutes(5));
        Assert.Equal(BlockingState.Off, paused.State);
        Assert.InRange((paused.Until!.Value - DateTimeOffset.Now).TotalSeconds, 290, 301);
        Assert.Equal(BlockingState.Off, (await client.ReadAsync()).Blocking.State);

        var open = await client.SetBlockingAsync(false, null);
        Assert.Equal(new BlockingStatus(BlockingState.Off, null), open);
        Assert.Equal(new BlockingStatus(BlockingState.On, null), await client.SetBlockingAsync(true, null));
    }

    [Fact]
    public async Task App_passwords_are_recognised_and_follow_app_sudo()
    {
        await using var mock = await Mock.StartAsync("main");
        mock.AppPassword = "app";
        await using var full = Client(mock, "main");
        await using var app = Client(mock, "app");
        Assert.Equal(Access.Full, (await full.ReadAsync()).Access);
        Assert.Equal(Access.AppPassword, (await app.ReadAsync()).Access);

        // Pi-hole still lets an app password pause and edit rules, only not its settings.
        await app.SetBlockingAsync(true, null);
        await app.SetRuleAsync("a.example", allow: true);
        Assert.Contains("app_sudo", (await Refused(() => app.AddDnsRecordAsync("a.home", "10.0.0.1"))).Message);
        await full.AddDnsRecordAsync("a.home", "10.0.0.1");

        mock.AppSudo = true;
        Assert.Equal(Access.Full, (await app.ReadAsync()).Access);
        await app.AddDnsRecordAsync("b.home", "10.0.0.1");
    }

    [Fact]
    public async Task Rules_are_added_switched_back_on_and_swapped()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        Assert.Equal(RuleChange.Added, await client.SetRuleAsync("new.example", allow: true));
        Assert.Equal(RuleChange.AlreadyThere, await client.SetRuleAsync("new.example", allow: true));

        // The comment and groups someone set on it stay.
        mock.Rules.Add(new("off.example", "deny", "exact", false, "mine", [0, 2]));
        Assert.Equal(RuleChange.Added, await client.SetRuleAsync("off.example", allow: false));
        var back = mock.Rules.Single(r => r.Domain == "off.example");
        Assert.True(back is { Enabled: true, Comment: "mine", Groups: [0, 2] });

        // An allow rule would win, so it has to go.
        Assert.Equal(RuleChange.ReplacedOpposite, await client.SetRuleAsync("new.example", allow: false));
        Assert.Equal("deny", mock.Rules.Single(r => r.Domain == "new.example").Type);
    }

    [Fact]
    public async Task Awkward_names_survive_the_trip()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        mock.Rules.Add(new(@"^a/b?c#d%2F+\s[é]$", "deny", "regex", true, null, [0]));
        foreach (var rule in await client.RulesAsync()) await client.RemoveRuleAsync(rule);
        Assert.Empty(mock.Rules);

        mock.Lists.Add(new("https://x.example/l?a=1&b=/c%20d", "allow", true, null, [0], 5, 1));
        foreach (var list in await client.ListsAsync()) await client.RemoveListAsync(list);
        Assert.Empty(mock.Lists);

        mock.Hosts.Add("fe80::1\ttabs.home   spaces.home");
        foreach (var record in await client.DnsRecordsAsync()) await client.RemoveDnsRecordAsync(record);
        Assert.Empty(mock.Hosts.Concat(mock.Aliases));
        await Refused(() => client.RemoveDnsRecordAsync(new DnsRecord("10.0.0.9 gone", "gone", "10.0.0.9", false)));
    }

    [Fact]
    public async Task Lists_keep_their_comment_and_groups_when_switched()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        var lists = await client.ListsAsync();
        Assert.True(lists.Single(l => l.Key.StartsWith("https://gone")).Failed);
        await client.SetListEnabledAsync(lists[1], false);
        Assert.True(mock.Lists[1] is { Enabled: false, Comment: "Smart TVs", Groups: [0, 3] });

        await client.AddListAsync("https://new.example/list.txt");
        Assert.Contains("already present", (await Refused(() => client.AddListAsync("https://new.example/list.txt"))).Message);

        var progress = new Lines();
        Assert.Equal(["Status: Not found"], await client.UpdateListsAsync(progress));
        Assert.Contains("Building tree", progress.All);
    }

    [Fact]
    public async Task Local_dns_shows_addresses_and_aliases()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        await client.AddDnsRecordAsync("tv.home", "192.168.1.30");
        await client.AddDnsRecordAsync("watch.home", "tv.home");
        Assert.Contains("192.168.1.30 tv.home", mock.Hosts);
        Assert.Contains("watch.home,tv.home", mock.Aliases);

        var records = await client.DnsRecordsAsync();
        Assert.Equal(6, records.Count);
        Assert.Contains(records, r => r is { Name: "printer.home", Target: "192.168.1.20", IsAlias: false });
        Assert.Contains(records, r => r is { Name: "files.home", Target: "nas.home", IsAlias: true });
    }

    [Fact]
    public async Task Queries_and_lookups_say_why()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock);
        Assert.Equal(100, (await client.QueriesAsync(false, null)).Count);
        Assert.All(await client.QueriesAsync(true, null), q => Assert.NotEqual(Verdict.Allowed, q.Verdict));
        Assert.All(await client.QueriesAsync(false, "weather"), q => Assert.Contains("weather", q.Domain));
        Assert.Contains(mock.Requests, r => r.Contains("domain=%2Aweather%2A") || r.Contains("domain=*weather*"));

        var found = await client.LookUpAsync("banner.news-site.example");
        Assert.Equal(["banner.news-site.example"], found.Rules.Select(r => r.Key));
        Assert.Equal(2, found.Lists.Count);
        Assert.Empty((await client.LookUpAsync("nothing.example")).Lists);
    }

    [Theory]
    [InlineData(" Ads.Example.com. ", "ads.example.com")]
    [InlineData("https://shop.example/cart?x=1", "shop.example")]
    [InlineData("shop.example:8443/a", "shop.example")]
    [InlineData("bücher.example", "xn--bcher-kva.example")]
    [InlineData("nas", "nas")]
    [InlineData("_dmarc.example.com", "_dmarc.example.com")]
    [InlineData("", null)]
    [InlineData("two words", null)]
    [InlineData("10.0.0.1", null)]
    [InlineData("a..b", null)]
    [InlineData("*.example.com", null)]
    public void Domain_names_are_read_from_what_people_paste(string text, string? expected) => Assert.Equal(expected, DomainName.Read(text));
}
