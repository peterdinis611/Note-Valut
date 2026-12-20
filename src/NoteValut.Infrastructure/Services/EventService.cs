using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class EventService(NoteValutDbContext db) : IEventService
{
    public async Task<IReadOnlyList<EventDto>> ListRangeAsync(string userId, EventRangeQuery query, CancellationToken ct = default)
    {
        var errors = new List<string>();
        PlannerRules.ValidateEventRange(query.From, query.To, errors);
        PlannerRules.Ensure(errors);

        // SQLite cannot translate DateTimeOffset comparisons; filter in memory for a personal vault.
        var items = await db.Events
            .AsNoTracking()
            .Where(e => e.UserId == userId)
            .ToListAsync(ct);
        return items
            .Where(e => e.Start < query.To && e.End > query.From)
            .OrderBy(e => e.Start)
            .Select(Map)
            .ToList();
    }

    public async Task<EventDto> CreateAsync(string userId, CreateEventRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.RequireTitle(request.Title, "Title", errors);
        var description = PlannerRules.OptionalDescription(request.Description, errors);
        PlannerRules.ValidateEventTimes(request.Start, request.End, errors);
        PlannerRules.Ensure(errors);

        if (request.TaskId is { } taskId &&
            !await db.Tasks.AnyAsync(t => t.UserId == userId && t.Id == taskId, ct))
        {
            throw new ValidationException("That task does not exist.");
        }

        if (request.NoteId is { } noteId &&
            !await db.Notes.AnyAsync(n => n.UserId == userId && n.Id == noteId, ct))
        {
            throw new ValidationException("That page does not exist.");
        }

        var entity = new CalendarEvent
        {
            UserId = userId,
            Title = title,
            Start = request.Start,
            End = request.End,
            Description = description,
            TaskId = request.TaskId,
            NoteId = request.NoteId
        };
        db.Events.Add(entity);
        await db.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task<EventDto?> UpdateAsync(string userId, Guid id, UpdateEventRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.RequireTitle(request.Title, "Title", errors);
        var description = PlannerRules.OptionalDescription(request.Description, errors);
        PlannerRules.ValidateEventTimes(request.Start, request.End, errors);
        PlannerRules.Ensure(errors);

        var entity = await db.Events.FirstOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        if (entity is null)
        {
            return null;
        }

        entity.Title = title;
        entity.Start = request.Start;
        entity.End = request.End;
        entity.Description = description;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.Events.FirstOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        if (entity is null)
        {
            return false;
        }

        db.Events.Remove(entity);
        await db.SaveChangesAsync(ct);
        return true;
    }

    internal static EventDto Map(CalendarEvent e) =>
        new(e.Id, e.Title, e.Start, e.End, e.Description, e.TaskId, e.NoteId);
}
