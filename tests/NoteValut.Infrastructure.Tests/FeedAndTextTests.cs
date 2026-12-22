using System.Text.Json;
using NoteValut.Infrastructure.Services;

namespace NoteValut.Infrastructure.Tests;

public class FeedAndTextTests
{
    [Fact]
    public void Absolute_http_links_keep_host_without_www()
    {
        var (href, host) = FeedLink.Resolve("https://www.bbc.com/news/world-1", "https://fallback.test");
        Assert.Equal("https://www.bbc.com/news/world-1", href);
        Assert.Equal("bbc.com", host);
    }

    [Fact]
    public void Relative_or_unsafe_links_use_the_fallback()
    {
        var (href, host) = FeedLink.Resolve("javascript:alert(1)", "https://fallback.test/story");
        Assert.Equal("https://fallback.test/story", href);
        Assert.Null(host);
    }

    [Fact]
    public void Clip_trims_and_limits_length()
    {
        Assert.Equal("abcd", FeedLink.Clip("  abcdef  ", 4));
        Assert.Equal("", FeedLink.Clip(null, 8));
    }

    [Fact]
    public void Html_becomes_plain_text()
    {
        var text = PlainText.FromHtml("<p>Hello<br>vault</p><p>Next</p>");
        Assert.Contains("Hello", text);
        Assert.Contains("vault", text);
        Assert.Contains("Next", text);
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void Adf_walks_nested_text()
    {
        using var doc = JsonDocument.Parse(
            """
            {"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Ship it"}]}]}
            """);
        Assert.Equal("Ship it", PlainText.FromAdf(doc.RootElement));
    }

    [Fact]
    public void Clip_shortens_long_values()
    {
        Assert.Equal("abc", PlainText.Clip("abcdef", 3));
    }
}
