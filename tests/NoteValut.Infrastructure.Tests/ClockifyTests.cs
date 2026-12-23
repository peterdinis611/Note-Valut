using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Infrastructure.Tests;

public class ClockifyTests : IAsyncLifetime
{
    private readonly ClockifyHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Connect_without_a_key_is_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            clockify.ConnectAsync("user-clock-empty", new ConnectClockifyRequest()));
        Assert.Equal("Enter a Clockify API key.", error.Message);
        Assert.False((await clockify.GetStatusAsync("user-clock-empty")).Connected);
    }

    [Fact]
    public async Task Starting_a_timer_without_a_connection_is_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var task = await tasks.CreateAsync("user-clock-start", new CreateTaskRequest("Pack the week", null, null, TaskPriority.Medium, null, null));
        var error = await Assert.ThrowsAsync<ValidationException>(() => clockify.StartAsync("user-clock-start", task.Id));
        Assert.Equal("Connect Clockify first.", error.Message);
    }

    [Fact]
    public async Task Timer_and_manual_minutes_stay_on_the_task()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        var task = await tasks.CreateAsync("user-clock-flow", new CreateTaskRequest("Draft Friday recap", null, null, TaskPriority.Medium, null, null));

        var connected = await clockify.ConnectAsync("user-clock-flow", new ConnectClockifyRequest
        {
            ApiKey = "clockify-test-key-1234"
        });
        Assert.True(connected.Connected);
        Assert.Equal("Ada", connected.DisplayName);
        Assert.Equal("Vault", connected.WorkspaceName);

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
    public async Task Minutes_outside_a_day_are_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var clockify = scope.ServiceProvider.GetRequiredService<IClockifyService>();
        await clockify.ConnectAsync("user-clock-minutes", new ConnectClockifyRequest { ApiKey = "clockify-test-key-1234" });
        var error = await Assert.ThrowsAsync<ValidationException>(() => clockify.LogAsync("user-clock-minutes", Guid.NewGuid(), 0));
        Assert.Equal("Log between 1 and 1440 minutes.", error.Message);
    }
}

internal sealed class ClockifyHost : IAsyncDisposable
{
    private readonly InfraHost _inner;
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private int _entries;

    public ClockifyHost()
    {
        var port = FreePort();
        var prefix = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(prefix);
        _listener.Start();
        _loop = Task.Run(ListenAsync);
        _inner = new InfraHost(new Dictionary<string, string?>
        {
            ["Clockify:ApiBase"] = prefix.TrimEnd('/')
        });
    }

    public ServiceProvider Services => _inner.Services;

    public Task InitializeAsync() => _inner.InitializeAsync();

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        try { await _loop; } catch (Exception) { }
        _listener.Close();
        _cts.Dispose();
        await _inner.DisposeAsync();
    }

    private async Task ListenAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (_cts.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }

            var path = context.Request.Url?.AbsolutePath ?? "";
            var method = context.Request.HttpMethod;
            var key = context.Request.Headers["X-Api-Key"];
            var status = 200;
            var body = "{}";

            if (key != "clockify-test-key-1234")
            {
                status = 401;
                body = """{"message":"Unauthorized"}""";
            }
            else if (method == "GET" && path == "/user")
            {
                body = """{"id":"user-1","name":"Ada","email":"ada@clockify.test","defaultWorkspace":"ws-1"}""";
            }
            else if (method == "GET" && path == "/workspaces")
            {
                body = """[{"id":"ws-1","name":"Vault"}]""";
            }
            else if (method == "GET" && path.StartsWith("/workspaces/ws-1/projects", StringComparison.Ordinal))
            {
                body = """[{"id":"pr-1","name":"Desk"}]""";
            }
            else if (method == "POST" && path == "/workspaces/ws-1/time-entries")
            {
                _entries++;
                body = $$"""{"id":"entry-{{_entries}}"}""";
                status = 201;
            }
            else if (method == "PATCH" && path == "/workspaces/ws-1/user/user-1/time-entries")
            {
                body = """{"id":"entry-1"}""";
            }
            else
            {
                status = 404;
                body = """{"message":"missing"}""";
            }

            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
