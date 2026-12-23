using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class ClockifyService(NoteValutDbContext db, RequestGuard validation) : IClockifyService
{
    public async Task<ClockifyStatusDto> GetStatusAsync(string userId, CancellationToken ct = default)
    {
        await CloseOrphanedAsync(userId, ct);
        return await ToStatusAsync(userId, ct);
    }

    public async Task<IReadOnlyList<ClockifyLogDto>> ListLogsAsync(string userId, Guid taskId, CancellationToken ct = default)
    {
        var logs = await db.ClockifyTimeLogs
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.TaskId == taskId)
            .ToListAsync(ct);
        return logs
            .OrderByDescending(item => item.StartedAt)
            .Take(12)
            .Select(item => new ClockifyLogDto(item.Id, item.TaskId, item.StartedAt, item.EndedAt, MinutesOf(item)))
            .ToList();
    }

    public async Task<ClockifyStatusDto> StartAsync(string userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == taskId, ct)
            ?? throw new ValidationException("That task is gone.");

        var running = await RunningAsync(userId, ct);
        if (running?.TaskId == task.Id)
        {
            return await ToStatusAsync(userId, ct);
        }

        if (running is not null)
        {
            Close(running, DateTimeOffset.UtcNow);
        }

        var started = DateTimeOffset.UtcNow;
        db.ClockifyTimeLogs.Add(new ClockifyTimeLog
        {
            UserId = userId,
            TaskId = task.Id,
            ClockifyEntryId = Guid.NewGuid().ToString("N"),
            StartedAt = started,
            Minutes = 0
        });
        await db.SaveChangesAsync(ct);
        return await ToStatusAsync(userId, ct);
    }

    public async Task<ClockifyStatusDto> StopAsync(string userId, CancellationToken ct = default)
    {
        var running = await RunningAsync(userId, ct);
        if (running is not null)
        {
            Close(running, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }

        return await ToStatusAsync(userId, ct);
    }

    public async Task<ClockifyStatusDto> LogAsync(string userId, Guid taskId, int minutes, CancellationToken ct = default)
    {
        validation.Check(new LogClockifyRequest { Minutes = minutes });

        var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == taskId, ct)
            ?? throw new ValidationException("That task is gone.");

        var ended = DateTimeOffset.UtcNow;
        db.ClockifyTimeLogs.Add(new ClockifyTimeLog
        {
            UserId = userId,
            TaskId = task.Id,
            ClockifyEntryId = Guid.NewGuid().ToString("N"),
            StartedAt = ended.AddMinutes(-minutes),
            EndedAt = ended,
            Minutes = minutes
        });
        await db.SaveChangesAsync(ct);
        return await ToStatusAsync(userId, ct);
    }

    private async Task CloseOrphanedAsync(string userId, CancellationToken ct)
    {
        var running = await RunningAsync(userId, ct);
        if (running is null)
        {
            return;
        }

        var alive = await db.Tasks.AnyAsync(task => task.UserId == userId && task.Id == running.TaskId, ct);
        if (!alive)
        {
            Close(running, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<ClockifyStatusDto> ToStatusAsync(string userId, CancellationToken ct)
    {
        var logs = await db.ClockifyTimeLogs.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var running = logs.FirstOrDefault(item => item.EndedAt is null);
        var times = logs
            .GroupBy(item => item.TaskId)
            .Select(group =>
            {
                var live = running?.TaskId == group.Key;
                return new ClockifyTaskTimeDto(group.Key, group.Sum(MinutesOf), live, live ? running?.StartedAt : null);
            })
            .ToList();

        string? runningTitle = null;
        if (running is not null)
        {
            runningTitle = await db.Tasks
                .Where(task => task.UserId == userId && task.Id == running.TaskId)
                .Select(task => task.Title)
                .FirstOrDefaultAsync(ct);
            if (times.All(item => item.TaskId != running.TaskId))
            {
                times.Add(new ClockifyTaskTimeDto(running.TaskId, 0, true, running.StartedAt));
            }
        }

        return new ClockifyStatusDto(
            true,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            running?.TaskId,
            runningTitle,
            running?.StartedAt,
            times);
    }

    private Task<ClockifyTimeLog?> RunningAsync(string userId, CancellationToken ct) =>
        db.ClockifyTimeLogs.FirstOrDefaultAsync(item => item.UserId == userId && item.EndedAt == null, ct);

    private static void Close(ClockifyTimeLog log, DateTimeOffset ended)
    {
        log.EndedAt = ended;
        log.Minutes = Math.Max(1, (int)Math.Round((ended - log.StartedAt).TotalMinutes));
        log.UpdatedAt = ended;
    }

    private static int MinutesOf(ClockifyTimeLog log)
    {
        if (log.EndedAt is { } ended)
        {
            return log.Minutes > 0 ? log.Minutes : Math.Max(1, (int)Math.Round((ended - log.StartedAt).TotalMinutes));
        }

        return Math.Max(0, (int)Math.Floor((DateTimeOffset.UtcNow - log.StartedAt).TotalMinutes));
    }
}
