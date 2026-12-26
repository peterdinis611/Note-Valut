using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class TicketApi
{
    public static IEndpointRouteBuilder MapTicketApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/tickets", async (ICurrentUser user, ISupportTicketService tickets) =>
            Results.Ok(await tickets.ListMineAsync(user.UserId)));

        api.MapGet("/tickets/queue", async (ICurrentUser user, ISupportTicketService tickets) =>
            Results.Ok(await tickets.ListQueueAsync(user.UserId)));

        api.MapPost("/tickets", async (ICurrentUser user, ISupportTicketService tickets, CreateSupportTicketRequest request) =>
            Results.Ok(await tickets.CreateAsync(user.UserId, request)));

        api.MapGet("/tickets/{id:guid}", async (Guid id, ICurrentUser user, ISupportTicketService tickets) =>
        {
            var ticket = await tickets.GetAsync(user.UserId, id);
            return ticket is null ? Results.NotFound(new { error = "That ticket is gone." }) : Results.Ok(ticket);
        });

        api.MapPost("/tickets/{id:guid}/replies", async (Guid id, ICurrentUser user, ISupportTicketService tickets, ReplySupportTicketRequest request) =>
        {
            var ticket = await tickets.ReplyAsync(user.UserId, id, request);
            return ticket is null ? Results.NotFound(new { error = "That ticket is gone." }) : Results.Ok(ticket);
        });

        api.MapPut("/tickets/{id:guid}/status", async (Guid id, ICurrentUser user, ISupportTicketService tickets, SetSupportTicketStatusRequest request) =>
        {
            var ticket = await tickets.SetStatusAsync(user.UserId, id, request);
            return ticket is null ? Results.NotFound(new { error = "That ticket is gone." }) : Results.Ok(ticket);
        });

        api.MapDelete("/tickets/{id:guid}", async (Guid id, ICurrentUser user, ISupportTicketService tickets) =>
            await tickets.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That ticket is gone." }));

        return app;
    }
}
