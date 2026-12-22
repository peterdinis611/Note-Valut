using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Services;

namespace NoteValut.Infrastructure.Tests;

public class BbcWorldServiceTests
{
    private const string Feed = """
        <?xml version="1.0"?>
        <rss version="2.0" xmlns:media="http://search.yahoo.com/mrss/">
          <channel>
            <item>
              <title>World &lt;story&gt;</title>
              <link>https://www.bbc.com/news/world-123</link>
              <guid>world-123</guid>
              <pubDate>Mon, 21 Dec 2026 10:00:00 GMT</pubDate>
              <description>A short summary about the vault.</description>
              <media:thumbnail url="https://ichef.bbci.co.uk/news/image.jpg" />
            </item>
            <item>
              <title>Second story</title>
              <link>https://www.bbc.co.uk/news/world-456</link>
              <guid>world-456</guid>
              <description>Another item.</description>
            </item>
            <item>
              <title>Blocked host</title>
              <link>https://evil.example/story</link>
            </item>
            <item>
              <title>Bad image host</title>
              <link>https://www.bbc.com/news/world-789</link>
              <media:thumbnail url="https://evil.example/image.jpg" />
            </item>
          </channel>
        </rss>
        """;

    [Fact]
    public async Task Feed_keeps_bbc_stories_and_drops_foreign_hosts()
    {
        var service = Create(Feed);
        var page = await service.ListAsync(new BbcQuery { PageSize = 12, Refresh = true });

        Assert.Equal(3, page.TotalCount);
        Assert.Equal("World story", page.Items[0].Title);
        Assert.Equal("https://ichef.bbci.co.uk/news/image.jpg", page.Items[0].Image);
        Assert.DoesNotContain(page.Items, story => story.Href.Contains("evil.example", StringComparison.OrdinalIgnoreCase));
        Assert.Null(page.Items.Single(story => story.Id == "https://www.bbc.com/news/world-789").Image);
    }

    [Fact]
    public async Task Search_filters_title_and_summary()
    {
        var service = Create(Feed);
        var page = await service.ListAsync(new BbcQuery { Search = "vault", PageSize = 12, Refresh = true });
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("world-123", page.Items[0].Id);
    }

    [Fact]
    public async Task Broken_feed_surfaces_a_stable_error()
    {
        var service = Create("not-xml", HttpStatusCode.OK);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ListAsync(new BbcQuery { Refresh = true }));
        Assert.Equal("BBC World could not be loaded.", error.Message);
    }

    private static BbcWorldService Create(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new StubHandler(body, status);
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://feeds.bbci.co.uk/") };
        return new BbcWorldService(new StubFactory(client), new MemoryCache(new MemoryCacheOptions()));
    }

    private sealed class StubFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(string body, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/rss+xml")
            });
    }
}
