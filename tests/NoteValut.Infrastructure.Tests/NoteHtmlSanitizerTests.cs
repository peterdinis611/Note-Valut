using NoteValut.Infrastructure.Services;

namespace NoteValut.Infrastructure.Tests;

public class NoteHtmlSanitizerTests
{
    [Fact]
    public void Blank_html_becomes_an_empty_paragraph()
    {
        Assert.Equal("<p></p>", NoteHtmlSanitizer.Clean("  "));
    }

    [Fact]
    public void Safe_formatting_is_kept()
    {
        var clean = NoteHtmlSanitizer.Clean("<p>Hello <strong>vault</strong></p>");
        Assert.Contains("<strong>vault</strong>", clean);
        Assert.Contains("Hello", clean);
    }

    [Fact]
    public void Scripts_and_event_handlers_are_removed()
    {
        var clean = NoteHtmlSanitizer.Clean("""<p onclick="alert(1)">Hi</p><script>alert(1)</script><img src="https://example.com/a.png" onerror="alert(1)">""");
        Assert.DoesNotContain("script", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Hi", clean);
    }

    [Fact]
    public void Javascript_links_are_removed()
    {
        var clean = NoteHtmlSanitizer.Clean("""<p><a href="javascript:alert(1)">click</a></p>""");
        Assert.DoesNotContain("javascript:", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("click", clean);
    }

    [Fact]
    public void File_images_and_https_images_are_kept()
    {
        var id = Guid.NewGuid();
        var clean = NoteHtmlSanitizer.Clean($"""<p><img src="/api/files/{id}" alt="shot"><img src="https://cdn.example/a.png" alt="cdn"></p>""");
        Assert.Contains($"/api/files/{id}", clean);
        Assert.Contains("https://cdn.example/a.png", clean);
    }

    [Fact]
    public void Unsafe_image_sources_are_stripped()
    {
        var clean = NoteHtmlSanitizer.Clean("""<p><img src="javascript:alert(1)" alt="x"><img src="data:text/html,hi" alt="y"></p>""");
        Assert.DoesNotContain("javascript:", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:text/html", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Http_images_are_stripped()
    {
        var clean = NoteHtmlSanitizer.Clean("""<p><img src="http://cdn.example/a.png" alt="cdn"></p>""");
        Assert.DoesNotContain("http://cdn.example/a.png", clean);
    }

    [Fact]
    public void Editor_color_styles_are_kept_and_unknown_classes_are_removed()
    {
        var clean = NoteHtmlSanitizer.Clean("""<p><span class="evil" style="color: #d44c47">Red</span><code class="language-js">const x = 1;</code></p>""");
        Assert.Contains("color", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("language-js", clean);
        Assert.DoesNotContain("evil", clean);
        Assert.Contains("Red", clean);
    }

    [Fact]
    public void Wiki_links_callouts_and_toggles_are_kept()
    {
        var id = Guid.NewGuid();
        var clean = NoteHtmlSanitizer.Clean($"""
            <p><a data-type="wiki" data-note-id="{id}" href="/notes/{id}">Lisabon</a></p>
            <aside data-type="callout" data-tone="warn"><p>Watch</p></aside>
            <div data-type="toggle" data-open="false"><p data-type="toggle-title">More</p><div data-type="toggle-body"><p>Hidden</p></div></div>
            """);
        Assert.Contains($"/notes/{id}", clean);
        Assert.Contains("data-type=\"wiki\"", clean);
        Assert.Contains("data-tone=\"warn\"", clean);
        Assert.Contains("data-type=\"toggle\"", clean);
        Assert.Contains("data-open=\"false\"", clean);
        Assert.Contains("Hidden", clean);
        Assert.DoesNotContain("javascript:", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Columns_bookmarks_embeds_and_synced_blocks_are_kept()
    {
        var databaseId = Guid.NewGuid();
        var syncId = Guid.NewGuid();
        var clean = NoteHtmlSanitizer.Clean($"""
            <div data-type="columns" data-cols="2"><div data-type="column"><p data-block-id="abc">Left</p></div><div data-type="column"><p>Right</p></div></div>
            <a data-type="bookmark" href="https://example.com" data-bookmark-title="Example" data-bookmark-desc="A page"><strong>Example</strong></a>
            <div data-type="database" data-database-id="{databaseId}"></div>
            <div data-type="sync" data-sync-id="{syncId}"><p>Shared</p></div>
            """);
        Assert.Contains("data-type=\"columns\"", clean);
        Assert.Contains("data-cols=\"2\"", clean);
        Assert.Contains("data-block-id=\"abc\"", clean);
        var nested = NoteHtmlSanitizer.Clean("""<div data-type="columns" data-cols="2"><div data-type="column"><p data-block-id="nested-1">Left</p></div></div>""");
        Assert.Contains("data-block-id=\"nested-1\"", nested);
        Assert.Contains("data-type=\"bookmark\"", clean);
        Assert.Contains($"data-database-id=\"{databaseId}\"", clean);
        Assert.Contains($"data-sync-id=\"{syncId}\"", clean);
        Assert.Contains("Shared", clean);
    }

    [Fact]
    public void Media_blocks_keep_vault_file_sources()
    {
        var id = Guid.NewGuid();
        var clean = NoteHtmlSanitizer.Clean($"""
            <div data-type="media" data-kind="video" data-file-id="{id}"><video src="/api/files/{id}" controls></video></div>
            <div data-type="media" data-kind="pdf"><iframe src="/api/files/{id}"></iframe></div>
            <video src="https://evil.example/a.mp4"></video>
            """);
        Assert.Contains($"/api/files/{id}", clean);
        Assert.DoesNotContain("evil.example", clean);
    }
}
