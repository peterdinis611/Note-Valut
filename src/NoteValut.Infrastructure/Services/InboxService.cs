using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Email;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class InboxService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    IAppEmailSender email,
    IOptions<EmailOptions> mail) : IInboxService
{
    public async Task<IReadOnlyList<InboxItemDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.InboxItems.AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync(ct);
        var notices = items
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new InboxItemDto(item.Id, item.Kind, item.Title, item.Body, item.Href, item.CreatedAt, item.ReadAt))
            .ToList();

        var user = await users.FindByIdAsync(userId);
        if (user?.Email is not null)
        {
            var invites = await db.AccountInvites.AsNoTracking()
                .Where(invite => invite.Email == user.Email && invite.AcceptedAt == null)
                .ToListAsync(ct);
            foreach (var invite in invites.OrderByDescending(item => item.CreatedAt))
            {
                notices.Insert(0, new InboxItemDto(
                    invite.Id,
                    "invite",
                    "Invite",
                    invite.Role,
                    "/register?invite=" + Uri.EscapeDataString(invite.Token),
                    invite.CreatedAt,
                    invite.ExpiresAt < DateTimeOffset.UtcNow ? invite.ExpiresAt : null));
            }
        }

        return notices;
    }

    public async Task<int> UnreadCountAsync(string userId, CancellationToken ct = default)
    {
        var unread = await db.InboxItems.CountAsync(item => item.UserId == userId && item.ReadAt == null, ct);
        var user = await users.FindByIdAsync(userId);
        if (user?.Email is null)
        {
            return unread;
        }

        var invites = await db.AccountInvites.AsNoTracking()
            .Where(invite => invite.Email == user.Email && invite.AcceptedAt == null)
            .ToListAsync(ct);
        return unread + invites.Count(invite => invite.ExpiresAt >= DateTimeOffset.UtcNow);
    }

    public async Task MarkReadAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await db.InboxItems.FirstOrDefaultAsync(notice => notice.UserId == userId && notice.Id == id, ct);
        if (item is null)
        {
            return;
        }

        item.ReadAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = item.ReadAt.Value;
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.InboxItems.Where(item => item.UserId == userId && item.ReadAt == null).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var item in items)
        {
            item.ReadAt = now;
            item.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task NotifyMentionsAsync(
        string actorId,
        string ownerId,
        string kind,
        Guid itemId,
        string title,
        string href,
        string text,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.Contains('@'))
        {
            return;
        }

        var people = await MentionableAsync(ownerId, kind, itemId, ct);
        foreach (var person in people)
        {
            if (person.Id == actorId)
            {
                continue;
            }

            if (!Mentions(text, person.Name))
            {
                continue;
            }

            await AddAsync(person.Id, "mention", title, text, href, ct);
        }
    }

    public async Task NotifyCommentAsync(string actorId, string ownerId, string title, string href, string body, CancellationToken ct = default)
    {
        if (actorId == ownerId)
        {
            return;
        }

        await AddAsync(ownerId, "comment", title, body, href, ct);
    }

    public Task NotifyTicketAsync(string userId, string title, string body, string href, CancellationToken ct = default) =>
        AddAsync(userId, "ticket", title, body, href, ct);

    private async Task AddAsync(string userId, string kind, string title, string body, string href, CancellationToken ct)
    {
        db.InboxItems.Add(new InboxItem
        {
            UserId = userId,
            Kind = kind,
            Title = title.Length <= 200 ? title : title[..200],
            Body = body.Length <= 280 ? body : body[..280],
            Href = href
        });
        await db.SaveChangesAsync(ct);
        await MailAsync(userId, title, body, href, ct);
    }

    private async Task MailAsync(string userId, string title, string body, string href, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || !user.InboxEmail || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var root = (mail.Value.PublicBaseUrl ?? "").Trim().TrimEnd('/');
        var link = string.IsNullOrWhiteSpace(root) ? href : root + href;
        var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email : user.DisplayName;
        await email.SendAsync(new AppEmailMessage(
            user.Email,
            "Note-Valut: " + title,
            $"<p>{System.Net.WebUtility.HtmlEncode(name)},</p><p>{System.Net.WebUtility.HtmlEncode(body)}</p><p><a href=\"{System.Net.WebUtility.HtmlEncode(link)}\">{System.Net.WebUtility.HtmlEncode(title)}</a></p>",
            $"{name},\n\n{body}\n\n{link}"), ct);
    }

    private async Task<List<DatabasePersonDto>> MentionableAsync(string ownerId, string kind, Guid itemId, CancellationToken ct)
    {
        var people = new List<DatabasePersonDto>();
        var owner = await users.FindByIdAsync(ownerId);
        if (owner is not null)
        {
            people.Add(new DatabasePersonDto(owner.Id, NameOf(owner)));
        }

        var roles = await db.ContentShares.AsNoTracking()
            .Where(share => share.Kind == kind && share.ItemId == itemId && share.OwnerId == ownerId)
            .Select(share => share.Role)
            .Distinct()
            .ToListAsync(ct);
        foreach (var user in users.Users)
        {
            if (user.Id == ownerId)
            {
                continue;
            }

            var assigned = await users.GetRolesAsync(user);
            if (assigned.Any(role => roles.Contains(role)))
            {
                people.Add(new DatabasePersonDto(user.Id, NameOf(user)));
            }
        }

        return people;
    }

    private static bool Mentions(string text, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return text.Contains("@" + name, StringComparison.OrdinalIgnoreCase)
            || text.Contains("@" + name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
    }

    private static string NameOf(ApplicationUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName;
}
