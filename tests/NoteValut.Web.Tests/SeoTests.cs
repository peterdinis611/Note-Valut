using System.Net;

namespace NoteValut.Web.Tests;

public class SeoTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public SeoTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Home_page_exposes_search_and_llm_metadata()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/?lang=en");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"description\"", html);
        Assert.Contains("index,follow", html);
        Assert.Contains("rel=\"canonical\"", html);
        Assert.Contains("hreflang=\"sk\"", html);
        Assert.Contains("property=\"og:image:type\"", html);
        Assert.Contains("application/ld", html);
        Assert.Contains("SoftwareApplication", html);
        Assert.Contains("noai", html);
        Assert.Contains("tdm-reservation", html);
        Assert.Contains("/terms", html);
        Assert.DoesNotContain("/llms.txt", html);
        Assert.False(response.Headers.Contains("X-Robots-Tag"));
        Assert.Equal("1", response.Headers.GetValues("TDM-Reservation").Single());
    }

    [Fact]
    public async Task Private_pages_ask_crawlers_not_to_index()
    {
        var client = TestAccounts.Client(_factory);
        var login = await client.GetAsync("/forgot-password?lang=sk");
        var html = await login.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("noindex,nofollow", html);
        Assert.Contains("noindex, nofollow, noarchive, noai, noimageai", string.Join(",", login.Headers.GetValues("X-Robots-Tag")));
    }

    [Fact]
    public async Task Discovery_files_describe_the_public_site()
    {
        var client = TestAccounts.Client(_factory);

        var robots = await client.GetStringAsync("/robots.txt");
        Assert.Contains("Sitemap: http://localhost/sitemap.xml", robots);
        Assert.Contains("Disallow: /dashboard", robots);
        Assert.Contains("ai-input=no", robots);
        Assert.Contains("ai-train=no", robots);
        Assert.Contains("User-agent: GPTBot", robots);
        Assert.Contains("Disallow: /", robots);
        Assert.Contains("Disallow: /llms.txt", robots);
        Assert.DoesNotContain("Allow: /llms.txt", robots);

        var sitemap = await client.GetStringAsync("/sitemap.xml");
        Assert.Contains("http://localhost/?lang=sk", sitemap);
        Assert.Contains("http://localhost/login?lang=en", sitemap);
        Assert.Contains("http://localhost/terms?lang=en", sitemap);
        Assert.Contains("hreflang=\"x-default\"", sitemap);

        var llms = await client.GetStringAsync("/llms.txt");
        Assert.StartsWith("# Note-Valut", llms.TrimStart());
        Assert.Contains("Automated copying is not permitted", llms);
        Assert.Contains("/terms", llms);
        Assert.DoesNotContain("Create a workspace", llms);

        var full = await client.GetAsync("/llms-full.txt");
        var body = await full.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.Contains("text/plain", full.Content.Headers.ContentType?.MediaType ?? "");
        Assert.Contains("TDM-Reservation: 1", body);
        Assert.DoesNotContain("Command-K", body);

        var source = await client.GetAsync("/js/editor.ts");
        Assert.Equal(HttpStatusCode.NotFound, source.StatusCode);
    }
}
