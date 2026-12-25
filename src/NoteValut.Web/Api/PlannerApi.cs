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

        api.MapPost("/tasks", async (ICurrentUser user, ITaskService tasks, CreateTaskRequest? request) =>
            Results.Ok(await tasks.CreateAsync(user.UserId, Require(request))));

        api.MapPut("/tasks/{id:guid}", async (Guid id, ICurrentUser user, ITaskService tasks, UpdateTaskRequest? request) =>
        {
            var updated = await tasks.UpdateAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That task is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/tasks/{id:guid}", async (Guid id, ICurrentUser user, ITaskService tasks) =>
            await tasks.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That task is gone." }));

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

        api.MapPost("/tags", async (ICurrentUser user, ITagService tags, CreateTagRequest? request) =>
            Results.Ok(await tags.CreateAsync(user.UserId, Require(request))));

        api.MapPost("/events", async (ICurrentUser user, IEventService events, CreateEventRequest? request) =>
            Results.Ok(await events.CreateAsync(user.UserId, Require(request))));

        api.MapPut("/events/{id:guid}", async (Guid id, ICurrentUser user, IEventService events, UpdateEventRequest? request) =>
        {
            var updated = await events.UpdateAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That event is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/events/{id:guid}", async (Guid id, ICurrentUser user, IEventService events) =>
            await events.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That event is gone." }));

        api.MapGet("/search", async (ICurrentUser user, ISearchService search, string q, int limit = 12, string? lang = null) =>
            Results.Ok(await search.SearchAsync(user.UserId, new SearchQuery { Term = q, Limit = limit, Language = lang })))
            .RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Search);

        api.MapPost("/capture", async (ICurrentUser user, ICaptureService capture, CaptureRequest? request) =>
            Results.Ok(await capture.CaptureAsync(user.UserId, Require(request))));

        api.MapGet("/trash", async (ICurrentUser user, ITrashService trash) =>
            Results.Ok(await trash.ListAsync(user.UserId)));

        api.MapPost("/trash/{kind}/{id:guid}/restore", async (string kind, Guid id, ICurrentUser user, ITrashService trash) =>
            await trash.RestoreAsync(user.UserId, kind, id) ? Results.NoContent() : Results.NotFound(new { error = "That item is gone." }));

        api.MapDelete("/trash/{kind}/{id:guid}", async (string kind, Guid id, ICurrentUser user, ITrashService trash) =>
            await trash.PurgeAsync(user.UserId, kind, id) ? Results.NoContent() : Results.NotFound(new { error = "That item is gone." }));

        api.MapDelete("/trash", async (ICurrentUser user, ITrashService trash) =>
            Results.Ok(new { removed = await trash.EmptyAsync(user.UserId) }));

        api.MapGet("/reminders", async (ICurrentUser user, IReminderService reminders) =>
            Results.Ok(await reminders.ListAsync(user.UserId)));

        api.MapGet("/reminders/upcoming", async (ICurrentUser user, IReminderService reminders) =>
            Results.Ok(await reminders.UpcomingAsync(user.UserId)));

        api.MapPost("/reminders/dispatch", async (ICurrentUser user, IReminderService reminders) =>
            Results.Ok(new { fired = await reminders.DispatchDueAsync(user.UserId) }));

        api.MapPost("/reminders/read-all", async (ICurrentUser user, IReminderService reminders) =>
        {
            await reminders.MarkAllReadAsync(user.UserId);
            return Results.NoContent();
        });

        api.MapDelete("/reminders/read", async (ICurrentUser user, IReminderService reminders) =>
        {
            await reminders.DismissReadAsync(user.UserId);
            return Results.NoContent();
        });

        api.MapPost("/reminders/{id:guid}/read", async (Guid id, ICurrentUser user, IReminderService reminders) =>
        {
            await reminders.MarkReadAsync(user.UserId, id);
            return Results.NoContent();
        });

        api.MapPost("/reminders/{id:guid}/dismiss", async (Guid id, ICurrentUser user, IReminderService reminders) =>
        {
            await reminders.DismissAsync(user.UserId, id);
            return Results.NoContent();
        });

        api.MapPost("/reminders/{id:guid}/snooze", async (Guid id, SnoozeReminderRequest? request, ICurrentUser user, IReminderService reminders) =>
        {
            await reminders.SnoozeAsync(user.UserId, id, Require(request).Minutes);
            return Results.NoContent();
        });

        api.MapPost("/notes/{id:guid}/pin", async (Guid id, ICurrentUser user, INoteService notes, bool pinned = true) =>
        {
            var updated = await notes.SetPinnedAsync(user.UserId, id, pinned);
            return updated is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(updated);
        });

        return app;
    }

    private static T Require<T>(T? request) where T : class =>
        request ?? throw new ValidationException("The request is not valid.");
}
