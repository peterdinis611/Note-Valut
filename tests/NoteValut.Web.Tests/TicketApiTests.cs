using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Tests;

public class TicketApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public TicketApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task User_can_open_and_follow_a_ticket()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tickets", new CreateSupportTicketRequest(
            "Notes will not save",
            "The save button stays disabled after I type.",
            "broken",
            "/notes"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var ticket = await created.Content.ReadFromJsonAsync<SupportTicketDto>();
        Assert.NotNull(ticket);
        Assert.Equal("open", ticket.Status);
        Assert.True(ticket.Number >= 1);

        var reply = await client.PostAsJsonAsync($"/api/tickets/{ticket.Id}/replies", new ReplySupportTicketRequest("It still fails after reload."));
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);

        var mine = await client.GetFromJsonAsync<IReadOnlyList<SupportTicketListItemDto>>("/api/tickets");
        Assert.Contains(mine ?? [], item => item.Id == ticket.Id && item.ReplyCount == 1);

        var closed = await client.PutAsJsonAsync($"/api/tickets/{ticket.Id}/status", new SetSupportTicketStatusRequest("closed"));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var deleted = await client.DeleteAsync($"/api/tickets/{ticket.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Ticket_stays_private_until_an_admin_opens_the_queue()
    {
        var (owner, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await owner.PostAsJsonAsync("/api/tickets", new CreateSupportTicketRequest(
            "Calendar is blank",
            "The month view shows no days after refresh.",
            "bug",
            "/calendar"));
        var ticket = await created.Content.ReadFromJsonAsync<SupportTicketDto>();
        Assert.NotNull(ticket);

        var (other, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var hidden = await other.GetAsync($"/api/tickets/{ticket.Id}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        var queue = await other.GetAsync("/api/tickets/queue");
        Assert.Equal(HttpStatusCode.BadRequest, queue.StatusCode);

        var admin = await TestAccounts.DemoAsync(_factory);
        var seen = await admin.GetFromJsonAsync<SupportTicketDto>($"/api/tickets/{ticket.Id}");
        Assert.Equal(ticket.Id, seen?.Id);
        var desk = await admin.GetFromJsonAsync<IReadOnlyList<SupportTicketListItemDto>>("/api/tickets/queue");
        Assert.Contains(desk ?? [], item => item.Id == ticket.Id);

        var progress = await admin.PutAsJsonAsync($"/api/tickets/{ticket.Id}/status", new SetSupportTicketStatusRequest("progress"));
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);
        var answered = await admin.PostAsJsonAsync($"/api/tickets/{ticket.Id}/replies", new ReplySupportTicketRequest("Looking at the calendar load now."));
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);

        await owner.DeleteAsync($"/api/tickets/{ticket.Id}");
    }

    [Fact]
    public async Task Ticket_needs_a_real_description()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/tickets", new CreateSupportTicketRequest("Hi", "no", "broken"));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        var payload = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(payload.GetProperty("error").GetString()));
    }
}
