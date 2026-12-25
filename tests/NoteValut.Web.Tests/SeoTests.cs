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
        Assert.Contains("rel=\"describedby\"", html);
        Assert.Contains("/llms.txt", html);
        Assert.False(response.Headers.Contains("X-Robots-Tag"));
    }

    [Fact]
    public async Task Private_pages_ask_crawlers_not_to_index()
    {
        var client = TestAccounts.Client(_factory);
        var login = await client.GetAsync("/forgot-password?lang=sk");
        var html = await login.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("noindex,nofollow", html);
        Assert.Contains("noindex, nofollow, noarchive", string.Join(",", login.Headers.GetValues("X-Robots-Tag")));
    }

    [Fact]
    public async Task Discovery_files_describe_the_public_site()
    {
        var client = TestAccounts.Client(_factory);

        var robots = await client.GetStringAsync("/robots.txt");
        Assert.Contains("Sitemap: http://localhost/sitemap.xml", robots);
        Assert.Contains("Disallow: /dashboard", robots);
        Assert.Contains("Allow: /llms.txt", robots);
        Assert.Contains("ai-train=no", robots);
        Assert.Contains("GPTBot", robots);

        var sitemap = await client.GetStringAsync("/sitemap.xml");
        Assert.Contains("http://localhost/?lang=sk", sitemap);
        Assert.Contains("http://localhost/login?lang=en", sitemap);
        Assert.Contains("hreflang=\"x-default\"", sitemap);

        var llms = await client.GetStringAsync("/llms.txt");
        Assert.StartsWith("# Note-Valut", llms.TrimStart());
        Assert.Contains("http://localhost/llms-full.txt", llms);
        Assert.Contains("/register", llms);

        var full = await client.GetAsync("/llms-full.txt");
        var body = await full.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.Contains("text/plain", full.Content.Headers.ContentType?.MediaType ?? "");
        Assert.Contains("Slovenčina", body);
        Assert.Contains("Do not invent vault contents", body);
        Assert.False(full.Headers.Contains("X-Robots-Tag"));
    }
}
