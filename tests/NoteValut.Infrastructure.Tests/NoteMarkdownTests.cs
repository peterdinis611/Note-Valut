using NoteValut.Application.Common;

namespace NoteValut.Infrastructure.Tests;

public class NoteMarkdownTests
{
    [Fact]
    public void Markdown_becomes_headings_lists_and_links()
    {
        var html = NoteMarkdown.ToHtml("# Trip\n\n- Pack\n- Go\n\nSee [site](https://example.com).");
        Assert.Contains("<h1>Trip</h1>", html);
        Assert.Contains("<li><p>Pack</p></li>", html);
        Assert.Contains("href=\"https://example.com\"", html);
        Assert.Equal("Trip", NoteMarkdown.TitleFrom("notes.md", "# Trip\n\nBody"));
    }

    [Fact]
    public void Wiki_links_and_todos_survive_markdown()
    {
        var html = NoteMarkdown.ToHtml("- [ ] Pack\n\nSee [[Lisabon]].");
        Assert.Contains("data-type=\"taskItem\"", html);
        Assert.Contains("[[Lisabon]]", html);
        var markdown = NoteMarkdown.ToMarkdown("Plan", "<p>See <a data-type=\"wiki\" href=\"/notes/1\">Lisabon</a>.</p>");
        Assert.Contains("[[Lisabon]]", markdown);
    }
}
