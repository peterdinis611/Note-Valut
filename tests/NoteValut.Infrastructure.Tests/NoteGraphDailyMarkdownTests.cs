using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Tests;

public class NoteGraphDailyMarkdownTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Graph_outgoing_and_unlinked_mentions_follow_wiki_links()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();

        var target = await notes.CreateAsync("user-graph", new CreateNoteRequest("Lisabon", null, null));
        var source = await notes.CreateAsync("user-graph", new CreateNoteRequest("Plan", null, null));
        var mention = await notes.CreateAsync("user-graph", new CreateNoteRequest("Dennik", null, null));
        await notes.SaveAsync("user-graph", source.Id, new SaveNoteRequest("Plan", null, [], "<p>Meet in [[Lisabon]]</p>"));
        await notes.SaveAsync("user-graph", mention.Id, new SaveNoteRequest("Dennik", null, [], "<p>Lisabon without a link</p>"));

        var graph = await notes.GraphAsync("user-graph");
        Assert.Contains(graph.Edges, edge => edge.SourceId == source.Id && edge.TargetId == target.Id);
        Assert.Contains(graph.Nodes, node => node.Id == target.Id && node.Degree >= 1);

        var local = await notes.GraphAsync("user-graph", source.Id, 1);
        Assert.Contains(local.Nodes, node => node.Id == source.Id);
        Assert.Contains(local.Nodes, node => node.Id == target.Id);
        Assert.DoesNotContain(local.Nodes, node => node.Id == mention.Id);

        var outgoing = await notes.OutgoingAsync("user-graph", source.Id);
        Assert.Single(outgoing);
        Assert.Equal(target.Id, outgoing[0].Id);

        var unlinked = await notes.UnlinkedMentionsAsync("user-graph", target.Id);
        Assert.Contains(unlinked, item => item.Id == mention.Id);
        Assert.DoesNotContain(unlinked, item => item.Id == source.Id);

        var preview = await notes.PreviewAsync("user-graph", target.Id);
        Assert.Equal("Lisabon", preview?.Title);

        var extra = await notes.CreateAsync("user-graph", new CreateNoteRequest("Porto", null, null));
        var added = await notes.AddGraphLinkAsync("user-graph", mention.Id, extra.Id);
        Assert.NotNull(added);
        Assert.Contains(added.Edges, edge => edge.SourceId == mention.Id && edge.TargetId == extra.Id);

        var removed = await notes.RemoveGraphLinkAsync("user-graph", mention.Id, extra.Id);
        Assert.NotNull(removed);
        Assert.DoesNotContain(removed.Edges, edge => edge.SourceId == mention.Id && edge.TargetId == extra.Id);
    }

    [Fact]
    public async Task Daily_page_is_created_once_and_restored_from_trash()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var day = new DateOnly(2026, 12, 25);

        var first = await notes.OpenDailyAsync("user-daily", day, "sk");
        var second = await notes.OpenDailyAsync("user-daily", day, "en");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(day, first.DailyOn);
        Assert.Contains("2026", first.Title);

        Assert.True(await notes.DeleteAsync("user-daily", first.Id));
        var restored = await notes.OpenDailyAsync("user-daily", day, "sk");
        Assert.Equal(first.Id, restored.Id);
    }

    [Fact]
    public async Task Markdown_import_rewrites_wiki_links_and_export_round_trips_titles()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();

        var imported = await notes.ImportMarkdownAsync("user-md", [
            ("lisabon.md", "# Lisabon\n\nHarbour notes."),
            ("plan.md", "# Plan\n\nSee [[Lisabon]].")
        ]);
        Assert.Equal(2, imported.Count);
        var plan = imported.Single(note => note.Title == "Plan");
        var lisabon = imported.Single(note => note.Title == "Lisabon");
        Assert.Contains($"/notes/{lisabon.Id}", plan.Content);

        var exported = await notes.ExportMarkdownAsync("user-md", plan.Id);
        Assert.Single(exported);
        Assert.Contains("[[Lisabon]]", exported[0].Markdown);
    }
}
