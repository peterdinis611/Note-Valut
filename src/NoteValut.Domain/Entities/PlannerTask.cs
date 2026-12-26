using NoteValut.Domain.Common;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Entities;

public class PlannerTask : Entity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTimeOffset? ReminderAt { get; set; }
    public DateTimeOffset? ReminderFiredAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public WorkStatus Status { get; set; } = WorkStatus.Todo;
    public Guid? FolderId { get; set; }
    public Guid? NoteId { get; set; }
    public Guid? HabitId { get; set; }
    public RecurrenceKind? Recurrence { get; set; }
    public Folder? Folder { get; set; }
    public Note? Note { get; set; }
    public Habit? Habit { get; set; }
    public ICollection<Subtask> Subtasks { get; set; } = new List<Subtask>();
    public ICollection<TaskTag> TaskTags { get; set; } = new List<TaskTag>();
    public ICollection<TaskFile> Files { get; set; } = new List<TaskFile>();
}
