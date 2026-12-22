using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;

namespace NoteValut.Domain.Tests;

public class TaskTransitionsTests
{
    [Theory]
    [InlineData(WorkStatus.Todo, WorkStatus.InProgress)]
    [InlineData(WorkStatus.InProgress, WorkStatus.Done)]
    [InlineData(WorkStatus.Done, WorkStatus.Todo)]
    public void Allowed_moves_succeed(WorkStatus from, WorkStatus to)
    {
        var task = new PlannerTask { Title = "Write", Status = from };
        TaskTransitions.Move(task, to);
        Assert.Equal(to, task.Status);
    }

    [Fact]
    public void Next_cycles_todo_progress_done()
    {
        Assert.Equal(WorkStatus.InProgress, TaskTransitions.Next(WorkStatus.Todo));
        Assert.Equal(WorkStatus.Done, TaskTransitions.Next(WorkStatus.InProgress));
        Assert.Equal(WorkStatus.Todo, TaskTransitions.Next(WorkStatus.Done));
    }

    [Fact]
    public void Same_status_is_allowed()
    {
        Assert.True(TaskTransitions.CanMove(WorkStatus.Done, WorkStatus.Done));
    }

    [Fact]
    public void Todo_can_jump_to_done()
    {
        var task = new PlannerTask { Title = "Ship", Status = WorkStatus.Todo };
        TaskTransitions.Move(task, WorkStatus.Done);
        Assert.Equal(WorkStatus.Done, task.Status);
    }
}
