using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class WidgetRulesTests
{
    [Fact]
    public void Name_is_required()
    {
        var errors = new List<string>();
        WidgetRules.Name("  ", errors);
        Assert.Contains("Widget name is required.", errors);
    }

    [Fact]
    public void Name_is_trimmed()
    {
        var errors = new List<string>();
        Assert.Equal("Open tasks", WidgetRules.Name("  Open tasks  ", errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Source_cannot_include_script_tags()
    {
        var errors = new List<string>();
        WidgetRules.Source("function render() { return '<script>alert(1)</script>'; }", errors);
        Assert.Contains("Widget code cannot include a script tag.", errors);
    }

    [Fact]
    public void Empty_source_is_rejected()
    {
        var errors = new List<string>();
        WidgetRules.Source("   ", errors);
        Assert.Contains("Widget code is required.", errors);
    }

    [Fact]
    public void Starter_source_is_valid()
    {
        var errors = new List<string>();
        WidgetRules.Source(WidgetRules.StarterSource, errors);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("tasks", "tasks")]
    [InlineData("TODAY", "today")]
    [InlineData("", null)]
    public void Known_slots_can_be_replaced(string slot, string? expected)
    {
        var errors = new List<string>();
        Assert.Equal(expected, WidgetRules.Replaces(slot, errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Unknown_slot_is_rejected()
    {
        var errors = new List<string>();
        Assert.Equal("sidebar", WidgetRules.Replaces("sidebar", errors));
        Assert.Contains("Choose a dashboard widget to replace.", errors);
    }
}
