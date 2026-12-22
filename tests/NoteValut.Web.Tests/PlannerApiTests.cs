using System.Net;
using System.Net.Http.Json;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Web.Tests;

public class PlannerApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public PlannerApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Demo_can_list_seeded_tasks()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var page = await client.GetFromJsonAsync<PagedResult<TaskDto>>("/api/tasks?page=1&pageSize=20");
        Assert.NotNull(page);
        Assert.True(page.TotalCount >= 3);
        Assert.Contains(page.Items, task => task.Title == "Review week's notes");
    }

    [Fact]
    public async Task User_can_create_and_search_a_task()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest(
            "Cover the vault", "Write tests", null, TaskPriority.High, null, ["qa"]));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var task = await created.Content.ReadFromJsonAsync<TaskDto>();
        Assert.Equal("Cover the vault", task?.Title);
        Assert.Equal(WorkStatus.Todo, task?.Status);

        var found = await client.GetFromJsonAsync<IReadOnlyList<SearchHitDto>>("/api/search?q=cover&limit=12");
        Assert.Contains(found ?? [], hit => hit.Title == "Cover the vault");
    }

    [Fact]
    public async Task Blank_task_title_is_rejected()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest(
            "  ", null, null, TaskPriority.Medium, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_see_each_others_tasks()
    {
        var (alice, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var (bob, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);

        var created = await alice.PostAsJsonAsync("/api/tasks", new CreateTaskRequest(
            "Alice only", null, null, TaskPriority.Low, null, null));
        created.EnsureSuccessStatusCode();

        var bobPage = await bob.GetFromJsonAsync<PagedResult<TaskDto>>("/api/tasks?search=Alice%20only");
        Assert.DoesNotContain(bobPage?.Items ?? [], task => task.Title == "Alice only");
    }

    [Fact]
    public async Task Event_end_must_follow_start()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var start = DateTimeOffset.UtcNow;
        var created = await client.PostAsJsonAsync("/api/events", new CreateEventRequest(
            "Standup", start, start, null, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
    }

    [Fact]
    public async Task Capture_creates_a_note()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var captured = await client.PostAsJsonAsync("/api/capture", new CaptureRequest(
            "note", "Inbox thought", "Remember this", null, null, null, TaskPriority.Medium));
        Assert.Equal(HttpStatusCode.OK, captured.StatusCode);
    }

    [Fact]
    public async Task Tags_can_be_created_and_listed()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tags", new CreateTagRequest("Travel", "#3dba7a"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var tag = await created.Content.ReadFromJsonAsync<TagDto>();
        Assert.Equal("Travel", tag?.Name);

        var list = await client.GetFromJsonAsync<IReadOnlyList<TagDto>>("/api/tags");
        Assert.Contains(list ?? [], item => item.Name == "Travel");
    }

    [Fact]
    public async Task Diagrams_can_be_created_and_listed()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/diagrams", new CreateDiagramRequest("Launch", "flow"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var diagram = await created.Content.ReadFromJsonAsync<DiagramDto>();
        Assert.Equal("Launch", diagram?.Title);

        var list = await client.GetFromJsonAsync<IReadOnlyList<DiagramListItemDto>>("/api/diagrams");
        Assert.Contains(list ?? [], item => item.Title == "Launch");
    }
}
