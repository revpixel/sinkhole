using System.Text.Json.Nodes;

namespace Sinkhole.MockPihole;

// The changeable half of the pretend Pi-hole. It follows the checks of Pi-hole FTL v6.9, so what is refused there is refused here.
public sealed partial class MockPihole
{
    public sealed record Rule(string Domain, string Type, string Kind, bool Enabled, string? Comment, long[] Groups);
    public sealed record BlockList(string Address, string Type, bool Enabled, string? Comment, long[] Groups, long Number, int Status);

    /// <summary>A second password that, like Pi-hole's app password, can't change the configuration.</summary>
    public string? AppPassword { get; set; }
    public bool AppSudo { get; set; }
    public bool Blocking { get; set; } = true;
    public DateTimeOffset? BlockingUntil { get; set; }
    public List<Rule> Rules { get; } =
    [
        new("cdn.streaming.example", "allow", "exact", true, "TV app needs this", [0]),
        new("banner.news-site.example", "deny", "exact", true, null, [0, 2]),
        new(@"(\.|^)ads[0-9]*\.", "deny", "regex", true, "Numbered ad hosts", [0]),
        new("old-tracker.example", "deny", "exact", false, "No longer needed", [0]),
    ];
    public List<BlockList> Lists { get; } =
    [
        new("https://lists.example/hosts/main.txt", "block", true, "Main list", [0], 172502, 2),
        new("https://lists.example/smart-tv.txt", "block", true, "Smart TVs", [0, 3], 42334, 1),
        new("https://gone.example/a-list-with-a-rather-long-address/that-went-away.txt", "block", true, null, [0], 0, 4),
        new("https://lists.example/strict.txt", "block", false, "Strict (breaks shops)", [0], 98120, 2),
    ];
    public List<string> Hosts { get; } = ["192.168.1.10 nas.home nas", "192.168.1.20 printer.home # upstairs"];
    public List<string> Aliases { get; } = ["media.home,nas.home", "files.home,nas.home,300"];
    /// <summary>How long it is away after a change to an alias, as Pi-hole's DNS restarts for those.</summary>
    public TimeSpan Restart { get; set; }
    public TimeSpan GravityStep { get; set; } = TimeSpan.FromMilliseconds(5);

    // ASP.NET leaves %2F as it is but decodes %252F to the same thing. Pi-hole decodes the address once, so take it from the source.
    private static readonly AsyncLocal<string> LastPart = new();
    private static void NoteLastPart(HttpContext c)
    {
        var target = c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()!.RawTarget.Split('?')[0];
        LastPart.Value = Uri.UnescapeDataString(target[(target.LastIndexOf('/') + 1)..]);
    }
    private static string Text(string _) => LastPart.Value!;
    private static IResult Refuse(string message, string? hint, int status = 400) =>
        Results.Json(new { error = new { key = status == 403 ? "forbidden" : "bad_request", message, hint }, took = 0.001 }, statusCode: status);

    private void MapManage()
    {
        _app.MapGet("/api/dns/blocking", BlockingNow);
        _app.MapPost("/api/dns/blocking", (JsonObject body) =>
        {
            if (body["blocking"]?.GetValueKind() is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False))
                return Refuse("No \"blocking\" boolean in body data", null);
            Blocking = body["blocking"]!.GetValue<bool>();
            BlockingUntil = body["timer"] is { } t ? DateTimeOffset.UtcNow.AddSeconds(t.GetValue<double>()) : null;
            return BlockingNow();
        });

        _app.MapGet("/api/queries", (int length, string? upstream, string? domain) => Results.Json(new
        {
            queries = Log().Where(q => upstream != "blocklist" || q.Status is "GRAVITY" or "DENYLIST" or "REGEX" or "GRAVITY_CNAME" || q.Status.StartsWith("EXTERNAL"))
                .Where(q => domain is null || q.Domain.Contains(domain.Trim('*'), StringComparison.OrdinalIgnoreCase)).Take(length)
                .Select(q => new { id = q.Id, time = q.Time, type = q.Type, domain = q.Domain, cname = (string?)null, status = q.Status, client = new { ip = q.Client.Ip, name = q.Client.Name } }),
            cursor = 400, recordsTotal = 400, recordsFiltered = 400,
        }));

        _app.MapGet("/api/search/{domain}", (string domain) => Results.Json(new { search = new
        {
            domains = Rules.Where(r => r.Kind == "exact" ? r.Domain == Text(domain) : System.Text.RegularExpressions.Regex.IsMatch(Text(domain), r.Domain)).Select(Show),
            gravity = Domains.Contains(Text(domain)) ? Lists.Where(l => l.Number > 50000).SelectMany(l => new[] { Show(l), Show(l) }) : [],
        } }));

        _app.MapGet("/api/domains", () => Results.Json(new { domains = Rules.Select(Show) }));
        _app.MapPost("/api/domains/{type}/{kind}", (string type, string kind, JsonObject body) =>
        {
            var domain = body["domain"]!.GetValue<string>();
            if (Rules.Any(r => (r.Domain, r.Type, r.Kind) == (domain, type, kind)))
                return Refuse("Could not add to gravity database", "The item is already present");
            Rules.Add(new Rule(domain, type, kind, body["enabled"]?.GetValue<bool>() ?? true, body["comment"]?.GetValue<string>(), [0]));
            return Results.Json(new { domains = Rules.TakeLast(1).Select(Show) }, statusCode: 201);
        });
        _app.MapPut("/api/domains/{type}/{kind}/{domain}", (string type, string kind, string domain, JsonObject body) =>
        {
            Rules.RemoveAll(r => (r.Domain, r.Type, r.Kind) == (Text(domain), type, kind));
            Rules.Add(new Rule(Text(domain), type, kind, body["enabled"]?.GetValue<bool>() ?? true, body["comment"]?.GetValue<string>(), Numbers(body["groups"])));
            return Results.Json(new { domains = Rules.TakeLast(1).Select(Show) });
        });
        _app.MapDelete("/api/domains/{type}/{kind}/{domain}", (string type, string kind, string domain) =>
            Rules.RemoveAll(r => (r.Domain, r.Type, r.Kind) == (Text(domain), type, kind)) > 0 ? Results.NoContent() : Results.NotFound());

        _app.MapGet("/api/lists", () => Results.Json(new { lists = Lists.Select(Show) }));
        _app.MapPost("/api/lists", (string type, JsonObject body) =>
        {
            var address = body["address"]!.GetValue<string>();
            if (Lists.Any(l => l.Address == address)) return Refuse("Could not add to gravity database", "The item is already present");
            Lists.Add(new BlockList(address, type, body["enabled"]?.GetValue<bool>() ?? true, body["comment"]?.GetValue<string>(), [0], 0, 0));
            return Results.Json(new { lists = Lists.TakeLast(1).Select(Show) }, statusCode: 201);
        });
        _app.MapPut("/api/lists/{address}", (string address, string type, JsonObject body) =>
        {
            var at = Lists.FindIndex(l => (l.Address, l.Type) == (Text(address), type));
            if (at < 0) return Results.NotFound();
            Lists[at] = Lists[at] with { Enabled = body["enabled"]!.GetValue<bool>(), Comment = body["comment"]?.GetValue<string>(), Groups = Numbers(body["groups"]) };
            return Results.Json(new { lists = new[] { Show(Lists[at]) } });
        });
        _app.MapDelete("/api/lists/{address}", (string address, string type) =>
            Lists.RemoveAll(l => (l.Address, l.Type) == (Text(address), type)) > 0 ? Results.NoContent() : Results.NotFound());

        _app.MapPost("/api/action/gravity", async (HttpContext c) =>
        {
            c.Response.ContentType = "text/plain";
            foreach (var line in new[] { "  [i] Neutrino emissions detected...", "", "  [i] Target: https://lists.example/hosts/main.txt", "  [✓] Status: Retrieval successful",
                "  [i] Target: https://gone.example/that-went-away.txt", "  [✗] Status: Not found", "  [✓] Building tree", "  [✓] Pi-hole blocking is enabled" })
            {
                await c.Response.WriteAsync(line + "\n");
                await c.Response.Body.FlushAsync();
                await Task.Delay(GravityStep);
            }
        });

        _app.MapGet("/api/config/webserver/api/app_sudo", () => Results.Json(new { config = new { webserver = new { api = new { app_sudo = AppSudo } } } }));
        _app.MapGet("/api/config/dns/hosts", () => Results.Json(new { config = new { dns = new { hosts = Hosts } } }));
        _app.MapGet("/api/config/dns/cnameRecords", () => Results.Json(new { config = new { dns = new { cnameRecords = Aliases } } }));
        _app.MapMethods("/api/config/dns/{element}/{value}", ["PUT", "DELETE"], (HttpContext c, string element, string value) =>
        {
            if (!AppSudo && _sessions.GetValueOrDefault(c.Request.Headers["X-FTL-SID"].ToString()))
                return Refuse("Unable to change configuration (read-only)", "The current app session is not allowed to modify Pi-hole config settings (webserver.api.app_sudo is false)", 403);
            var items = element == "hosts" ? Hosts : Aliases;
            if (element != "hosts" && Restart > TimeSpan.Zero) c.Response.OnCompleted(() => { _ = RestartAsync(); return Task.CompletedTask; });
            if (c.Request.Method == "DELETE") return items.Remove(Text(value)) ? Results.NoContent() : Results.NotFound();
            if (items.Contains(Text(value))) return Refuse("Item already present", "Uniqueness of items is enforced");
            items.Add(Text(value));
            return Results.Json(new { took = 0.001 }, statusCode: 201);
        });
    }

    private async Task RestartAsync()
    {
        Override = c => { c.Abort(); return Task.CompletedTask; };
        await Task.Delay(Restart);
        Override = null;
    }

    private IResult BlockingNow()
    {
        if (BlockingUntil <= DateTimeOffset.UtcNow) (Blocking, BlockingUntil) = (!Blocking, null);
        return Results.Json(new { blocking = Blocking ? "enabled" : "disabled", timer = (BlockingUntil - DateTimeOffset.UtcNow)?.TotalSeconds });
    }

    private static long[] Numbers(JsonNode? array) => [.. (array as JsonArray ?? []).Select(n => n!.GetValue<long>())];
    private static object Show(Rule r) => new { domain = r.Domain, unicode = r.Domain, type = r.Type, kind = r.Kind, comment = r.Comment, groups = r.Groups, enabled = r.Enabled, id = 1 };
    private static object Show(BlockList l) => new
    {
        address = l.Address, type = l.Type, comment = l.Comment, groups = l.Groups, enabled = l.Enabled, id = 1,
        number = l.Number, invalid_domains = 0, abp_entries = 0, status = l.Status, date_updated = l.Number > 0 ? DateTimeOffset.UtcNow.AddDays(-2).ToUnixTimeSeconds() : 0,
    };

    private sealed record Logged(long Id, double Time, string Type, string Domain, string Status, Client Client);

    private static IEnumerable<Logged> Log()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string[] fine = ["www.weather.example", "api.music-app.example", "cdn.streaming.example", "time.example", "mail.example", "www.shop.example"];
        string[] odd = ["EXTERNAL_BLOCKED_NXRA", "DENYLIST", "GRAVITY_CNAME"];
        return Enumerable.Range(0, 400).Select(i => new Logged(400 - i, now - i * 7 - 3, i % 4 == 1 ? "AAAA" : "A",
            i % 3 == 1 ? Domains[i * 7 % Domains.Length] : fine[i * 5 % fine.Length],
            i % 3 != 1 ? (i % 2 == 0 ? "FORWARDED" : "CACHE") : i % 5 == 0 ? odd[i % odd.Length] : "GRAVITY", Clients[i * 3 % 9]));
    }
}
