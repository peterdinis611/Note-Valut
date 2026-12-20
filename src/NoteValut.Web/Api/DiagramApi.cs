using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class DiagramApi
{
    public static IEndpointRouteBuilder MapDiagramApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/diagrams", async (ICurrentUser user, IDiagramService diagrams, string? search = null, int limit = 40) =>
            Results.Ok(await diagrams.ListAsync(user.UserId, new DiagramQuery { Search = search, Limit = limit })));

        api.MapPost("/diagrams", async (ICurrentUser user, IDiagramService diagrams, CreateDiagramRequest request) =>
            Results.Ok(await diagrams.CreateAsync(user.UserId, request)));

        api.MapGet("/diagrams/{id:guid}", async (Guid id, ICurrentUser user, IDiagramService diagrams) =>
        {
            var diagram = await diagrams.GetAsync(user.UserId, id);
            return diagram is null ? Results.NotFound(new { error = "That diagram is gone." }) : Results.Ok(diagram);
        });

        api.MapPut("/diagrams/{id:guid}", async (Guid id, ICurrentUser user, IDiagramService diagrams, SaveDiagramRequest request) =>
        {
            var saved = await diagrams.SaveAsync(user.UserId, id, request);
            return saved is null ? Results.NotFound(new { error = "That diagram is gone." }) : Results.Ok(saved);
        });

        api.MapDelete("/diagrams/{id:guid}", async (Guid id, ICurrentUser user, IDiagramService diagrams) =>
            await diagrams.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That diagram is gone." }));

        return app;
    }
}
