using System.Net;

namespace NoteValut.Web.Tests;

public class StatusPageTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public StatusPageTests(NoteValutAppFactory factory) => _factory = factory;

    [Theory]
    [InlineData("/401", HttpStatusCode.Unauthorized, "401")]
    [InlineData("/403", HttpStatusCode.Forbidden, "403")]
    [InlineData("/500", HttpStatusCode.InternalServerError, "500")]
    [InlineData("/Error", HttpStatusCode.InternalServerError, "500")]
    public async Task Status_pages_render_their_code(string path, HttpStatusCode status, string code)
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(status, response.StatusCode);
        Assert.Contains($">{code}<", html);
        Assert.Contains("nv-folio", html);
    }

    [Fact]
    public async Task Signed_out_page_shows_the_unauthorized_folio()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/401?from=%2Fdashboard", response.Headers.Location?.OriginalString);

        var page = await client.GetAsync(response.Headers.Location);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, page.StatusCode);
        Assert.Contains("nv-folio", html);
        Assert.Contains("/login?next=", html);
        Assert.Contains("/dashboard", html);
    }

    [Fact]
    public async Task Api_without_a_session_stays_json_unauthorized()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("nv-folio", await response.Content.ReadAsStringAsync());
    }
}
