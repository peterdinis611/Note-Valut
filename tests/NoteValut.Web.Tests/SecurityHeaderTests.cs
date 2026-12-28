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
    public async Task Blazor_rejects_a_cross_site_origin()
    {
        var client = TestAccounts.Client(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/_blazor/negotiate");
        request.Headers.TryAddWithoutValidation("Origin", "https://evil.example");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Unsigned_jwt_is_rejected()
    {
        var client = TestAccounts.Client(_factory);
        var header = Convert.ToBase64String("""{"alg":"none","typ":"JWT"}"""u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var payload = Convert.ToBase64String("""{"sub":"admin","role":"SuperAdmin","exp":1999999999}"""u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", $"{header}.{payload}.");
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
