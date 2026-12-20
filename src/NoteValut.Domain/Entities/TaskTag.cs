namespace NoteValut.Domain.Entities;

public class TaskTag
{
    public Guid TaskId { get; set; }
    public Guid TagId { get; set; }
    public PlannerTask? Task { get; set; }
    public Tag? Tag { get; set; }
}
