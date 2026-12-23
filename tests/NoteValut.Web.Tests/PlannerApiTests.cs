using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
        var payload = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Title is required.", payload.GetProperty("error").GetString());
        Assert.Contains("Title is required.", payload.GetProperty("errors").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public async Task Empty_task_body_is_rejected()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var created = await client.PostAsync("/api/tasks", new StringContent("null", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        var payload = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("The request is not valid.", payload.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Invalid_task_page_is_rejected()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var page = await client.GetAsync("/api/tasks?page=0&pageSize=20");
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        var payload = await page.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Page must be between 1 and 10000.", payload.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Blank_task_update_is_rejected()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest(
            "Keep this title", null, null, TaskPriority.Medium, null, null));
        created.EnsureSuccessStatusCode();
        var task = await created.Content.ReadFromJsonAsync<TaskDto>();
        Assert.NotNull(task);

        var updated = await client.PutAsJsonAsync($"/api/tasks/{task.Id}", new UpdateTaskRequest(
            "  ", null, null, TaskPriority.Medium, null));
        Assert.Equal(HttpStatusCode.BadRequest, updated.StatusCode);
        var payload = await updated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Title is required.", payload.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Search_limit_above_forty_is_rejected()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var found = await client.GetAsync("/api/search?q=week&limit=41");
        Assert.Equal(HttpStatusCode.BadRequest, found.StatusCode);
        var payload = await found.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Search can return at most 40 hits.", payload.GetProperty("error").GetString());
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
        var payload = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Event end must be after start.", payload.GetProperty("error").GetString());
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

    [Fact]
    public async Task Trips_can_be_created_listed_and_found_in_search()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/trips", new CreateTripRequest(
            "Harbour weekend",
            "Porto",
            new DateOnly(2026, 12, 24),
            new DateOnly(2026, 12, 26),
            "Ribeira"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var trip = await created.Content.ReadFromJsonAsync<TripDto>();
        Assert.Equal("Porto", trip?.Destination);

        var list = await client.GetFromJsonAsync<IReadOnlyList<TripListItemDto>>("/api/trips");
        Assert.Contains(list ?? [], item => item.Title == "Harbour weekend");

        var hits = await client.GetFromJsonAsync<IReadOnlyList<SearchHitDto>>("/api/search?q=Porto");
        Assert.Contains(hits ?? [], hit => hit.Kind == "trip" && hit.Title == "Harbour weekend");
    }

    [Fact]
    public async Task Trip_end_must_follow_start()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/trips", new CreateTripRequest(
            "Backwards",
            "Nitra",
            new DateOnly(2026, 12, 26),
            new DateOnly(2026, 12, 24),
            null));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        var payload = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("The trip cannot end before it starts.", payload.GetProperty("error").GetString());
    }
}
