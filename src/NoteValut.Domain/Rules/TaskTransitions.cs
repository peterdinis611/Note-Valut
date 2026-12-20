using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Rules;

public static class TaskTransitions
{
    public static bool CanMove(WorkStatus from, WorkStatus to)
    {
        if (from == to)
        {
            return true;
        }

        return (from, to) switch
        {
            (WorkStatus.Todo, WorkStatus.InProgress) => true,
            (WorkStatus.Todo, WorkStatus.Done) => true,
            (WorkStatus.InProgress, WorkStatus.Todo) => true,
            (WorkStatus.InProgress, WorkStatus.Done) => true,
            (WorkStatus.Done, WorkStatus.Todo) => true,
            (WorkStatus.Done, WorkStatus.InProgress) => true,
            _ => false
        };
    }

    public static void Move(PlannerTask task, WorkStatus to)
    {
        if (!CanMove(task.Status, to))
        {
            throw new InvalidOperationException($"Cannot move task from {task.Status} to {to}.");
        }

        task.Status = to;
        task.UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static WorkStatus Next(WorkStatus current) => current switch
    {
        WorkStatus.Todo => WorkStatus.InProgress,
        WorkStatus.InProgress => WorkStatus.Done,
        _ => WorkStatus.Todo
    };
}
