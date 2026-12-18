using System.Diagnostics.CodeAnalysis;

namespace Sinkhole.Core;

/// <summary>Where the Pi-hole is: scheme, host, port and an optional path prefix for reverse proxies.</summary>
public sealed record PiholeAddress
{
    private PiholeAddress(Uri root) => Root = root;

    /// <summary>Always ends in a slash, so API paths can be resolved against it.</summary>
    public Uri Root { get; }

    public bool IsEncrypted => Root.Scheme == Uri.UriSchemeHttps;

    /// <summary>Scheme, host and port. A saved password is only ever used for the origin it was saved with.</summary>
    public string Origin => Root.GetLeftPart(UriPartial.Authority).ToLowerInvariant();

    public override string ToString() => Root.AbsoluteUri.TrimEnd('/');

    /// <summary>
    /// Reads what someone would type or paste: "pi.hole", "https://10.0.0.2:8443", or the web interface's own
    /// "http://pi.hole/admin/login". Without a scheme it assumes https.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out PiholeAddress? address)
    {
        address = null;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return false;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        if (uri.Host.Length == 0) return false;

        // Keep a proxy prefix, but drop the web interface's and the API's own paths.
        var kept = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .TakeWhile(part => !part.Equals("admin", StringComparison.OrdinalIgnoreCase)
                            && !part.Equals("api", StringComparison.OrdinalIgnoreCase));

        // UriBuilder starts clean, so user names, passwords, queries and fragments in the text are left behind.
        var root = new UriBuilder(uri.Scheme, uri.Host, uri.Port, string.Join('/', kept)).Uri;
        address = new PiholeAddress(root.AbsoluteUri.EndsWith('/') ? root : new Uri(root.AbsoluteUri + "/"));
        return true;
    }
}
