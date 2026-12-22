using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Tests;

public class NoteHtmlTests
{
    [Fact]
    public void Blocks_become_headings_lists_and_tasks()
    {
        var html = NoteHtml.FromBlocks(
        [
            new NoteBlock { Kind = NoteBlockKind.Heading, Text = "Start", SortOrder = 0 },
            new NoteBlock { Kind = NoteBlockKind.Paragraph, Text = "Write <here>", SortOrder = 1 },
            new NoteBlock { Kind = NoteBlockKind.Bullet, Text = "One", SortOrder = 2 },
            new NoteBlock { Kind = NoteBlockKind.Checklist, Text = "Done", IsChecked = true, SortOrder = 3 }
        ]);

        Assert.Contains("<h2>Start</h2>", html);
        Assert.Contains("Write &lt;here&gt;", html);
        Assert.Contains("<ul><li><p>One</p></li></ul>", html);
        Assert.Contains("data-checked=\"true\"", html);
    }

    [Fact]
    public void Preview_strips_markup()
    {
        Assert.Equal("Hello vault", NoteHtml.Preview("<p>Hello <strong>vault</strong></p>"));
        Assert.Equal("Start here · Write with the editor.", NoteHtml.Preview("<h2>Start here</h2><p>Write with the editor.</p>"));
        Assert.Equal("One · Two", NoteHtml.Preview("<ul><li><p>One</p></li><li><p>Two</p></li></ul>"));
        Assert.Equal("Name · Ada", NoteHtml.Preview("<table><tr><th><p>Name</p></th><td><p>Ada</p></td></tr></table>"));
        Assert.Null(NoteHtml.Preview("<p></p>"));
    }

    [Fact]
    public void Content_rejects_overlong_html()
    {
        var result = new SaveNoteRequestValidator().Validate(
            new SaveNoteRequest("Page", null, [], new string('a', PlannerRules.NoteContentMax + 1)));
        Assert.Contains($"A page can be at most {PlannerRules.NoteContentMax} characters.", ValidationMessages.From(result));
    }

    [Fact]
    public void Blank_content_falls_back_to_blocks()
    {
        var html = NoteHtml.Resolve("  ",
        [
            new NoteBlock { Kind = NoteBlockKind.Paragraph, Text = "Keep me", SortOrder = 0 }
        ]);
        Assert.Equal("<p>Keep me</p>", html);
    }

    [Fact]
    public void Preview_uses_fallback_and_clips()
    {
        Assert.Equal("Untitled page", NoteHtml.Preview("<p></p>", "Untitled page"));
        var preview = NoteHtml.Preview("<p>" + new string('a', 20) + "</p>", max: 8);
        Assert.Equal("aaaaaaaa…", preview);
    }

    [Fact]
    public void Empty_blocks_render_an_empty_paragraph()
    {
        Assert.Equal("<p></p>", NoteHtml.FromBlocks([]));
    }
}
