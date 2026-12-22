using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Web.Api;

public static class PlannerApi
{
    public static IEndpointRouteBuilder MapPlannerApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/tasks", async (ICurrentUser user, ITaskService tasks, int page = 1, int pageSize = 20, WorkStatus? status = null, TaskPriority? priority = null, string? search = null) =>
        {
            var result = await tasks.ListAsync(user.UserId, new TaskQuery
            {
                Page = page,
                PageSize = pageSize,
                Status = status,
                Priority = priority,
                Search = search
            });
            return Results.Ok(result);
        });

        api.MapPost("/tasks", async (ICurrentUser user, ITaskService tasks, CreateTaskRequest request) =>
            Results.Ok(await tasks.CreateAsync(user.UserId, request)));

        api.MapGet("/events", async (ICurrentUser user, IEventService events, DateTimeOffset from, DateTimeOffset to, Guid? tagId = null, bool untagged = false, string? search = null) =>
            Results.Ok(await events.ListRangeAsync(user.UserId, new EventRangeQuery
            {
                From = from,
                To = to,
                TagId = tagId,
                Untagged = untagged,
                Search = search
            })));

        api.MapGet("/tags", async (ICurrentUser user, ITagService tags) =>
            Results.Ok(await tags.ListAsync(user.UserId)));

        api.MapPost("/tags", async (ICurrentUser user, ITagService tags, CreateTagRequest request) =>
            Results.Ok(await tags.CreateAsync(user.UserId, request)));

        api.MapPost("/events", async (ICurrentUser user, IEventService events, CreateEventRequest request) =>
            Results.Ok(await events.CreateAsync(user.UserId, request)));

        api.MapPut("/events/{id:guid}", async (Guid id, ICurrentUser user, IEventService events, UpdateEventRequest request) =>
        {
            var updated = await events.UpdateAsync(user.UserId, id, request);
            return updated is null ? Results.NotFound(new { error = "That event is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/events/{id:guid}", async (Guid id, ICurrentUser user, IEventService events) =>
            await events.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That event is gone." }));

        api.MapGet("/search", async (ICurrentUser user, ISearchService search, string q, int limit = 12, string? lang = null) =>
            Results.Ok(await search.SearchAsync(user.UserId, new SearchQuery { Term = q, Limit = limit, Language = lang })))
            .RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Search);

        api.MapPost("/capture", async (ICurrentUser user, ICaptureService capture, CaptureRequest request) =>
            Results.Ok(await capture.CaptureAsync(user.UserId, request)));

        return app;
    }
}
