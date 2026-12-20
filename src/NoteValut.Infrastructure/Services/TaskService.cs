using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class TaskService(NoteValutDbContext db) : ITaskService
{
    public async Task<PagedResult<TaskDto>> ListAsync(string userId, TaskQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);

        var q = db.Tasks
            .AsNoTracking()
            .Include(t => t.TaskTags).ThenInclude(tt => tt.Tag)
            .Include(t => t.Subtasks)
            .Where(t => t.UserId == userId);

        if (query.Status is { } status)
        {
            q = q.Where(t => t.Status == status);
        }

        if (query.Priority is { } priority)
        {
            q = q.Where(t => t.Priority == priority);
        }

        if (query.FolderId is { } folderId)
        {
            q = q.Where(t => t.FolderId == folderId);
        }

        if (query.TagId is { } tagId)
        {
            q = q.Where(t => t.TaskTags.Any(tt => tt.TagId == tagId));
        }

        if (query.DueOn is { } due)
        {
            q = q.Where(t => t.DueDate == due);
        }

        if (query.DueFrom is { } dueFrom)
        {
            q = q.Where(t => t.DueDate != null && t.DueDate >= dueFrom);
        }

        if (query.DueTo is { } dueTo)
        {
            q = q.Where(t => t.DueDate != null && t.DueDate <= dueTo);
        }

        var searchErrors = new List<string>();
        var term = PlannerRules.NormalizeSearch(query.Search, searchErrors);
        PlannerRules.Ensure(searchErrors);
        if (term is not null)
        {
            q = q.Where(t => t.Title.Contains(term) || (t.Description != null && t.Description.Contains(term)));
        }

        var total = await q.CountAsync(ct);
        var items = await q
            .OrderBy(t => t.Status)
            .ThenByDescending(t => t.Priority)
            .ThenBy(t => t.DueDate)
            .ThenBy(t => t.Title)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        return new PagedResult<TaskDto>
        {
            Items = items.Select(Map).ToList(),
            Page = page,
            PageSize = size,
            TotalCount = total
        };
    }

    public async Task<TaskDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks
            .AsNoTracking()
            .Include(t => t.TaskTags).ThenInclude(tt => tt.Tag)
            .Include(t => t.Subtasks)
            .FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        return task is null ? null : Map(task);
    }

    public async Task<TaskDto> CreateAsync(string userId, CreateTaskRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.RequireTitle(request.Title, "Title", errors);
        var description = PlannerRules.OptionalDescription(request.Description, errors);
        var tags = PlannerRules.NormalizeTags(request.Tags, errors);
        PlannerRules.ValidatePriority(request.Priority, errors);
        PlannerRules.Ensure(errors);

        if (request.FolderId is { } folderId &&
            !await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == folderId, ct))
        {
            throw new ValidationException("That folder does not exist.");
        }

        var task = new PlannerTask
        {
            UserId = userId,
            Title = title,
            Description = description,
            DueDate = request.DueDate,
            Priority = request.Priority,
            FolderId = request.FolderId,
            Status = WorkStatus.Todo
        };

        if (tags.Count > 0)
        {
            foreach (var name in tags)
            {
                var tag = await db.Tags.FirstOrDefaultAsync(t => t.UserId == userId && t.Name == name, ct);
                if (tag is null)
                {
                    tag = new Tag { UserId = userId, Name = name };
                    db.Tags.Add(tag);
                }

                task.TaskTags.Add(new TaskTag { Tag = tag, Task = task });
            }
        }

        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);
        return (await GetAsync(userId, task.Id, ct))!;
    }

    public async Task<TaskDto?> SetStatusAsync(string userId, Guid id, WorkStatus status, CancellationToken ct = default)
    {
        var errors = new List<string>();
        PlannerRules.ValidateStatus(status, errors);
        PlannerRules.Ensure(errors);

        var task = await db.Tasks.FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        if (task is null)
        {
            return null;
        }

        try
        {
            TaskTransitions.Move(task, status);
        }
        catch (InvalidOperationException ex)
        {
            throw new ValidationException(ex.Message);
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        if (task is null)
        {
            return false;
        }

        db.Tasks.Remove(task);
        await db.SaveChangesAsync(ct);
        return true;
    }

    internal static TaskDto Map(PlannerTask t) => new(
        t.Id,
        t.Title,
        t.Description,
        t.DueDate,
        t.Priority,
        t.Status,
        t.FolderId,
        t.NoteId,
        t.TaskTags.Where(x => x.Tag != null).Select(x => x.Tag!.Name).ToList(),
        t.Subtasks.OrderBy(s => s.SortOrder).Select(s => new SubtaskDto(s.Id, s.Title, s.IsDone, s.SortOrder)).ToList());
}
