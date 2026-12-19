using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Sinkhole.Core;
using Mock = Sinkhole.MockPihole.MockPihole;

namespace Sinkhole.Tests;

public sealed class ClientTests
{
    private static PiholeClient Client(string url, string password = "", string? trusted = null, TimeSpan? timeout = null)
    {
        Assert.True(PiholeAddress.TryParse(url, out var address));
        return new PiholeClient(address, password, trusted, timeout);
    }

    private static async Task<PiholeException> Fails(Func<Task> action) => await Assert.ThrowsAsync<PiholeException>(action);

    [Fact]
    public async Task Reads_everything_with_one_session_and_signs_out()
    {
        await using var mock = await Mock.StartAsync("secret");
        var client = Client(mock.Url, "secret");
        var s = await client.ReadAsync();
        await client.ReadAsync();

        Assert.Equal(new Totals(48213, 11874, 24.63, 214836, 17), s.Totals);
        Assert.Equal(BlockingState.On, s.Blocking.State);
        Assert.Equal(144, s.Traffic.Count);
        Assert.Equal(10, s.BlockedDomains.Count);
        Assert.Equal("updates.computer-maker.example", s.AllowedDomains[0].Name);
        Assert.Equal("living-room-tv", s.ClientsByQueries[0].Name);
        Assert.Equal("10.0.0.21", s.ClientsByQueries[0].Detail);
        Assert.Contains(s.ClientsByQueries, c => c is { Name: "10.0.0.60", Detail: null });
        Assert.Equal(1, mock.SignIns);

        await client.DisposeAsync();
        Assert.Equal(0, mock.OpenSessions);
    }

    [Fact]
    public async Task Shows_types_upstreams_and_server_status()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock.Url);
        var s = await client.ReadAsync();

        Assert.Equal(["A", "AAAA", "HTTPS", "PTR"], s.QueryTypes.Take(4).Select(t => t.Name));
        Assert.DoesNotContain(s.QueryTypes, t => t.Count == 0);

        Assert.Equal([AnsweredBy.Blocklist, AnsweredBy.Cache], s.Upstreams.Take(2).Select(u => u.By));
        Assert.Equal(new Upstream(AnsweredBy.Server, "one.dns-provider.example", "192.0.2.1#53", 12110, TimeSpan.FromMilliseconds(12.4)), s.Upstreams[2]);
        Assert.Equal("2001:db8::53#53", s.Upstreams[^1].Name);
        Assert.Null(s.Upstreams[^1].Response);

        Assert.Equal(("mock-pihole", 1.42, 5.21, "v6.6", "v6.9", "v6.6.1"),
            (s.Server!.Host, s.Server.QueriesPerSecond, s.Server.MemoryPercent, s.Server.Core, s.Server.Ftl, s.Server.Web));
        Assert.Equal([0.11, 0.08, 0.08], s.Server.Load);
    }

    [Fact]
    public async Task Does_without_the_extras_when_the_Pihole_has_none()
    {
        await using var mock = await Mock.StartAsync();
        mock.Missing = ["/api/padd", "/api/stats/upstreams"];
        await using var client = Client(mock.Url);
        var s = await client.ReadAsync();
        Assert.Null(s.Server);
        Assert.Empty(s.Upstreams);
        Assert.Equal(48213, s.Totals.Queries);
    }

    [Fact]
    public async Task Only_reads_apart_from_signing_in_and_out()
    {
        await using var mock = await Mock.StartAsync("secret");
        await using (var client = Client(mock.Url, "secret")) await client.ReadAsync();
        Assert.All(mock.Requests.Where(r => !r.EndsWith(" /api/auth")), r => Assert.StartsWith("GET ", r));
        Assert.DoesNotContain(mock.Requests, r => r.Contains("sid=") || r.Contains("secret"));
    }

    [Fact]
    public async Task Named_clients_keep_a_series_and_the_rest_are_added_up()
    {
        await using var mock = await Mock.StartAsync();
        await using var client = Client(mock.Url);
        var activity = (await client.ReadAsync()).Activity;
        Assert.Equal(5, activity.Series.Count);
        Assert.Equal([false, false, false, false, true], activity.Series.Select(x => x.IsRest));
        Assert.DoesNotContain(activity.Series, x => x.Address == "0.0.0.0");
        Assert.All(activity.Series, x => Assert.Equal(activity.Times.Count, x.Counts.Count));
    }

    [Fact]
    public async Task An_ended_session_is_renewed_once_for_all_requests()
    {
        await using var mock = await Mock.StartAsync("secret");
        await using var client = Client(mock.Url, "secret");
        await client.ReadAsync();
        mock.EndSessions();
        await client.ReadAsync();
        Assert.Equal(2, mock.SignIns);
        Assert.Equal(1, mock.OpenSessions);
    }

    [Fact]
    public async Task Wrong_missing_and_two_factor_passwords_are_told_apart()
    {
        await using var mock = await Mock.StartAsync("secret");
        await using var wrong = Client(mock.Url, "nope");
        var e = await Fails(() => wrong.ReadAsync());
        Assert.Equal(Fault.WrongPassword, e.Fault);
        Assert.DoesNotContain("nope", e.ToString());
        Assert.Equal(1, mock.SignIns);

        await using var none = Client(mock.Url);
        Assert.Equal(Fault.PasswordNeeded, (await Fails(() => none.ReadAsync())).Fault);

        mock.TwoFactor = true;
        await using var twoFactor = Client(mock.Url, "secret");
        Assert.Equal(Fault.AppPasswordNeeded, (await Fails(() => twoFactor.ReadAsync())).Fault);
    }

    [Fact]
    public async Task A_self_made_certificate_is_refused_until_that_exact_one_is_trusted()
    {
        await using var mock = await Mock.StartAsync("secret", https: true);
        await using var strict = Client(mock.Url, "secret");
        var e = await Fails(() => strict.ReadAsync());
        Assert.Equal(Fault.UntrustedCertificate, e.Fault);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(mock.Certificate!.RawData)), e.Fingerprint);
        Assert.Equal(0, mock.SignIns);

        await using (var trusting = Client(mock.Url, "secret", e.Fingerprint)) Assert.Equal("v6.1", await trusting.CheckAsync());

        // Someone in the middle with a different certificate gets nothing.
        await using var impostor = await Mock.StartAsync("secret", https: true);
        await using var pinned = Client(impostor.Url, "secret", e.Fingerprint);
        Assert.Equal(Fault.UntrustedCertificate, (await Fails(() => pinned.ReadAsync())).Fault);
        Assert.Equal(0, impostor.SignIns);
    }

    [Fact]
    public async Task Redirects_are_not_followed()
    {
        await using var other = await Mock.StartAsync("secret");
        await using var mock = await Mock.StartAsync("secret");
        mock.Override = c => { c.Response.Redirect(other.Url + c.Request.Path, permanent: false, preserveMethod: true); return Task.CompletedTask; };
        await using var client = Client(mock.Url, "secret");
        Assert.Equal(Fault.NotPihole, (await Fails(() => client.ReadAsync())).Fault);
        Assert.Empty(other.Requests);
    }

    [Theory]
    [InlineData(200, "<html>hello</html>", Fault.NotPihole)]
    [InlineData(200, "{}", Fault.NotPihole)]
    [InlineData(200, "null", Fault.NotPihole)]
    [InlineData(404, "gone", Fault.NotPihole)]
    [InlineData(429, "{\"error\":{\"key\":\"api_seats_exceeded\",\"message\":\"API seats exceeded\"}}", Fault.Busy)]
    [InlineData(503, "", Fault.Unreachable)]
    public async Task Odd_answers_become_clear_faults(int status, string body, Fault expected)
    {
        await using var mock = await Mock.StartAsync();
        mock.Override = async c => { c.Response.StatusCode = status; c.Response.ContentType = "application/json"; await c.Response.WriteAsync(body); };
        await using var client = Client(mock.Url);
        Assert.Equal(expected, (await Fails(() => client.ReadAsync())).Fault);
    }

    [Fact]
    public async Task A_huge_answer_is_cut_off()
    {
        await using var mock = await Mock.StartAsync();
        mock.Override = async c =>
        {
            var chunk = new byte[1024 * 1024];
            for (var i = 0; i < 8; i++) await c.Response.Body.WriteAsync(chunk);
        };
        await using var client = Client(mock.Url);
        Assert.Equal(Fault.NotPihole, (await Fails(() => client.ReadAsync())).Fault);
    }

    [Fact]
    public async Task Silence_and_closed_ports_are_reported()
    {
        await using var mock = await Mock.StartAsync();
        mock.Override = c => Task.Delay(Timeout.Infinite, c.RequestAborted);
        await using var slow = Client(mock.Url, timeout: TimeSpan.FromMilliseconds(300));
        Assert.Equal(Fault.TimedOut, (await Fails(() => slow.ReadAsync())).Fault);

        var closed = await Mock.StartAsync();
        var url = closed.Url;
        await closed.DisposeAsync();
        await using var refused = Client(url);
        Assert.Equal(Fault.Unreachable, (await Fails(() => refused.ReadAsync())).Fault);
    }

    [Fact]
    public async Task Closing_during_a_sign_in_leaves_no_session_behind()
    {
        await using var mock = await Mock.StartAsync("secret");
        for (var i = 0; i < 20; i++)
        {
            var client = Client(mock.Url, "secret");
            var reading = client.ReadAsync();
            await Task.Delay(i % 5);
            await client.DisposeAsync();
            await Record.ExceptionAsync(() => reading);
        }
        Assert.Equal(0, mock.OpenSessions);
    }
}
