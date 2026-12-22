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
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=()", response.Headers.GetValues("Permissions-Policy").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Cross-Origin-Opener-Policy").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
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
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("location.replace(\"/\")", html);
        Assert.DoesNotContain("evil.example", html);
    }
}
