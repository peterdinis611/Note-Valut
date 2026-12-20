using NoteValut.Domain.Common;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Entities;

public class Habit : Entity
{
    public string Title { get; set; } = string.Empty;
    public RecurrenceKind Recurrence { get; set; } = RecurrenceKind.Daily;
    public DayOfWeek? Weekday { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public bool IsActive { get; set; } = true;
    public ICollection<HabitCheck> Checks { get; set; } = new List<HabitCheck>();
}
