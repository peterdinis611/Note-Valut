using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Infrastructure.Tests;

public class VaultKeepTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Deleted_pages_wait_in_trash_until_restored_or_purged()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();

        var parent = await notes.CreateAsync("user-keep", new CreateNoteRequest("Keep me", null));
        var child = await notes.CreateAsync("user-keep", new CreateNoteRequest("Nested", null, parent.Id));

        Assert.True(await notes.DeleteAsync("user-keep", parent.Id));
        Assert.Null(await notes.GetAsync("user-keep", parent.Id));
        Assert.Null(await notes.GetAsync("user-keep", child.Id));

        var listed = await trash.ListAsync("user-keep");
        var row = Assert.Single(listed, item => item.Kind == "note");
        Assert.Equal(parent.Id, row.Id);

        Assert.True(await trash.RestoreAsync("user-keep", "note", parent.Id));
        Assert.NotNull(await notes.GetAsync("user-keep", parent.Id));
        Assert.NotNull(await notes.GetAsync("user-keep", child.Id));

        Assert.True(await notes.DeleteAsync("user-keep", parent.Id));
        Assert.True(await trash.PurgeAsync("user-keep", "note", parent.Id));
        Assert.Empty(await trash.ListAsync("user-keep"));
        Assert.Null(await notes.GetAsync("user-keep", parent.Id));
    }

    [Fact]
    public async Task Tasks_and_events_restore_from_trash()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var events = scope.ServiceProvider.GetRequiredService<IEventService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();

        var task = await tasks.CreateAsync("user-bin", new CreateTaskRequest("Pack", null, null, TaskPriority.Medium, null, null));
        var start = DateTimeOffset.UtcNow.AddHours(2);
        var ev = await events.CreateAsync("user-bin", new CreateEventRequest("Standup", start, start.AddHours(1), null, null, null));

        Assert.True(await tasks.DeleteAsync("user-bin", task.Id));
        Assert.True(await events.DeleteAsync("user-bin", ev.Id));
        Assert.Null(await tasks.GetAsync("user-bin", task.Id));

        Assert.True(await trash.RestoreAsync("user-bin", "task", task.Id));
        Assert.True(await trash.RestoreAsync("user-bin", "event", ev.Id));
        Assert.NotNull(await tasks.GetAsync("user-bin", task.Id));
        var range = await events.ListRangeAsync("user-bin", new EventRangeQuery { From = start.AddHours(-1), To = start.AddHours(2) });
        Assert.Contains(range, item => item.Id == ev.Id);
    }

    [Fact]
    public async Task Pinned_pages_leave_the_recent_list()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();

        var pinned = await notes.CreateAsync("user-pin", new CreateNoteRequest("Pinned page", null));
        var recent = await notes.CreateAsync("user-pin", new CreateNoteRequest("Recent page", null));
        var updated = await notes.SetPinnedAsync("user-pin", pinned.Id, true);

        Assert.NotNull(updated);
        Assert.True(updated.Pinned);
        Assert.Contains(await notes.ListPinnedAsync("user-pin"), item => item.Id == pinned.Id);
        Assert.DoesNotContain(await notes.ListAsync("user-pin", new NoteQuery { Limit = 8, ExcludePinned = true }), item => item.Id == pinned.Id);
        Assert.Contains(await notes.ListAsync("user-pin", new NoteQuery { Limit = 8, ExcludePinned = true }), item => item.Id == recent.Id);
    }

    [Fact]
    public async Task Due_reminders_create_an_in_app_notice()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var reminders = scope.ServiceProvider.GetRequiredService<IReminderService>();

        var due = DateTimeOffset.UtcNow.AddMinutes(-2);
        var task = await tasks.CreateAsync("user-bell", new CreateTaskRequest("Call", null, DateOnly.FromDateTime(DateTime.Today), TaskPriority.High, null, null, due));
        Assert.Equal(due, task.ReminderAt);

        Assert.True(await reminders.DispatchDueAsync() >= 1);
        var notices = await reminders.ListAsync("user-bell");
        var notice = Assert.Single(notices);
        Assert.Equal("task", notice.Kind);
        Assert.Equal(task.Id, notice.TargetId);
        Assert.False(notice.Read);
        Assert.Equal(1, await reminders.UnreadCountAsync("user-bell"));

        await reminders.MarkReadAsync("user-bell", notice.Id);
        Assert.Equal(0, await reminders.UnreadCountAsync("user-bell"));
        Assert.Equal(0, await reminders.DispatchDueAsync());
    }

    [Fact]
    public async Task Reminder_can_be_snoozed_and_dismissed()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var reminders = scope.ServiceProvider.GetRequiredService<IReminderService>();

        var due = DateTimeOffset.UtcNow.AddMinutes(-3);
        var task = await tasks.CreateAsync("user-snooze", new CreateTaskRequest("Later", null, DateOnly.FromDateTime(DateTime.Today), TaskPriority.Medium, null, null, due));
        Assert.True(await reminders.DispatchDueAsync() >= 1);
        var notice = Assert.Single(await reminders.ListAsync("user-snooze"));

        await reminders.SnoozeAsync("user-snooze", notice.Id, 15);
        Assert.Empty(await reminders.ListAsync("user-snooze"));
        var upcoming = Assert.Single(await reminders.UpcomingAsync("user-snooze"));
        Assert.Equal(task.Id, upcoming.TargetId);
        Assert.True(upcoming.DueAt > DateTimeOffset.UtcNow.AddMinutes(10));

        var again = await tasks.CreateAsync("user-snooze", new CreateTaskRequest("Gone", null, null, TaskPriority.Low, null, null, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.True(await reminders.DispatchDueAsync() >= 1);
        var fired = Assert.Single(await reminders.ListAsync("user-snooze"), item => item.TargetId == again.Id);
        await reminders.DismissAsync("user-snooze", fired.Id);
        Assert.DoesNotContain(await reminders.ListAsync("user-snooze"), item => item.Id == fired.Id);
    }
}
