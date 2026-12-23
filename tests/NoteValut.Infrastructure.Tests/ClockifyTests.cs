using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Infrastructure.Tests;

public class ClockifyTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Timer_starts_without_an_external_account()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var task = await tasks.CreateAsync("user-clock-start", new CreateTaskRequest("Pack the week", null, null, TaskPriority.Medium, null, null));

        var started = await clockify.StartAsync("user-clock-start", task.Id);
        Assert.True(started.Connected);
        Assert.Equal(task.Id, started.RunningTaskId);
        Assert.Contains(started.TaskTimes, item => item.TaskId == task.Id && item.Running);
    }

    [Fact]
    public async Task Timer_and_manual_minutes_stay_on_the_task()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var task = await tasks.CreateAsync("user-clock-flow", new CreateTaskRequest("Draft Friday recap", null, null, TaskPriority.Medium, null, null));

        var started = await clockify.StartAsync("user-clock-flow", task.Id);
        Assert.Equal(task.Id, started.RunningTaskId);
        Assert.Contains(started.TaskTimes, item => item.TaskId == task.Id && item.Running);

        var stopped = await clockify.StopAsync("user-clock-flow");
        Assert.Null(stopped.RunningTaskId);
        Assert.Contains(stopped.TaskTimes, item => item.TaskId == task.Id && item.Minutes >= 1 && !item.Running);

        var logged = await clockify.LogAsync("user-clock-flow", task.Id, 25);
        Assert.Contains(logged.TaskTimes, item => item.TaskId == task.Id && item.Minutes >= 26);

        var logs = await clockify.ListLogsAsync("user-clock-flow", task.Id);
        Assert.Equal(2, logs.Count);
        Assert.Contains(logs, item => item.Minutes == 25);

        Assert.True(await tasks.DeleteAsync("user-clock-flow", task.Id));
        Assert.True(await trash.PurgeAsync("user-clock-flow", "task", task.Id));
        Assert.Empty(await clockify.ListLogsAsync("user-clock-flow", task.Id));
    }

    [Fact]
    public async Task Starting_another_task_stops_the_running_timer()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var first = await tasks.CreateAsync("user-clock-switch", new CreateTaskRequest("Pack the week", null, null, TaskPriority.Medium, null, null));
        var second = await tasks.CreateAsync("user-clock-switch", new CreateTaskRequest("File receipts", null, null, TaskPriority.Low, null, null));

        await clockify.StartAsync("user-clock-switch", first.Id);
        var switched = await clockify.StartAsync("user-clock-switch", second.Id);
        Assert.Equal(second.Id, switched.RunningTaskId);
        Assert.Contains(switched.TaskTimes, item => item.TaskId == first.Id && item.Minutes >= 1 && !item.Running);
        Assert.Contains(switched.TaskTimes, item => item.TaskId == second.Id && item.Running);
    }

    [Fact]
    public async Task Minutes_outside_a_day_are_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() => clockify.LogAsync("user-clock-minutes", Guid.NewGuid(), 0));
        Assert.Equal("Log between 1 and 1440 minutes.", error.Message);
    }
}
