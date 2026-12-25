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
            .OrderBy(item => item.ReadAt is not null)
            .ThenByDescending(item => item.DueAt)
            .Take(30)
            .Select(item => new ReminderNoticeDto(item.Id, item.Kind, item.TargetId, item.Title, item.DueAt, item.CreatedAt, item.ReadAt is not null))
            .ToList();
    }

    public async Task<IReadOnlyList<UpcomingReminderDto>> UpcomingAsync(string userId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var tasks = await db.Tasks.AsNoTracking()
            .Where(task => task.UserId == userId && task.ReminderAt != null && task.Status != WorkStatus.Done)
            .ToListAsync(ct);
        var events = await db.Events.AsNoTracking()
            .Where(item => item.UserId == userId && item.ReminderMinutesBefore != null)
            .ToListAsync(ct);

        return tasks
            .Where(task => task.ReminderAt > now && IsPending(task.ReminderAt, task.ReminderFiredAt))
            .Select(task => new UpcomingReminderDto("task", task.Id, task.Title, task.ReminderAt!.Value))
            .Concat(events
                .Select(item => (Item: item, DueAt: item.Start.AddMinutes(-(item.ReminderMinutesBefore ?? 0))))
                .Where(item => item.DueAt > now && IsPending(item.DueAt, item.Item.ReminderFiredAt))
                .Select(item => new UpcomingReminderDto("event", item.Item.Id, item.Item.Title, item.DueAt)))
            .OrderBy(item => item.DueAt)
            .Take(12)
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

    public async Task DismissAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await db.ReminderNotices.FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id, ct);
        if (item is null)
        {
            return;
        }

        db.ReminderNotices.Remove(item);
        await db.SaveChangesAsync(ct);
    }

    public async Task DismissReadAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.ReminderNotices.Where(item => item.UserId == userId && item.ReadAt != null).ToListAsync(ct);
        if (items.Count == 0)
        {
            return;
        }

        db.ReminderNotices.RemoveRange(items);
        await db.SaveChangesAsync(ct);
    }

    public async Task SnoozeAsync(string userId, Guid id, int minutes, CancellationToken ct = default)
    {
        if (minutes is not (15 or 60 or 1440))
        {
            throw new NoteValut.Application.Common.ValidationException("Snooze must be 15 minutes, 1 hour, or 1 day.");
        }

        var notice = await db.ReminderNotices.FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id, ct);
        if (notice is null)
        {
            return;
        }

        var until = DateTimeOffset.UtcNow.AddMinutes(minutes);
        if (notice.Kind == "task")
        {
            var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == notice.TargetId, ct);
            if (task is not null && task.Status != WorkStatus.Done)
            {
                task.ReminderAt = until;
                task.ReminderFiredAt = null;
                task.UpdatedAt = until;
                db.Entry(task).Property(item => item.ReminderFiredAt).IsModified = true;
            }
        }
        else if (notice.Kind == "event")
        {
            var item = await db.Events.FirstOrDefaultAsync(row => row.UserId == userId && row.Id == notice.TargetId, ct);
            if (item is not null)
            {
                item.ReminderMinutesBefore = (int)Math.Round((item.Start - until).TotalMinutes);
                item.ReminderFiredAt = null;
                item.UpdatedAt = until;
                db.Entry(item).Property(row => row.ReminderFiredAt).IsModified = true;
            }
        }

        db.ReminderNotices.Remove(notice);
        await db.SaveChangesAsync(ct);
    }

    public Task<int> DispatchDueAsync(CancellationToken ct = default) => DispatchDueCoreAsync(null, ct);

    public Task<int> DispatchDueAsync(string userId, CancellationToken ct = default) => DispatchDueCoreAsync(userId, ct);

    private async Task<int> DispatchDueCoreAsync(string? userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var tasksQuery = db.Tasks.Where(task => task.ReminderAt != null && task.Status != WorkStatus.Done);
        var eventsQuery = db.Events.Where(item => item.ReminderMinutesBefore != null);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            tasksQuery = tasksQuery.Where(task => task.UserId == userId);
            eventsQuery = eventsQuery.Where(item => item.UserId == userId);
        }

        var tasks = await tasksQuery.ToListAsync(ct);
        var events = await eventsQuery.ToListAsync(ct);

        var fired = 0;
        foreach (var task in tasks.Where(task => task.ReminderAt <= now && IsPending(task.ReminderAt, task.ReminderFiredAt)))
        {
            await FireAsync(task.UserId, "task", task.Id, task.Title, task.ReminderAt!.Value, ct);
            task.ReminderFiredAt = now;
            task.UpdatedAt = now;
            fired++;
        }

        foreach (var item in events)
        {
            var due = item.Start.AddMinutes(-(item.ReminderMinutesBefore ?? 0));
            if (due > now || !IsPending(due, item.ReminderFiredAt))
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

    private static bool IsPending(DateTimeOffset? dueAt, DateTimeOffset? firedAt) =>
        firedAt is null || (dueAt is { } due && firedAt < due);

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
