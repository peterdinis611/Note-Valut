using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class TaskService(NoteValutDbContext db, RequestGuard validation) : ITaskService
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

        validation.Check(query);
        var term = PlannerRules.NormalizeSearch(query.Search);
        if (term is not null)
        {
            var like = SearchIndex.LikePattern(term);
            q = q.Where(t => EF.Functions.Like(t.Title, like, "\\") || (t.Description != null && EF.Functions.Like(t.Description, like, "\\")));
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
        validation.Check(request);
        var title = PlannerRules.RequireTitle(request.Title);
        var description = PlannerRules.OptionalDescription(request.Description);
        var tags = PlannerRules.NormalizeTags(request.Tags);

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
            Status = WorkStatus.Todo,
            ReminderAt = request.ReminderAt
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

    public async Task<TaskDto?> UpdateAsync(string userId, Guid id, UpdateTaskRequest request, CancellationToken ct = default)
    {
        validation.Check(new CreateTaskRequest(request.Title, request.Description, request.DueDate, request.Priority, null, null, request.ReminderAt));
        var title = PlannerRules.RequireTitle(request.Title);
        var description = PlannerRules.OptionalDescription(request.Description);

        var task = await db.Tasks.FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        if (task is null)
        {
            return null;
        }

        task.Title = title;
        task.Description = description;
        task.DueDate = request.DueDate;
        task.Priority = request.Priority;
        if (task.ReminderAt != request.ReminderAt)
        {
            task.ReminderFiredAt = null;
        }

        task.ReminderAt = request.ReminderAt;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<TaskDto?> SetStatusAsync(string userId, Guid id, WorkStatus status, CancellationToken ct = default)
    {
        validation.Check(new WorkStatusInput(status));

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

        task.DeletedAt = DateTimeOffset.UtcNow;
        task.UpdatedAt = task.DeletedAt.Value;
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
        t.Subtasks.OrderBy(s => s.SortOrder).Select(s => new SubtaskDto(s.Id, s.Title, s.IsDone, s.SortOrder)).ToList(),
        t.ReminderAt);
}
