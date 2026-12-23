using NoteValut.Application.Common;
using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class TemplateStencilTests
{
    [Fact]
    public void Parse_reads_meeting_preset_blocks()
    {
        var preset = TemplateCatalog.Find("meeting", "sk");
        Assert.NotNull(preset);
        var blocks = TemplateStencil.Parse(preset.Content);
        Assert.Contains(blocks, block => block.Kind == "h2" && block.Text == "Stretnutie");
        Assert.Contains(blocks, block => block.Kind == "todo" && block.Items.Contains("Kto"));
        Assert.Contains(blocks, block => block.Kind == "bullet");
    }

    [Fact]
    public void Serialize_roundtrip_keeps_structure()
    {
        var blocks = new List<TemplateStencilBlock>
        {
            TemplateStencil.Create("h2"),
            TemplateStencil.Create("todo"),
            TemplateStencil.Create("divider"),
            TemplateStencil.Create("table")
        };
        blocks[0].Text = "Plán";
        blocks[1].Items = ["Krok"];
        blocks[1].Done = [false];
        blocks[3].Rows = [["A", "B"], ["1", "2"]];

        var html = TemplateStencil.Serialize(blocks);
        var parsed = TemplateStencil.Parse(html);
        Assert.Equal("h2", parsed[0].Kind);
        Assert.Equal("Plán", parsed[0].Text);
        Assert.Equal("todo", parsed[1].Kind);
        Assert.Equal("Krok", parsed[1].Items[0]);
        Assert.Equal("divider", parsed[2].Kind);
        Assert.Equal("table", parsed[3].Kind);
        Assert.Equal("2", parsed[3].Rows[1][1]);
    }
}
