using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class DiagramRulesTests
{
    [Fact]
    public void Blank_title_becomes_untitled()
    {
        var errors = new List<string>();
        Assert.Equal("Untitled", DiagramRules.Title("  ", errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Overlong_title_is_rejected()
    {
        var errors = new List<string>();
        DiagramRules.Title(new string('D', PlannerRules.TitleMax + 1), errors);
        Assert.Contains($"Diagram title can be at most {PlannerRules.TitleMax} characters.", errors);
    }

    [Fact]
    public void Starter_graph_is_valid()
    {
        var errors = new List<string>();
        var graph = DiagramRules.Graph(null, errors);
        Assert.Empty(errors);
        Assert.Equal(DiagramRules.StarterGraph, graph);
        Assert.Equal((1, 0), DiagramRules.Counts(graph));
        Assert.Equal("1 step · 0 links", DiagramRules.Preview(graph));
    }

    [Fact]
    public void Invalid_json_is_rejected()
    {
        var result = new SaveDiagramRequestValidator().Validate(new SaveDiagramRequest("Flow", "{nope"));
        Assert.Contains("The diagram graph is not valid JSON.", ValidationMessages.From(result));
    }

    [Fact]
    public void Nodes_must_be_a_list()
    {
        var errors = new List<string>();
        DiagramRules.Graph("""{"nodes":{},"edges":[]}""", errors);
        Assert.Contains("Diagram nodes must be a list.", errors);
    }

    [Fact]
    public void Too_many_nodes_are_rejected()
    {
        var nodes = string.Join(",", Enumerable.Range(0, DiagramRules.NodeMax + 1).Select(i => $"{{\"id\":\"n{i}\"}}"));
        var result = new SaveDiagramRequestValidator().Validate(
            new SaveDiagramRequest("Crowded", $"{{\"nodes\":[{nodes}],\"edges\":[]}}"));
        Assert.Contains($"A diagram can have at most {DiagramRules.NodeMax} steps.", ValidationMessages.From(result));
    }

    [Theory]
    [InlineData("flow", 3, 2)]
    [InlineData("branch", 5, 4)]
    [InlineData("other", 1, 0)]
    public void Templates_resolve_to_known_graphs(string template, int nodes, int edges)
    {
        var graph = DiagramRules.GraphFor(template);
        Assert.Equal((nodes, edges), DiagramRules.Counts(graph));
    }
}
