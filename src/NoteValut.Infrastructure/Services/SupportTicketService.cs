using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class SupportTicketService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    IPageAccessService access,
    IInboxService inbox,
    RequestGuard validation) : ISupportTicketService
{
    public async Task<IReadOnlyList<SupportTicketListItemDto>> ListMineAsync(string userId, CancellationToken ct = default)
    {
        var tickets = await db.SupportTickets.AsNoTracking()
            .Where(ticket => ticket.UserId == userId)
            .ToListAsync(ct);
        return await MapListAsync(tickets, userId, ct);
    }

    public async Task<IReadOnlyList<SupportTicketListItemDto>> ListQueueAsync(string actorId, CancellationToken ct = default)
    {
        if (!await access.CanManageAccessAsync(actorId, ct))
        {
            throw new InvalidOperationException("Only an admin can open the ticket queue.");
        }

        var tickets = await db.SupportTickets.AsNoTracking().ToListAsync(ct);
        return await MapListAsync(tickets, actorId, ct);
    }

    public async Task<IReadOnlyList<SupportTicketListItemDto>> ListDeskQueueAsync(CancellationToken ct = default)
    {
        var tickets = await db.SupportTickets.AsNoTracking().ToListAsync(ct);
        return await MapListAsync(tickets, null, ct);
    }

    public async Task<SupportTicketDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(id, ct);
        if (ticket is null || !await CanSeeAsync(userId, ticket, ct))
        {
            return null;
        }

        return await MapAsync(ticket, userId, await access.CanManageAccessAsync(userId, ct), ct);
    }

    public async Task<SupportTicketDto?> GetDeskAsync(Guid id, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(id, ct);
        return ticket is null ? null : await MapAsync(ticket, null, true, ct);
    }

    public async Task<SupportTicketDto> CreateAsync(string userId, CreateSupportTicketRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var open = await db.SupportTickets.CountAsync(
            ticket => ticket.UserId == userId && (ticket.Status == "open" || ticket.Status == "progress" || ticket.Status == "waiting"),
            ct);
        if (open >= TicketRules.OpenLimit)
        {
            throw new InvalidOperationException("You already have 30 open tickets.");
        }

        var now = DateTimeOffset.UtcNow;
        var ticket = new SupportTicket
        {
            UserId = userId,
            Number = await NextNumberAsync(ct),
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            Kind = request.Kind,
            Status = "open",
            Place = TicketRules.NormalizePlace(request.Place) ?? "",
            CreatedAt = now,
            UpdatedAt = now
        };
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync(ct);

        var stamp = Stamp(ticket);
        foreach (var adminId in await StaffIdsAsync(ct))
        {
            if (adminId == userId)
            {
                continue;
            }

            await inbox.NotifyTicketAsync(adminId, stamp, ticket.Title, $"/tickets/{ticket.Id}", ct);
        }

        return (await GetAsync(userId, ticket.Id, ct))!;
    }

    public async Task<SupportTicketDto?> ReplyAsync(string userId, Guid id, ReplySupportTicketRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var ticket = await LoadAsync(id, ct);
        if (ticket is null || !await CanSeeAsync(userId, ticket, ct))
        {
            return null;
        }

        if (ticket.Status == "closed")
        {
            throw new InvalidOperationException("This ticket is closed.");
        }

        var staff = await access.CanManageAccessAsync(userId, ct);
        var author = await NameOfAsync(userId);
        AddReply(ticket, userId, author, request.Body.Trim(), staff && ticket.UserId != userId);
        if (staff && ticket.UserId != userId && ticket.Status == "open")
        {
            ticket.Status = "progress";
        }
        else if (!staff && ticket.Status is "waiting" or "resolved")
        {
            ticket.Status = "open";
        }

        await db.SaveChangesAsync(ct);
        await NotifyReplyAsync(ticket, userId, staff, ct);
        return await GetAsync(userId, ticket.Id, ct);
    }

    public async Task<SupportTicketDto?> ReplyDeskAsync(
        string operatorId,
        string operatorName,
        Guid id,
        ReplySupportTicketRequest request,
        CancellationToken ct = default)
    {
        validation.Check(request);
        var ticket = await LoadAsync(id, ct);
        if (ticket is null)
        {
            return null;
        }

        if (ticket.Status == "closed")
        {
            throw new InvalidOperationException("This ticket is closed.");
        }

        var name = string.IsNullOrWhiteSpace(operatorName) ? "Desk" : operatorName.Trim();
        AddReply(ticket, "desk:" + operatorId, name, request.Body.Trim(), staff: true);
        if (ticket.Status == "open")
        {
            ticket.Status = "progress";
        }

        await db.SaveChangesAsync(ct);
        await inbox.NotifyTicketAsync(ticket.UserId, Stamp(ticket), request.Body.Trim(), $"/tickets/{ticket.Id}", ct);
        return await GetDeskAsync(ticket.Id, ct);
    }

    public async Task<SupportTicketDto?> SetStatusAsync(
        string userId,
        Guid id,
        SetSupportTicketStatusRequest request,
        CancellationToken ct = default)
    {
        validation.Check(request);
        var ticket = await db.SupportTickets.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null || !await CanSeeAsync(userId, ticket, ct))
        {
            return null;
        }

        var staff = await access.CanManageAccessAsync(userId, ct);
        if (!staff)
        {
            if (ticket.UserId != userId || request.Status is not ("closed" or "open"))
            {
                throw new InvalidOperationException("Only an admin can change this ticket status.");
            }
        }

        ticket.Status = request.Status;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        if (ticket.UserId != userId)
        {
            await inbox.NotifyTicketAsync(ticket.UserId, Stamp(ticket), request.Status, $"/tickets/{ticket.Id}", ct);
        }

        return await GetAsync(userId, ticket.Id, ct);
    }

    public async Task<SupportTicketDto?> SetDeskStatusAsync(Guid id, SetSupportTicketStatusRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var ticket = await db.SupportTickets.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null)
        {
            return null;
        }

        ticket.Status = request.Status;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await inbox.NotifyTicketAsync(ticket.UserId, Stamp(ticket), request.Status, $"/tickets/{ticket.Id}", ct);
        return await GetDeskAsync(ticket.Id, ct);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var ticket = await db.SupportTickets.Include(item => item.Replies).FirstOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null)
        {
            return false;
        }

        var staff = await access.CanManageAccessAsync(userId, ct);
        if (!staff && ticket.UserId != userId)
        {
            return false;
        }

        db.SupportTicketReplies.RemoveRange(ticket.Replies);
        db.SupportTickets.Remove(ticket);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteDeskAsync(Guid id, CancellationToken ct = default)
    {
        var ticket = await db.SupportTickets.Include(item => item.Replies).FirstOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null)
        {
            return false;
        }

        db.SupportTicketReplies.RemoveRange(ticket.Replies);
        db.SupportTickets.Remove(ticket);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> OpenCountAsync(CancellationToken ct = default)
    {
        var statuses = await db.SupportTickets.AsNoTracking().Select(ticket => ticket.Status).ToListAsync(ct);
        return statuses.Count(TicketRules.IsOpen);
    }

    private async Task<SupportTicket?> LoadAsync(Guid id, CancellationToken ct) =>
        await db.SupportTickets.Include(ticket => ticket.Replies).FirstOrDefaultAsync(ticket => ticket.Id == id, ct);

    private async Task<bool> CanSeeAsync(string userId, SupportTicket ticket, CancellationToken ct) =>
        ticket.UserId == userId || await access.CanManageAccessAsync(userId, ct);

    private async Task<int> NextNumberAsync(CancellationToken ct)
    {
        var last = await db.SupportTickets.Select(ticket => (int?)ticket.Number).MaxAsync(ct);
        return (last ?? 0) + 1;
    }

    private void AddReply(SupportTicket ticket, string authorId, string authorName, string body, bool staff)
    {
        var now = DateTimeOffset.UtcNow;
        var reply = new SupportTicketReply
        {
            TicketId = ticket.Id,
            UserId = authorId,
            AuthorName = authorName,
            Body = body,
            Staff = staff,
            CreatedAt = now,
            UpdatedAt = now
        };
        ticket.Replies.Add(reply);
        db.SupportTicketReplies.Add(reply);
        ticket.UpdatedAt = now;
    }

    private async Task NotifyReplyAsync(SupportTicket ticket, string actorId, bool staff, CancellationToken ct)
    {
        var href = $"/tickets/{ticket.Id}";
        if (staff && ticket.UserId != actorId)
        {
            var last = ticket.Replies.OrderByDescending(reply => reply.CreatedAt).First();
            await inbox.NotifyTicketAsync(ticket.UserId, Stamp(ticket), last.Body, href, ct);
            return;
        }

        foreach (var adminId in await StaffIdsAsync(ct))
        {
            if (adminId == actorId)
            {
                continue;
            }

            await inbox.NotifyTicketAsync(adminId, Stamp(ticket), ticket.Title, href, ct);
        }
    }

    private async Task<IReadOnlyList<string>> StaffIdsAsync(CancellationToken ct)
    {
        var people = await users.Users.AsNoTracking().Select(user => user.Id).ToListAsync(ct);
        var staff = new List<string>();
        foreach (var id in people)
        {
            if (await access.CanManageAccessAsync(id, ct))
            {
                staff.Add(id);
            }
        }

        return staff;
    }

    private async Task<IReadOnlyList<SupportTicketListItemDto>> MapListAsync(
        List<SupportTicket> tickets,
        string? viewerId,
        CancellationToken ct)
    {
        var ids = tickets.Select(ticket => ticket.Id).ToList();
        var counts = await db.SupportTicketReplies.AsNoTracking()
            .Where(reply => ids.Contains(reply.TicketId))
            .GroupBy(reply => reply.TicketId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        var countMap = counts.ToDictionary(item => item.Key, item => item.Count);
        var names = await NamesAsync(tickets.Select(ticket => ticket.UserId), ct);

        return tickets
            .OrderByDescending(ticket => TicketRules.IsOpen(ticket.Status))
            .ThenByDescending(ticket => ticket.UpdatedAt)
            .Select(ticket => new SupportTicketListItemDto(
                ticket.Id,
                ticket.Number,
                ticket.Title,
                ticket.Kind,
                ticket.Status,
                ticket.Place,
                names.GetValueOrDefault(ticket.UserId, ticket.UserId),
                ticket.CreatedAt,
                ticket.UpdatedAt,
                countMap.GetValueOrDefault(ticket.Id),
                viewerId is not null && ticket.UserId == viewerId))
            .ToList();
    }

    private async Task<SupportTicketDto> MapAsync(SupportTicket ticket, string? viewerId, bool canManage, CancellationToken ct)
    {
        var replies = ticket.Replies
            .OrderBy(reply => reply.CreatedAt)
            .Select(reply => new SupportTicketReplyDto(reply.Id, reply.AuthorName, reply.Body, reply.Staff, reply.CreatedAt))
            .ToList();
        return new SupportTicketDto(
            ticket.Id,
            ticket.Number,
            ticket.Title,
            ticket.Body,
            ticket.Kind,
            ticket.Status,
            ticket.Place,
            await NameOfAsync(ticket.UserId),
            ticket.CreatedAt,
            ticket.UpdatedAt,
            viewerId is not null && ticket.UserId == viewerId,
            canManage,
            replies);
    }

    private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        var people = await users.Users.AsNoTracking()
            .Where(user => wanted.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName, user.Email })
            .ToListAsync(ct);
        return people.ToDictionary(
            user => user.Id,
            user => string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName);
    }

    private async Task<string> NameOfAsync(string userId)
    {
        if (userId.StartsWith("desk:", StringComparison.Ordinal))
        {
            return "Desk";
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return userId;
        }

        return string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName;
    }

    private static string Stamp(SupportTicket ticket) => $"NV-{ticket.Number:000}";
}
