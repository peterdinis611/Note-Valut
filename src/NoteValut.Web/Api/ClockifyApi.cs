using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class ClockifyApi
{
    public static IEndpointRouteBuilder MapClockifyApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/clockify").RequireAuthorization();

        api.MapGet("/", async (ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.GetStatusAsync(user.UserId)));

        api.MapPut("/", async (ICurrentUser user, IClockifyService clockify, ConnectClockifyRequest request) =>
            Results.Ok(await clockify.ConnectAsync(user.UserId, request)));

        api.MapPut("/target", async (ICurrentUser user, IClockifyService clockify, SaveClockifyTargetRequest request) =>
            Results.Ok(await clockify.SaveTargetAsync(user.UserId, request)));

        api.MapGet("/workspaces", async (ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.ListWorkspacesAsync(user.UserId)));

        api.MapGet("/projects", async (ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.ListProjectsAsync(user.UserId)));

        api.MapGet("/tasks/{id:guid}/logs", async (Guid id, ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.ListLogsAsync(user.UserId, id)));

        api.MapPost("/tasks/{id:guid}/start", async (Guid id, ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.StartAsync(user.UserId, id)));

        api.MapPost("/stop", async (ICurrentUser user, IClockifyService clockify) =>
            Results.Ok(await clockify.StopAsync(user.UserId)));

        api.MapPost("/tasks/{id:guid}/log", async (Guid id, ICurrentUser user, IClockifyService clockify, LogClockifyRequest? request) =>
        {
            if (request is null)
            {
                throw new ValidationException("The request is not valid.");
            }

            return Results.Ok(await clockify.LogAsync(user.UserId, id, request.Minutes));
        });

        api.MapDelete("/", async (ICurrentUser user, IClockifyService clockify) =>
        {
            await clockify.DisconnectAsync(user.UserId);
            return Results.NoContent();
        });

        return app;
    }
}
