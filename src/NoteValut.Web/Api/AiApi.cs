using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class AiApi
{
    public static IEndpointRouteBuilder MapAiApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/ai").RequireAuthorization();

        api.MapGet("/", async (ICurrentUser user, IAiService ai) =>
            Results.Ok(await ai.GetStatusAsync(user.UserId)));

        api.MapPut("/", async (ICurrentUser user, IAiService ai, SaveAiRequest request) =>
            Results.Ok(await ai.SaveAsync(user.UserId, request)));

        api.MapPost("/ask", async (ICurrentUser user, IAiService ai, AiAskRequest request) =>
            Results.Ok(await ai.AskAsync(user.UserId, request)))
            .RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Ai);

        api.MapDelete("/", async (ICurrentUser user, IAiService ai) =>
        {
            await ai.DisconnectAsync(user.UserId);
            return Results.NoContent();
        });

        return app;
    }
}
