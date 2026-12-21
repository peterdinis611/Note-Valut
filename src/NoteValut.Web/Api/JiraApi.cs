using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class JiraApi
{
    public static IEndpointRouteBuilder MapJiraApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/jira").RequireAuthorization();

        api.MapGet("/", async (ICurrentUser user, IJiraService jira) =>
            Results.Ok(await jira.GetStatusAsync(user.UserId)));

        api.MapPut("/", async (ICurrentUser user, IJiraService jira, ConnectJiraRequest request) =>
            Results.Ok(await jira.ConnectAsync(user.UserId, request)));

        api.MapGet("/issues", async (ICurrentUser user, IJiraService jira) =>
            Results.Ok(await jira.ListIssuesAsync(user.UserId)));

        api.MapPost("/sync", async (ICurrentUser user, IJiraService jira) =>
            Results.Ok(await jira.SyncAsync(user.UserId)));

        api.MapPost("/issues/{key}/import", async (ICurrentUser user, IJiraService jira, string key) =>
            Results.Ok(await jira.ImportAsync(user.UserId, key)));

        api.MapDelete("/", async (ICurrentUser user, IJiraService jira) =>
        {
            await jira.DisconnectAsync(user.UserId);
            return Results.NoContent();
        });

        return app;
    }
}
