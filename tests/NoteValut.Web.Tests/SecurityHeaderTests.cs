using System.Net;

namespace NoteValut.Web.Tests;

public class SecurityHeaderTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public SecurityHeaderTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_page_sends_security_headers()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Contains("DENY", response.Headers.GetValues("X-Frame-Options"));
        Assert.Contains("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy"));
        Assert.Contains("camera=()", string.Join(",", response.Headers.GetValues("Permissions-Policy")));
        Assert.Contains("same-origin", response.Headers.GetValues("Cross-Origin-Opener-Policy"));
        Assert.Contains("same-origin", response.Headers.GetValues("Cross-Origin-Resource-Policy"));
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("wasm-unsafe-eval", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("img-src 'self' data: blob: https:", csp);
        Assert.DoesNotContain("img-src 'self' data: blob: https: http:", csp);
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Api_without_a_session_is_unauthorized()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Locale_switch_blocks_open_redirects()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/locale/sk?redirect=https://evil.example");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.DoesNotContain("evil.example", response.Headers.Location?.OriginalString ?? "");
    }
}
