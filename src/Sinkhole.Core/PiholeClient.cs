using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Sinkhole.Core;

/// <summary>
/// Talks to the Pi-hole v6 REST API (https://docs.pi-hole.net/api/), and only at the address it was made with. This part
/// signs in and reads; whatever changes something is in PiholeClient.Manage.cs and needs <see cref="AllowChanges"/>.
/// </summary>
public sealed partial class PiholeClient : IAsyncDisposable
{
    private const int ListLength = 10;
    private const int LargestResponse = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly PiholeAddress _address;
    private readonly string _password;
    private readonly string? _trustedCertificate;
    private readonly HttpClient _http;
    /// <summary>The same connection, for the one answer that takes minutes.</summary>
    private readonly HttpClient _slow;
    private readonly SemaphoreSlim _signIn = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private Session? _session;
    private string? _refusedCertificate;

    /// <param name="password">The web password or an app password. Empty when the Pi-hole has none.</param>
    /// <param name="trustedCertificate">SHA-256 of one certificate to accept even though Windows doesn't trust it.</param>
    public PiholeClient(PiholeAddress address, string password, string? trustedCertificate = null, TimeSpan? timeout = null)
    {
        _address = address;
        _password = password;
        _trustedCertificate = trustedCertificate;
        var handler = new SocketsHttpHandler
        {
            // The password must go to the Pi-hole and nowhere else: no redirects, no proxy, no cookie jar.
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        handler.SslOptions.RemoteCertificateValidationCallback = CheckCertificate;
        _http = new HttpClient(handler)
        {
            BaseAddress = address.Root,
            Timeout = timeout ?? TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = LargestResponse,
        };
        _slow = new HttpClient(handler, disposeHandler: false) { BaseAddress = address.Root, Timeout = LongestUpdate };
    }

    private sealed record Session(string? Id, bool IsApp);

    /// <summary>Signs in and returns the Pi-hole's version, or null when it doesn't say.</summary>
    public async Task<string?> CheckAsync(CancellationToken cancel = default)
    {
        var info = await GetAsync<VersionReply>("info/version", cancel);
        return info.Version?.Core?.Local?.Version ?? info.Version?.Ftl?.Local?.Version;
    }

    public async Task<Snapshot> ReadAsync(CancellationToken cancel = default)
    {
        // Sign in first, so the requests below share one of the Pi-hole's few session seats.
        var session = await SessionAsync(null, cancel);

        var access = AccessAsync(session, cancel);
        var summary = GetAsync<SummaryReply>("stats/summary", cancel);
        var history = GetAsync<HistoryReply>("history", cancel);
        var activity = GetAsync<ClientHistoryReply>($"history/clients?N={ListLength}", cancel);
        var domains = GetAsync<DomainsReply>($"stats/top_domains?blocked=true&count={ListLength}", cancel);
        var allowed = GetAsync<DomainsReply>($"stats/top_domains?count={ListLength}", cancel);
        var upstreams = ExtraAsync<UpstreamsReply>("stats/upstreams", cancel);
        var padd = ExtraAsync<PaddReply>("padd", cancel);
        var byBlocked = GetAsync<ClientsReply>($"stats/top_clients?blocked=true&count={ListLength}", cancel);
        var byQueries = GetAsync<ClientsReply>($"stats/top_clients?count={ListLength}", cancel);
        var blocking = GetAsync<BlockingReply>("dns/blocking", cancel);
        await Task.WhenAll(summary, history, activity, domains, allowed, upstreams, padd, byBlocked, byQueries, blocking, access);

        return Translate.Snapshot(await summary, await history, await activity, await domains, await allowed, await upstreams, await padd,
            await byBlocked, await byQueries, await blocking, await access, DateTimeOffset.Now);
    }

    /// <summary>For what the dashboard can do without: null if the Pi-hole doesn't answer it.</summary>
    private async Task<T?> ExtraAsync<T>(string path, CancellationToken cancel) where T : class
    {
        try { return await GetAsync<T>(path, cancel); }
        catch (PiholeException) { return null; }
    }

    /// <summary>The Pi-hole keeps app passwords away from its settings, unless its owner has turned on app_sudo.</summary>
    private async Task<Access> AccessAsync(Session session, CancellationToken cancel)
    {
        if (!session.IsApp) return Access.Full;
        var reply = await GetAsync<AppSudoReply>("config/webserver/api/app_sudo", cancel);
        return reply.Config?.Webserver?.Api?.AppSudo == true ? Access.Full : Access.AppPassword;
    }

    /// <summary>Signs out, which frees the session seat on the Pi-hole. Gives up quietly after two seconds.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_closing.IsCancellationRequested) return;
        await _closing.CancelAsync();

        // A sign-in that is under way either finishes or is cancelled first, so no session is left behind.
        await _signIn.WaitAsync();
        var id = _session?.Id;
        _session = null;
        _signIn.Release();

        if (id is not null)
        {
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                using var request = Request(HttpMethod.Delete, "auth", id);
                using var _ = await _http.SendAsync(request, limit.Token);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                // The session runs out by itself.
            }
        }
        _slow.Dispose();
        _http.Dispose();
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancel) where T : class
    {
        using var response = await SignedAsync(HttpMethod.Get, path, null, false, cancel);
        ThrowIfUnusable(response);
        return await ParseAsync<T>(response, cancel);
    }

    /// <param name="streamed">Return as soon as the answer starts, and allow it to take long.</param>
    private async Task<HttpResponseMessage> SignedAsync(HttpMethod method, string path, object? body, bool streamed, CancellationToken cancel)
    {
        async Task<HttpResponseMessage> Send(Session session)
        {
            var request = Request(method, path, session.Id);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
                await request.Content.LoadIntoBufferAsync(cancel);
            }
            return await SendAsync(request, cancel, streamed);
        }

        var session = await SessionAsync(null, cancel);
        var response = await Send(session);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // The session ran out, or the Pi-hole restarted. Sign in again, once.
            response.Dispose();
            session = await SessionAsync(session, cancel);
            response = await Send(session);
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            throw new PiholeException(Fault.WrongPassword, "The Pi-hole keeps ending the session. Check the password in Settings.");
        }
        return response;
    }

    /// <param name="expired">The session that was just refused, so only the first caller to notice signs in again.</param>
    private async Task<Session> SessionAsync(Session? expired, CancellationToken cancel)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, _closing.Token);
        await _signIn.WaitAsync(linked.Token);
        try
        {
            if (_session is null || ReferenceEquals(_session, expired))
            {
                _session = null;
                linked.Token.ThrowIfCancellationRequested();
                _session = await SignInAsync();
            }
            return _session;
        }
        finally
        {
            _signIn.Release();
        }
    }

    // Not cancellable on purpose: once the password is sent, the session it opens has to be known to be closed again.
    private async Task<Session> SignInAsync()
    {
        var request = _password.Length == 0
            ? Request(HttpMethod.Get, "auth", null)
            : Request(HttpMethod.Post, "auth", null);
        if (_password.Length > 0)
        {
            request.Content = JsonContent.Create(new { password = _password });
            await request.Content.LoadIntoBufferAsync();
        }

        using var response = await SendAsync(request, CancellationToken.None);
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)) ThrowIfUnusable(response);
        var reply = await ParseAsync<AuthReply>(response, CancellationToken.None);

        if (response.IsSuccessStatusCode && reply.Session is { Valid: true } session) return new Session(session.Sid,
            IsApp: session.Message?.Contains("app-password", StringComparison.OrdinalIgnoreCase) == true);

        if (reply.Session?.Totp == true || reply.Error?.Message?.Contains("2FA", StringComparison.OrdinalIgnoreCase) == true)
            throw new PiholeException(Fault.AppPasswordNeeded,
                "This Pi-hole uses two-factor sign-in. Create an app password in its web interface and use that here.");
        if (reply.Session is null && reply.Error is null) throw NotPihole();
        throw _password.Length == 0
            ? new PiholeException(Fault.PasswordNeeded, "This Pi-hole needs a password. Enter it in Settings.")
            : new PiholeException(Fault.WrongPassword, "The Pi-hole didn't accept the password.");
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? sessionId)
    {
        var request = new HttpRequestMessage(method, new Uri(_address.Root, "api/" + path));
        // A header rather than ?sid=, so the session id stays out of access logs.
        if (sessionId is not null) request.Headers.TryAddWithoutValidation("X-FTL-SID", sessionId);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel, bool streamed = false)
    {
        using (request)
        {
            try
            {
                return streamed
                    ? await _slow.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                    : await _http.SendAsync(request, cancel);
            }
            catch (TaskCanceledException e) when (e.InnerException is TimeoutException)
            {
                throw new PiholeException(Fault.TimedOut, "The Pi-hole didn't answer in time.");
            }
            catch (HttpRequestException e)
            {
                throw Explain(e);
            }
        }
    }

    private PiholeException Explain(HttpRequestException e) => e.HttpRequestError switch
    {
        HttpRequestError.SecureConnectionError when _refusedCertificate is { } print => new PiholeException(
            Fault.UntrustedCertificate,
            _trustedCertificate is null
                ? "Windows doesn't trust this Pi-hole's certificate. That's normal for the one Pi-hole makes for itself."
                : "The Pi-hole's certificate has changed since you trusted it.",
            print),
        HttpRequestError.SecureConnectionError => new PiholeException(Fault.SecureChannel,
            "A secure connection couldn't be made. If this Pi-hole only offers plain HTTP, start the address with http://."),
        HttpRequestError.NameResolutionError => new PiholeException(Fault.Unreachable, "No device with that name was found."),
        HttpRequestError.ConfigurationLimitExceeded or HttpRequestError.InvalidResponse => NotPihole(),
        _ when e.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused } =>
            new PiholeException(Fault.Unreachable, "The connection was refused. Check the address and port."),
        _ => new PiholeException(Fault.Unreachable, "The Pi-hole couldn't be reached."),
    };

    private bool CheckCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (certificate is null) return false;
        var print = Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
        if (string.Equals(print, _trustedCertificate, StringComparison.OrdinalIgnoreCase)) return true;
        _refusedCertificate = print;
        return false;
    }

    private static void ThrowIfUnusable(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var status = (int)response.StatusCode;
        throw status switch
        {
            429 => new PiholeException(Fault.Busy,
                "The Pi-hole isn't accepting sign-ins right now: too many attempts, or all its sessions are in use."),
            >= 300 and < 400 => new PiholeException(Fault.NotPihole,
                "That address redirects somewhere else. Enter the Pi-hole's final address, often the https:// one."),
            >= 500 => new PiholeException(Fault.Unreachable, $"The Pi-hole reported a problem of its own (HTTP {status})."),
            _ => NotPihole(),
        };
    }

    private static async Task<T> ParseAsync<T>(HttpResponseMessage response, CancellationToken cancel) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, cancel) ?? throw NotPihole();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        {
            throw NotPihole();
        }
    }

    internal static PiholeException NotPihole() => new(Fault.NotPihole,
        "That address didn't answer like a Pi-hole. SINKHOLE needs Pi-hole v6 or newer.");
}
