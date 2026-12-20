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
        var search = PlannerRules.NormalizeSearch(query.Search, errors);
        PlannerRules.Ensure(errors);

        // SQLite cannot translate DateTimeOffset comparisons; filter in memory for a personal vault.
        var items = await db.Events
            .AsNoTracking()
            .Include(e => e.EventTags)
            .ThenInclude(link => link.Tag)
            .Where(e => e.UserId == userId)
            .ToListAsync(ct);

        return items
            .Where(e => e.Start < query.To && e.End > query.From)
            .Where(e => query.TagId is not { } tagId || e.EventTags.Any(link => link.TagId == tagId))
            .Where(e => !query.Untagged || e.EventTags.Count == 0)
            .Where(e => search is null
                || e.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (e.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                || e.EventTags.Any(link => link.Tag?.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(e => e.Start)
            .Select(Map)
            .ToList();
    }

    public async Task<EventDto> CreateAsync(string userId, CreateEventRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.RequireTitle(request.Title, "Title", errors);
        var description = PlannerRules.OptionalDescription(request.Description, errors);
        var tags = PlannerRules.NormalizeTags(request.Tags, errors);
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
        await AttachTagsAsync(userId, entity, tags, ct);
        db.Events.Add(entity);
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(userId, entity.Id, ct))!;
    }

    public async Task<EventDto?> UpdateAsync(string userId, Guid id, UpdateEventRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.RequireTitle(request.Title, "Title", errors);
        var description = PlannerRules.OptionalDescription(request.Description, errors);
        var tags = request.Tags is null ? null : PlannerRules.NormalizeTags(request.Tags, errors);
        PlannerRules.ValidateEventTimes(request.Start, request.End, errors);
        PlannerRules.Ensure(errors);

        var entity = await db.Events
            .Include(e => e.EventTags)
            .FirstOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        if (entity is null)
        {
            return null;
        }

        entity.Title = title;
        entity.Start = request.Start;
        entity.End = request.End;
        entity.Description = description;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        if (tags is not null)
        {
            db.EventTags.RemoveRange(entity.EventTags);
            entity.EventTags.Clear();
            await AttachTagsAsync(userId, entity, tags, ct);
        }

        await db.SaveChangesAsync(ct);
        return await LoadAsync(userId, id, ct);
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

    private async Task AttachTagsAsync(string userId, CalendarEvent entity, IReadOnlyList<string> tags, CancellationToken ct)
    {
        foreach (var name in tags)
        {
            var tag = await db.Tags.FirstOrDefaultAsync(t => t.UserId == userId && t.Name == name, ct);
            if (tag is null)
            {
                tag = new Tag { UserId = userId, Name = name };
                db.Tags.Add(tag);
            }

            entity.EventTags.Add(new EventTag { Event = entity, Tag = tag });
        }
    }

    private async Task<EventDto?> LoadAsync(string userId, Guid id, CancellationToken ct)
    {
        var entity = await db.Events
            .AsNoTracking()
            .Include(e => e.EventTags)
            .ThenInclude(link => link.Tag)
            .FirstOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        return entity is null ? null : Map(entity);
    }

    internal static EventDto Map(CalendarEvent e) =>
        new(
            e.Id,
            e.Title,
            e.Start,
            e.End,
            e.Description,
            e.TaskId,
            e.NoteId,
            e.EventTags
                .Where(link => link.Tag is not null)
                .Select(link => new TagDto(link.Tag!.Id, link.Tag.Name, link.Tag.Color))
                .OrderBy(tag => tag.Name)
                .ToList());
}
