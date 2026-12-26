using System.Net;
using System.Net.Http.Json;

namespace NoteValut.Web.Tests;

[Trait("Category", "Smoke")]
public class SmokeTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public SmokeTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_reports_the_database_is_reachable()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", body?.Status);
    }

    [Theory]
    [InlineData("/", "Note-Valut")]
    [InlineData("/login", "Note-Valut")]
    [InlineData("/register", "Note-Valut")]
    [InlineData("/robots.txt", "Sitemap:")]
    [InlineData("/sitemap.xml", "urlset")]
    [InlineData("/terms", "Note-Valut")]
    [InlineData("/llms.txt", "Automated copying is not permitted")]
    [InlineData("/llms-full.txt", "TDM-Reservation: 1")]
    public async Task Public_pages_load(string path, string marker)
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(marker, html);
    }

    [Fact]
    public async Task Stylesheet_is_served()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/app.css");

        var css = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/css", response.Content.Headers.ContentType?.MediaType ?? "");
        Assert.True(css.Length > 100_000, $"Stylesheet was only {css.Length} characters.");
    }

    [Fact]
    public async Task Signed_out_dashboard_asks_for_login()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/401?from=", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Demo_can_open_the_vault_and_permissions()
    {
        var client = await TestAccounts.DemoAsync(_factory);

        foreach (var path in new[] { "/dashboard", "/notes", "/calendar", "/settings", "/permissions", "/logs" })
        {
            var response = await client.GetAsync(path);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Note-Valut", html);
        }
    }

    [Fact]
    public async Task Regular_user_is_kept_out_of_permissions_and_logs()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);

        foreach (var path in new[] { "/permissions", "/logs" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.StartsWith("/403?from=", response.Headers.Location?.OriginalString);
        }

        var notes = await client.GetAsync("/notes");
        Assert.Equal(HttpStatusCode.OK, notes.StatusCode);
    }

    private sealed record HealthResponse(string Status);
}
