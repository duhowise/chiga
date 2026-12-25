namespace Chiga.Core;

/// <summary>
/// The app origin's shell and cache boundary: which paths another handler owns,
/// which paths the shell answers, how each response caches, and the security
/// headers every response carries. The Worker and the desktop tests share this
/// policy so the browser and the workerd surface cannot drift apart.
/// </summary>
public static class ShellPolicy
{
    /// <summary>The one security policy on the app origin; no third-party script.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; "
        + "script-src 'self'; "
        + "style-src 'self' 'unsafe-inline'; "
        + "img-src 'self' data: blob:; "
        + "font-src 'self'; "
        + "connect-src 'self'; "
        + "worker-src 'self'; "
        + "manifest-src 'self'; "
        + "object-src 'none'; "
        + "base-uri 'self'; "
        + "form-action 'self'; "
        + "frame-ancestors 'none'";

    public const string ShellDocumentPath = "/index.html";

    // Another handler owns these prefixes; the shell never answers them and the
    // service worker never caches them. The retired identity-server prefixes
    // (/bff, /connect, /.well-known) were removed in CHIGA-D-158 — the Worker
    // Router has only /api/*, /health and /passport.
    private static readonly string[] BypassPrefixes =
    {
        "/api",
        "/health",
        "/passport",
    };

    // Icons are content-addressed by their role and never rewritten in place.
    private static readonly string[] ImmutablePrefixes =
    {
        "/icons/",
    };

    /// <summary>True when the route belongs to an API, auth, callback or health handler.</summary>
    public static bool IsBypassPath(string path)
    {
        var normalized = Normalize(path);
        foreach (var prefix in BypassPrefixes)
        {
            if (normalized.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True for a client route the shell document answers: no bypass prefix and
    /// no file extension. A missing file with an extension is a 404, never the
    /// shell dressed as that file.
    /// </summary>
    public static bool ServesShellDocument(string path)
    {
        var normalized = Normalize(path);
        return !IsBypassPath(normalized) && !HasExtension(normalized);
    }

    /// <summary>True for a static file path the asset binding should answer.</summary>
    public static bool IsStaticAssetPath(string path)
    {
        var normalized = Normalize(path);
        return !IsBypassPath(normalized) && HasExtension(normalized);
    }

    /// <summary>
    /// The HTTP cache policy for a path. The worker, the manifest and the shell
    /// document must revalidate on every launch; a cached `sw.js` is how a device
    /// sticks to an old build. API and auth responses are never stored.
    /// </summary>
    public static string CacheControlFor(string path)
    {
        var normalized = Normalize(path);
        if (IsBypassPath(normalized))
        {
            return "no-store";
        }

        foreach (var prefix in ImmutablePrefixes)
        {
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return "public, max-age=31536000, immutable";
            }
        }

        return "no-cache, must-revalidate";
    }

    /// <summary>
    /// Every security header the app origin carries. HSTS rides only on HTTPS;
    /// a browser ignores it on HTTP and local `wrangler dev` must stay plain HTTP.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> SecurityHeaders(bool isHttps)
    {
        var headers = new List<KeyValuePair<string, string>>
        {
            new("Content-Security-Policy", ContentSecurityPolicy),
            new("X-Content-Type-Options", "nosniff"),
            new("Referrer-Policy", "no-referrer"),
            new("X-Frame-Options", "DENY"),
            new("Permissions-Policy", "geolocation=(), microphone=()"),
        };
        if (isHttps)
        {
            headers.Add(new KeyValuePair<string, string>(
                "Strict-Transport-Security",
                "max-age=31536000; includeSubDomains"));
        }
        return headers;
    }

    public static bool HasExtension(string path)
    {
        var normalized = Normalize(path);
        var lastSlash = normalized.LastIndexOf('/');
        var lastSegment = lastSlash >= 0 ? normalized[(lastSlash + 1)..] : normalized;
        return lastSegment.LastIndexOf('.') > 0;
    }

    private static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "/";
        }

        return path[0] == '/' ? path : "/" + path;
    }
}
