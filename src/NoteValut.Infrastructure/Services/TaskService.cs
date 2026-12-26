using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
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

public sealed class TaskService(NoteValutDbContext db, RequestGuard validation, IHostEnvironment env) : ITaskService
{
    private static readonly HashSet<string> AllowedFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".md", ".csv", ".zip", ".docx"
    };
    public async Task<PagedResult<TaskDto>> ListAsync(string userId, TaskQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);

        var q = db.Tasks
            .AsNoTracking()
            .Include(t => t.TaskTags).ThenInclude(tt => tt.Tag)
            .Include(t => t.Subtasks)
            .Include(t => t.Files)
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
            .Include(t => t.Files)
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
            ReminderAt = request.ReminderAt,
            Recurrence = request.Recurrence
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
        validation.Check(request);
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
        task.Recurrence = request.Recurrence;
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

        if (status == WorkStatus.Done && task.Recurrence is { } repeat)
        {
            var start = task.DueDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
            task.DueDate = repeat == RecurrenceKind.Weekly ? start.AddDays(7) : start.AddDays(1);
            task.Status = WorkStatus.Todo;
            task.ReminderFiredAt = null;
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<TaskFileDto> AddFileAsync(string userId, Guid taskId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == taskId, ct)
            ?? throw new ValidationException("That task is gone.");
        var safeName = Path.GetFileName(fileName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 180)
        {
            throw new ValidationException("The file needs a name.");
        }

        var extension = Path.GetExtension(safeName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedFiles.Contains(extension) || size <= 0 || size > 12 * 1024 * 1024)
        {
            throw new ValidationException("That file cannot be attached.");
        }

        var count = await db.TaskFiles.CountAsync(file => file.UserId == userId && file.TaskId == taskId, ct);
        if (count >= 12)
        {
            throw new ValidationException("A task can hold at most 12 files.");
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var file = new TaskFile
        {
            UserId = userId,
            TaskId = taskId,
            FileName = safeName,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            Size = buffer.Length
        };
        var path = PathFor(userId, file.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, buffer.ToArray(), ct);
        db.TaskFiles.Add(file);
        task.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return new TaskFileDto(file.Id, file.FileName, file.ContentType, file.Size);
    }

    public async Task<(TaskFileDto File, Stream Content)?> OpenFileAsync(string userId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.TaskFiles.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId && item.Id == fileId, ct);
        if (file is null)
        {
            return null;
        }

        var path = PathFor(userId, file.Id);
        if (!File.Exists(path))
        {
            return null;
        }

        return (new TaskFileDto(file.Id, file.FileName, file.ContentType, file.Size), File.OpenRead(path));
    }

    public async Task<bool> DeleteFileAsync(string userId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.TaskFiles.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == fileId, ct);
        if (file is null)
        {
            return false;
        }

        var path = PathFor(userId, file.Id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        db.TaskFiles.Remove(file);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private string PathFor(string userId, Guid fileId)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        return Path.Combine(env.ContentRootPath, "App_Data", "files", safeUser, "task-" + fileId.ToString("N"));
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
        t.ReminderAt,
        t.Recurrence,
        t.Files.OrderBy(file => file.CreatedAt).Select(file => new TaskFileDto(file.Id, file.FileName, file.ContentType, file.Size)).ToList());
}
