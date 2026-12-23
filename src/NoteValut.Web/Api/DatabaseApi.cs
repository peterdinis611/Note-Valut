using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class DatabaseApi
{
    public static IEndpointRouteBuilder MapDatabaseApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/databases", async (ICurrentUser user, IDatabaseService databases) =>
            Results.Ok(await databases.ListAsync(user.UserId)));

        api.MapPost("/databases", async (ICurrentUser user, IDatabaseService databases, CreateDatabaseRequest? request) =>
            Results.Ok(await databases.CreateAsync(user.UserId, Require(request))));

        api.MapGet("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases) =>
        {
            var item = await databases.GetAsync(user.UserId, id);
            return item is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(item);
        });

        api.MapPut("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseRequest? request) =>
        {
            var updated = await databases.SaveAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases) =>
            await databases.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That database is gone." }));

        api.MapPost("/databases/{id:guid}/properties", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabasePropertyRequest? request) =>
        {
            var updated = await databases.AddPropertyAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/properties/{propertyId:guid}", async (Guid id, Guid propertyId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.RemovePropertyAsync(user.UserId, id, propertyId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/databases/{id:guid}/rows", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseRowRequest? request) =>
        {
            var updated = await databases.AddRowAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/databases/{id:guid}/rows/{rowId:guid}", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases, SaveDatabaseRowRequest? request) =>
        {
            var updated = await databases.SaveRowAsync(user.UserId, id, rowId, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/rows/{rowId:guid}", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.DeleteRowAsync(user.UserId, id, rowId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapGet("/notes/lookup", async (ICurrentUser user, INoteService notes, string? q = null) =>
            Results.Ok(await notes.LookupAsync(user.UserId, q)));

        api.MapGet("/notes/{id:guid}/backlinks", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.BacklinksAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/revisions", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.ListRevisionsAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/revisions/{revisionId:guid}", async (Guid id, Guid revisionId, ICurrentUser user, INoteService notes) =>
        {
            var revision = await notes.GetRevisionAsync(user.UserId, id, revisionId);
            return revision is null ? Results.NotFound(new { error = "That version is gone." }) : Results.Ok(revision);
        });

        api.MapPost("/notes/{id:guid}/revisions/{revisionId:guid}/restore", async (Guid id, Guid revisionId, ICurrentUser user, INoteService notes) =>
        {
            var restored = await notes.RestoreRevisionAsync(user.UserId, id, revisionId);
            return restored is null ? Results.NotFound(new { error = "That version is gone." }) : Results.Ok(restored);
        });

        api.MapPut("/notes/{id:guid}/appearance", async (Guid id, ICurrentUser user, INoteService notes, SaveNoteAppearanceRequest? request) =>
        {
            var updated = await notes.SetAppearanceAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(updated);
        });

        return app;
    }

    private static T Require<T>(T? request) where T : class =>
        request ?? throw new ValidationException("The request is not valid.");
}
