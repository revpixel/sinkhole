using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Sinkhole.MockPihole;

/// <summary>A pretend Pi-hole v6 on this PC only, written from the API documentation. All names and numbers are made up.</summary>
public sealed partial class MockPihole : IAsyncDisposable
{
    private readonly WebApplication _app;
    /// <summary>The open sessions, and whether each was opened with the app password.</summary>
    private readonly ConcurrentDictionary<string, bool> _sessions = new();

    public string Password { get; set; } = "";
    public bool TwoFactor { get; set; }
    /// <summary>When set, every request gets this reply.</summary>
    public Func<HttpContext, Task>? Override { get; set; }

    /// <summary>Paths an older Pi-hole wouldn't know.</summary>
    public string[] Missing { get; set; } = [];

    public string Url { get; private set; } = "";
    public X509Certificate2? Certificate { get; private init; }
    public int SignIns;
    public int SignOuts;
    public ConcurrentBag<string> Requests { get; } = [];
    public int OpenSessions => _sessions.Count;
    public void EndSessions() => _sessions.Clear();

    private MockPihole(WebApplication app) => _app = app;

    public static async Task<MockPihole> StartAsync(string password = "", bool https = false, int port = 0)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var certificate = https ? MakeCertificate() : null;
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port, l => { if (certificate is not null) l.UseHttps(certificate); }));
        if (https) builder.WebHost.UseKestrelHttpsConfiguration();
        var mock = new MockPihole(builder.Build()) { Password = password, Certificate = certificate };
        mock.Map();
        await mock._app.StartAsync();
        mock.Url = mock._app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return mock;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private static X509Certificate2 MakeCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=pi.hole", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null);
    }

    private void Map()
    {
        _app.Use(async (context, next) =>
        {
            Requests.Add($"{context.Request.Method} {context.Request.Path}{context.Request.QueryString}");
            if (Missing.Contains(context.Request.Path.Value))
            {
                await Results.Json(Error("not_found", "Not found"), statusCode: 404).ExecuteAsync(context);
                return;
            }
            if (Override is { } reply) { await reply(context); return; }
            var isAuth = context.Request.Path == "/api/auth";
            if (!isAuth && Password.Length > 0 && !_sessions.ContainsKey(context.Request.Headers["X-FTL-SID"].ToString()))
            {
                await Results.Json(Error("unauthorized", "Unauthorized"), statusCode: 401).ExecuteAsync(context);
                return;
            }
            NoteLastPart(context);
            await next();
        });

        _app.MapGet("/api/auth", () => Password.Length == 0
            ? Results.Json(Session(true, null, "no auth for local user"))
            : Results.Json(Session(false, null, "no SID provided"), statusCode: 401));
        _app.MapPost("/api/auth", (Login login) =>
        {
            Interlocked.Increment(ref SignIns);
            var isApp = AppPassword is not null && login.Password == AppPassword;
            if (!isApp && login.Password != Password) return Results.Json(Session(false, null, "password incorrect"), statusCode: 401);
            if (TwoFactor && !isApp) return Results.Json(Error("bad_request", "No 2FA token found in JSON payload"), statusCode: 400);
            var id = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
            _sessions[id] = isApp;
            return Results.Json(Session(true, id, isApp ? "app-password correct" : "password correct"));
        });
        _app.MapDelete("/api/auth", (HttpContext c) =>
        {
            Interlocked.Increment(ref SignOuts);
            return _sessions.TryRemove(c.Request.Headers["X-FTL-SID"].ToString(), out _) ? Results.NoContent() : Results.NotFound();
        });

        _app.MapGet("/api/stats/summary", () => Results.Json(new
        {
            queries = new { total = 48213, blocked = 11874, percent_blocked = 24.63, unique_domains = 3120, forwarded = 21440, cached = 14899, frequency = 1.4,
                types = new Dictionary<string, int> { ["A"] = 27410, ["AAAA"] = 10320, ["ANY"] = 0, ["SRV"] = 210, ["SOA"] = 96, ["PTR"] = 1480, ["TXT"] = 61, ["NAPTR"] = 12, ["HTTPS"] = 8590, ["SVCB"] = 34, ["OTHER"] = 0 } },
            clients = new { active = 17, total = 24 },
            gravity = new { domains_being_blocked = 214836, last_update = 1765432100 },
        }));
        _app.MapGet("/api/history", () => Results.Json(new { history = Slots().Select(s =>
        {
            var total = Load(s.Index, 1) * 3 + Load(s.Index, 2) * 2 + 40;
            return new { timestamp = s.Time, total, cached = total / 3, blocked = (int)(total * (0.2 + 0.08 * Math.Sin(s.Index / 9.0))), forwarded = total / 2 };
        }) }));
        _app.MapGet("/api/history/clients", () => Results.Json(new
        {
            clients = Clients.ToDictionary(c => c.Ip, c => new { name = c.Name, total = c.Count }),
            history = Slots().Select(s => new { timestamp = s.Time, data = Clients.Select((c, i) => (c.Ip, Count: (int)(Load(s.Index, i) * c.Count / 6000.0))).ToDictionary(x => x.Ip, x => x.Count) }),
        }));
        _app.MapGet("/api/stats/top_domains", (int count, bool blocked = false) => Results.Json(new
        {
            domains = (blocked ? Domains : Permitted).Take(count).Select((d, i) => new { domain = d, count = (int)((blocked ? 1930 : 5120) / (1 + i * 0.42)) }),
            total_queries = 48213, blocked_queries = 11874,
        }));
        _app.MapGet("/api/stats/top_clients", (int count, bool blocked = false) => Results.Json(new
        {
            clients = Clients.Select((c, i) => new { ip = c.Ip, name = c.Name, count = blocked ? (int)(c.Count * (0.12 + 0.07 * ((i * 5 + 2) % 7))) : c.Count })
                .OrderByDescending(c => c.count).Take(count),
            total_queries = 48213, blocked_queries = 11874,
        }));
        _app.MapGet("/api/stats/upstreams", () => Results.Json(new
        {
            upstreams = new object[]
            {
                Upstream("blocklist", "blocklist", -1, 11874, 0), Upstream("cache", "cache", -1, 14899, 0),
                Upstream("192.0.2.1", "one.dns-provider.example", 53, 12110, 0.0124), Upstream("192.0.2.2", "one.dns-provider.example", 53, 6230, 0.0187),
                Upstream("198.51.100.7", "a-rather-long-resolver-name.other-provider.example", 53, 2860, 0.0312), Upstream("2001:db8::53", "", 53, 240, 0),
                Upstream("203.0.113.9", "unused.example", 53, 0, 0),
            },
            total_queries = 48213, forwarded_queries = 21440,
        }));
        _app.MapGet("/api/padd", () => Results.Json(new Dictionary<string, object?>
        {
            ["node_name"] = "mock-pihole", ["queries"] = new { query_frequency = 1.42 },
            ["system"] = new { uptime = 1_036_800, memory = new { ram = new Dictionary<string, double> { ["%used"] = 5.21 } }, cpu = new { load = new { raw = new[] { 0.11, 0.08, 0.08 } } } },
            ["version"] = new { core = new { local = new { version = "v6.6" } }, ftl = new { local = new { version = "v6.9" } }, web = new { local = new { version = "v6.6.1" } } },
        }));
        _app.MapGet("/api/info/version", () => Results.Json(new { version = new { core = new { local = new { branch = "master", version = "v6.1" } } } }));
        MapManage();
    }

    private sealed record Login(string? Password);
    private sealed record Client(string Ip, string? Name, int Count);

    private static object Upstream(string ip, string name, int port, int count, double response) =>
        new { ip, name, port, count, statistics = new { response, variance = 0.0 } };
    private static object Error(string key, string message) => new { error = new { key, message, hint = (string?)null }, took = 0.001 };
    private object Session(bool valid, string? sid, string message) =>
        new { session = new { valid, totp = TwoFactor, sid, csrf = sid, validity = valid ? 1800 : -1, message }, took = 0.001 };

    private static IEnumerable<(int Index, long Time)> Slots()
    {
        var last = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 600 * 600;
        return Enumerable.Range(0, 144).Select(i => (i, last - (143 - i) * 600L));
    }

    /// <summary>A repeatable wobbly day: quiet nights, busier evenings.</summary>
    private static int Load(int slot, int seed)
    {
        var day = 0.55 + 0.45 * Math.Sin((slot - 60 + seed * 11) / 144.0 * 2 * Math.PI);
        var wobble = 0.8 + 0.4 * Math.Abs(Math.Sin(slot * 0.9 + seed * 2.3) * Math.Cos(slot * 0.37 + seed));
        return (int)(60 * day * wobble);
    }

    private static readonly Client[] Clients =
    [
        new("10.0.0.21", "living-room-tv", 11840), new("10.0.0.12", "desktop", 9420), new("10.0.0.33", "phone-one", 7315),
        new("10.0.0.40", "games-console", 5208), new("10.0.0.34", "phone-two", 4120), new("10.0.0.51", "thermostat", 2755),
        new("10.0.0.60", null, 1930), new("10.0.0.15", "a-laptop-with-quite-a-long-host-name.home.arpa", 1475), new("10.0.0.70", "printer", 640),
        new("10.0.0.71", "doorbell", 512), new("0.0.0.0", "other clients", 998),
    ];

    private static readonly string[] Permitted =
    [
        "updates.computer-maker.example", "www.search-engine.example", "api.music-service.example", "time.example", "cdn.streaming.example",
        "mail.example", "photos.example", "weather.example", "maps.example", "chat.example",
    ];

    private static readonly string[] Domains =
    [
        "telemetry.tv-maker.example", "ads.video-site.example", "pixel.social-network.example", "metrics.phone-apps.example",
        "collect.analytics-company.example", "a-very-long-subdomain-used-for-fingerprinting.tracking.ad-exchange.example", "beacon.shop.example",
        "stats.game-launcher.example", "banner.news-site.example", "events.smart-home.example",
    ];
}
