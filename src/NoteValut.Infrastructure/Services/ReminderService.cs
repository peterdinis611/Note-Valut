using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class ReminderService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    IAppEmailSender email,
    ILogger<ReminderService> logger) : IReminderService
{
    public async Task<IReadOnlyList<ReminderNoticeDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.ReminderNotices.AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync(ct);
        return items
            .OrderByDescending(item => item.CreatedAt)
            .Take(30)
            .Select(item => new ReminderNoticeDto(item.Id, item.Kind, item.TargetId, item.Title, item.DueAt, item.CreatedAt, item.ReadAt is not null))
            .ToList();
    }

    public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) =>
        db.ReminderNotices.CountAsync(item => item.UserId == userId && item.ReadAt == null, ct);

    public async Task MarkReadAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await db.ReminderNotices.FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id, ct);
        if (item is null || item.ReadAt is not null)
        {
            return;
        }

        item.ReadAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = item.ReadAt.Value;
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.ReminderNotices.Where(item => item.UserId == userId && item.ReadAt == null).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var item in items)
        {
            item.ReadAt = now;
            item.UpdatedAt = now;
        }

        if (items.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<int> DispatchDueAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var tasks = await db.Tasks
            .Where(task => task.ReminderAt != null && task.ReminderFiredAt == null && task.Status != WorkStatus.Done)
            .ToListAsync(ct);
        var events = await db.Events
            .Where(item => item.ReminderMinutesBefore != null && item.ReminderFiredAt == null)
            .ToListAsync(ct);

        var fired = 0;
        foreach (var task in tasks.Where(task => task.ReminderAt <= now))
        {
            await FireAsync(task.UserId, "task", task.Id, task.Title, task.ReminderAt!.Value, ct);
            task.ReminderFiredAt = now;
            task.UpdatedAt = now;
            fired++;
        }

        foreach (var item in events)
        {
            var due = item.Start.AddMinutes(-(item.ReminderMinutesBefore ?? 0));
            if (due > now)
            {
                continue;
            }

            await FireAsync(item.UserId, "event", item.Id, item.Title, item.Start, ct);
            item.ReminderFiredAt = now;
            item.UpdatedAt = now;
            fired++;
        }

        if (fired > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return fired;
    }

    private async Task FireAsync(string userId, string kind, Guid targetId, string title, DateTimeOffset dueAt, CancellationToken ct)
    {
        db.ReminderNotices.Add(new ReminderNotice
        {
            UserId = userId,
            Kind = kind,
            TargetId = targetId,
            Title = title,
            DueAt = dueAt
        });

        var user = await users.FindByIdAsync(userId);
        if (user is null || !user.ReminderEmail || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var slovak = string.Equals(user.Language, "sk", StringComparison.OrdinalIgnoreCase);
        var subject = slovak ? $"Pripomienka: {title}" : $"Reminder: {title}";
        var when = dueAt.ToLocalTime().ToString("d. M. yyyy HH:mm");
        var lead = slovak
            ? $"{title} má termín {when}."
            : $"{title} is due {when}.";
        var path = kind == "event" ? "/events" : "/tasks";
        try
        {
            await email.SendAsync(new AppEmailMessage(
                user.Email,
                subject,
                $"<p>{System.Net.WebUtility.HtmlEncode(lead)}</p><p><a href=\"{path}\">{(slovak ? "Otvoriť trezor" : "Open the vault")}</a></p>",
                lead), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Reminder email failed for {UserId}", userId);
        }
    }
}
