using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ShellPolicyTests
{
    [Theory]
    [InlineData("/api")]
    [InlineData("/api/v1/tenants/ashaiman/health")]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    [InlineData("/passport/adom-nsuo/B-0412-A")]
    public void Bypass_Paths_Belong_To_Other_Handlers(string path)
    {
        Assert.True(ShellPolicy.IsBypassPath(path));
        Assert.False(ShellPolicy.ServesShellDocument(path));
        Assert.False(ShellPolicy.IsStaticAssetPath(path));
        Assert.Equal("no-store", ShellPolicy.CacheControlFor(path));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/roles")]
    [InlineData("/s/ashaiman")]
    [InlineData("/owner/overview")]
    public void Client_Routes_Are_Answered_By_The_Shell_Document(string path)
    {
        Assert.False(ShellPolicy.IsBypassPath(path));
        Assert.True(ShellPolicy.ServesShellDocument(path));
        Assert.False(ShellPolicy.IsStaticAssetPath(path));
        Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor(path));
    }

    [Theory]
    [InlineData("/index.html")]
    [InlineData("/app.js")]
    [InlineData("/app.css")]
    [InlineData("/sw.js")]
    [InlineData("/manifest.webmanifest")]
    [InlineData("/icons/icon-192.png")]
    [InlineData("/missing.js")]
    public void File_Paths_Are_Static_Assets_Not_Shell_Navigation(string path)
    {
        Assert.False(ShellPolicy.IsBypassPath(path));
        Assert.False(ShellPolicy.ServesShellDocument(path));
        Assert.True(ShellPolicy.IsStaticAssetPath(path));
    }

    [Fact]
    public void Shell_Worker_Manifest_And_Icons_Carry_The_Right_Cache_Policy()
    {
        Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor("/index.html"));
        Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor("/sw.js"));
        Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor("/manifest.webmanifest"));
        Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor("/app.js"));
        Assert.Equal("public, max-age=31536000, immutable", ShellPolicy.CacheControlFor("/icons/icon-192.png"));
        Assert.Equal("public, max-age=31536000, immutable", ShellPolicy.CacheControlFor("/icons/apple-touch-icon.png"));
    }

    [Fact]
    public void Paths_With_A_Dot_Only_Are_Not_Static_Files()
    {
        // A client route may contain a dot in a parent segment; the last segment
        // decides whether the path names a file.
        Assert.True(ShellPolicy.ServesShellDocument("/v1.0/overview"));
        Assert.True(ShellPolicy.IsStaticAssetPath("/v1.0/app.js"));
        Assert.False(ShellPolicy.IsBypassPath("/healthcheck"));
        Assert.False(ShellPolicy.IsBypassPath("/apiary"));
        Assert.False(ShellPolicy.IsBypassPath("/passportx"));
    }

    [Fact]
    public void Retired_Identity_Server_Prefixes_Are_Ordinary_Client_Routes()
    {
        // The identity server never shipped (CHIGA-D-158): /bff, /connect and
        // /.well-known are no longer bypassed — they answer the shell document
        // like any other unknown client route, and never cache as API responses.
        foreach (var path in new[] { "/bff/user", "/connect/authorize", "/.well-known/openid-configuration" })
        {
            Assert.False(ShellPolicy.IsBypassPath(path));
            Assert.True(ShellPolicy.ServesShellDocument(path));
            Assert.False(ShellPolicy.IsStaticAssetPath(path));
            Assert.Equal("no-cache, must-revalidate", ShellPolicy.CacheControlFor(path));
        }
    }

    [Fact]
    public void Content_Security_Policy_Keeps_The_App_Same_Origin_And_Script_Safe()
    {
        var csp = ShellPolicy.ContentSecurityPolicy;
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("style-src 'self' 'unsafe-inline'", csp);
        Assert.Contains("img-src 'self' data: blob:", csp);
        Assert.Contains("connect-src 'self'", csp);
        Assert.Contains("worker-src 'self'", csp);
        Assert.Contains("manifest-src 'self'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("base-uri 'self'", csp);
        Assert.Contains("form-action 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.DoesNotContain("unsafe-eval", csp);
        Assert.DoesNotContain("unsafe-inline", csp.Split(';')[1]);
    }

    [Fact]
    public void Security_Headers_Ride_On_Every_Response_And_Hsts_Only_On_Https()
    {
        var http = ShellPolicy.SecurityHeaders(false);
        var names = http.Select(header => header.Key).ToArray();
        Assert.Contains("Content-Security-Policy", names);
        Assert.Contains("X-Content-Type-Options", names);
        Assert.Contains("Referrer-Policy", names);
        Assert.Contains("X-Frame-Options", names);
        Assert.Contains("Permissions-Policy", names);
        Assert.DoesNotContain("Strict-Transport-Security", names);
        Assert.Equal("nosniff", http.Single(header => header.Key == "X-Content-Type-Options").Value);
        Assert.Equal("no-referrer", http.Single(header => header.Key == "Referrer-Policy").Value);
        Assert.Equal("DENY", http.Single(header => header.Key == "X-Frame-Options").Value);
        Assert.Equal("geolocation=(), microphone=()", http.Single(header => header.Key == "Permissions-Policy").Value);

        var https = ShellPolicy.SecurityHeaders(true);
        Assert.Contains(
            https,
            header => header.Key == "Strict-Transport-Security"
                && header.Value == "max-age=31536000; includeSubDomains");
    }
}
