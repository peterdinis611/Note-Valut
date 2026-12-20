namespace NoteValut.Domain.Entities;

public class HabitCheck
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HabitId { get; set; }
    public DateOnly Date { get; set; }
    public Habit? Habit { get; set; }
}
