using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class ClockifyService(
    NoteValutDbContext db,
    IHttpClientFactory http,
    IDataProtectionProvider protection,
    IConfiguration config,
    RequestGuard validation) : IClockifyService
{
    private readonly IDataProtector protector = protection.CreateProtector("NoteValut.Clockify.v1");

    private string ApiRoot
    {
        get
        {
            var configured = config["Clockify:ApiBase"];
            return string.IsNullOrWhiteSpace(configured)
                ? "https://api.clockify.me/api/v1"
                : configured.TrimEnd('/');
        }
    }

    public async Task<ClockifyStatusDto> GetStatusAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row?.RunningTaskId is { } runningId)
        {
            var alive = await db.Tasks.AnyAsync(task => task.UserId == userId && task.Id == runningId, ct);
            if (!alive)
            {
                await StopCoreAsync(row, ct);
            }
        }

        return await ToStatusAsync(userId, row, ct);
    }

    public async Task<ClockifyStatusDto> ConnectAsync(string userId, ConnectClockifyRequest request, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        var key = request.ApiKey?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiKey))
            {
                throw new ValidationException("Enter a Clockify API key.");
            }

            key = Unprotect(row.ProtectedApiKey);
        }
        else if (key.Length is < 16 or > 400)
        {
            throw new ValidationException("Enter a Clockify API key.");
        }

        var me = await SendAsync(key, HttpMethod.Get, "/user", null, ct);
        if (me.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Clockify could not be reached.");
        }

        var clockifyUserId = ReadString(me, "id");
        if (string.IsNullOrWhiteSpace(clockifyUserId))
        {
            throw new InvalidOperationException("Clockify could not be reached.");
        }

        var workspaces = await FetchChoicesAsync(key, "/workspaces", ct);
        if (workspaces.Count == 0)
        {
            throw new ValidationException("Clockify has no workspace.");
        }

        var requestedWorkspace = request.WorkspaceId?.Trim();
        var preferred = string.IsNullOrWhiteSpace(requestedWorkspace)
            ? ReadString(me, "defaultWorkspace") ?? ReadString(me, "activeWorkspace")
            : requestedWorkspace;
        var workspace = workspaces.FirstOrDefault(item => item.Id == preferred) ?? workspaces[0];

        if (row is null)
        {
            row = new ClockifyConnection { UserId = userId };
            db.ClockifyConnections.Add(row);
        }

        row.ProtectedApiKey = protector.Protect(key);
        row.ClockifyUserId = clockifyUserId;
        row.DisplayName = ReadString(me, "name") ?? ReadString(me, "email");
        row.Email = ReadString(me, "email");
        row.WorkspaceId = workspace.Id;
        row.WorkspaceName = workspace.Name;
        row.ProjectId = null;
        row.ProjectName = null;
        row.ConnectedAt = DateTimeOffset.UtcNow;
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(request.ProjectId))
        {
            return await SaveTargetAsync(userId, new SaveClockifyTargetRequest
            {
                WorkspaceId = workspace.Id,
                ProjectId = request.ProjectId
            }, ct);
        }

        return await ToStatusAsync(userId, row, ct);
    }

    public async Task<ClockifyStatusDto> SaveTargetAsync(string userId, SaveClockifyTargetRequest request, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        var key = Unprotect(row.ProtectedApiKey);
        var workspaces = await FetchChoicesAsync(key, "/workspaces", ct);
        var workspaceId = string.IsNullOrWhiteSpace(request.WorkspaceId) ? row.WorkspaceId : request.WorkspaceId.Trim();
        var workspace = workspaces.FirstOrDefault(item => item.Id == workspaceId)
            ?? throw new ValidationException("Choose a Clockify workspace.");

        string? projectId = null;
        string? projectName = null;
        if (!string.IsNullOrWhiteSpace(request.ProjectId))
        {
            var projects = await FetchChoicesAsync(key, $"/workspaces/{workspace.Id}/projects?archived=false&page-size=200", ct);
            var project = projects.FirstOrDefault(item => item.Id == request.ProjectId.Trim())
                ?? throw new ValidationException("Choose a Clockify project.");
            projectId = project.Id;
            projectName = project.Name;
        }

        row.WorkspaceId = workspace.Id;
        row.WorkspaceName = workspace.Name;
        row.ProjectId = projectId;
        row.ProjectName = projectName;
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await ToStatusAsync(userId, row, ct);
    }

    public async Task DisconnectAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row is null)
        {
            return;
        }

        if (row.RunningTaskId is not null)
        {
            try
            {
                await StopCoreAsync(row, ct);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ValidationException)
            {
                ClearRunning(row);
            }
        }

        db.ClockifyConnections.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ClockifyChoiceDto>> ListWorkspacesAsync(string userId, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        return await FetchChoicesAsync(Unprotect(row.ProtectedApiKey), "/workspaces", ct);
    }

    public async Task<IReadOnlyList<ClockifyChoiceDto>> ListProjectsAsync(string userId, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(row.WorkspaceId))
        {
            return [];
        }

        return await FetchChoicesAsync(
            Unprotect(row.ProtectedApiKey),
            $"/workspaces/{row.WorkspaceId}/projects?archived=false&page-size=200",
            ct);
    }

    public async Task<IReadOnlyList<ClockifyLogDto>> ListLogsAsync(string userId, Guid taskId, CancellationToken ct = default)
    {
        var logs = await db.ClockifyTimeLogs
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.TaskId == taskId)
            .ToListAsync(ct);
        return logs
            .OrderByDescending(item => item.StartedAt)
            .Take(12)
            .Select(item => new ClockifyLogDto(item.Id, item.TaskId, item.StartedAt, item.EndedAt, MinutesOf(item)))
            .ToList();
    }

    public async Task<ClockifyStatusDto> StartAsync(string userId, Guid taskId, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(row.WorkspaceId) || string.IsNullOrWhiteSpace(row.ClockifyUserId))
        {
            throw new ValidationException("Choose a Clockify workspace.");
        }

        var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == taskId, ct)
            ?? throw new ValidationException("That task is gone.");

        if (row.RunningTaskId == taskId)
        {
            return await ToStatusAsync(userId, row, ct);
        }

        if (row.RunningTaskId is not null)
        {
            await StopCoreAsync(row, ct);
        }

        var started = DateTimeOffset.UtcNow;
        var body = new Dictionary<string, object?>
        {
            ["start"] = Stamp(started),
            ["description"] = Clip(task.Title, 3000)
        };
        if (!string.IsNullOrWhiteSpace(row.ProjectId))
        {
            body["projectId"] = row.ProjectId;
        }

        JsonElement created;
        try
        {
            created = await SendAsync(Unprotect(row.ProtectedApiKey), HttpMethod.Post, $"/workspaces/{row.WorkspaceId}/time-entries", body, ct);
        }
        catch (Exception ex)
        {
            await RememberAsync(row, Friendly(ex), ct);
            throw;
        }

        var entryId = ReadString(created, "id");
        if (string.IsNullOrWhiteSpace(entryId))
        {
            throw new InvalidOperationException("Clockify could not be reached.");
        }

        row.RunningTaskId = task.Id;
        row.RunningEntryId = entryId;
        row.RunningStartedAt = started;
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        db.ClockifyTimeLogs.Add(new ClockifyTimeLog
        {
            UserId = userId,
            TaskId = task.Id,
            ClockifyEntryId = entryId,
            StartedAt = started,
            Minutes = 0
        });
        await db.SaveChangesAsync(ct);
        return await ToStatusAsync(userId, row, ct);
    }

    public async Task<ClockifyStatusDto> StopAsync(string userId, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        if (row.RunningTaskId is null)
        {
            return await ToStatusAsync(userId, row, ct);
        }

        try
        {
            await StopCoreAsync(row, ct);
        }
        catch (Exception ex)
        {
            await RememberAsync(row, Friendly(ex), ct);
            throw;
        }

        return await ToStatusAsync(userId, row, ct);
    }

    public async Task<ClockifyStatusDto> LogAsync(string userId, Guid taskId, int minutes, CancellationToken ct = default)
    {
        validation.Check(new LogClockifyRequest { Minutes = minutes });

        var row = await RequireConnectedAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(row.WorkspaceId))
        {
            throw new ValidationException("Choose a Clockify workspace.");
        }

        var task = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == taskId, ct)
            ?? throw new ValidationException("That task is gone.");

        var ended = DateTimeOffset.UtcNow;
        var started = ended.AddMinutes(-minutes);
        var body = new Dictionary<string, object?>
        {
            ["start"] = Stamp(started),
            ["end"] = Stamp(ended),
            ["description"] = Clip(task.Title, 3000)
        };
        if (!string.IsNullOrWhiteSpace(row.ProjectId))
        {
            body["projectId"] = row.ProjectId;
        }

        JsonElement created;
        try
        {
            created = await SendAsync(Unprotect(row.ProtectedApiKey), HttpMethod.Post, $"/workspaces/{row.WorkspaceId}/time-entries", body, ct);
        }
        catch (Exception ex)
        {
            await RememberAsync(row, Friendly(ex), ct);
            throw;
        }

        var entryId = ReadString(created, "id") ?? Guid.NewGuid().ToString("N");
        db.ClockifyTimeLogs.Add(new ClockifyTimeLog
        {
            UserId = userId,
            TaskId = task.Id,
            ClockifyEntryId = entryId,
            StartedAt = started,
            EndedAt = ended,
            Minutes = minutes
        });
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await ToStatusAsync(userId, row, ct);
    }

    private async Task StopCoreAsync(ClockifyConnection row, CancellationToken ct)
    {
        var ended = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(row.WorkspaceId) && !string.IsNullOrWhiteSpace(row.ClockifyUserId))
        {
            try
            {
                await SendAsync(
                    Unprotect(row.ProtectedApiKey),
                    HttpMethod.Patch,
                    $"/workspaces/{row.WorkspaceId}/user/{row.ClockifyUserId}/time-entries",
                    new Dictionary<string, object?> { ["end"] = Stamp(ended) },
                    ct);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("already stopped", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("no running", StringComparison.OrdinalIgnoreCase))
            {
            }
        }

        if (row.RunningTaskId is { } taskId && !string.IsNullOrWhiteSpace(row.RunningEntryId))
        {
            var log = await db.ClockifyTimeLogs.FirstOrDefaultAsync(
                item => item.UserId == row.UserId && item.TaskId == taskId && item.ClockifyEntryId == row.RunningEntryId && item.EndedAt == null,
                ct);
            if (log is not null)
            {
                log.EndedAt = ended;
                log.Minutes = Math.Max(1, (int)Math.Round((ended - log.StartedAt).TotalMinutes));
                log.UpdatedAt = ended;
            }
        }

        ClearRunning(row);
        row.LastError = null;
        row.UpdatedAt = ended;
        await db.SaveChangesAsync(ct);
    }

    private async Task<ClockifyStatusDto> ToStatusAsync(string userId, ClockifyConnection? row, CancellationToken ct)
    {
        var logs = await db.ClockifyTimeLogs.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var times = logs
            .GroupBy(item => item.TaskId)
            .Select(group =>
            {
                var running = row?.RunningTaskId == group.Key;
                var minutes = group.Sum(MinutesOf);
                return new ClockifyTaskTimeDto(group.Key, minutes, running, running ? row?.RunningStartedAt : null);
            })
            .ToList();

        string? runningTitle = null;
        if (row?.RunningTaskId is { } runningId)
        {
            runningTitle = await db.Tasks
                .Where(task => task.UserId == userId && task.Id == runningId)
                .Select(task => task.Title)
                .FirstOrDefaultAsync(ct);
            if (times.All(item => item.TaskId != runningId))
            {
                times.Add(new ClockifyTaskTimeDto(runningId, 0, true, row.RunningStartedAt));
            }
        }

        var connected = row is not null && !string.IsNullOrWhiteSpace(row.ProtectedApiKey);
        return new ClockifyStatusDto(
            connected,
            row?.DisplayName,
            row?.Email,
            row?.WorkspaceId,
            row?.WorkspaceName,
            row?.ProjectId,
            row?.ProjectName,
            row?.ConnectedAt,
            row?.LastError,
            connected ? row?.RunningTaskId : null,
            runningTitle,
            connected ? row?.RunningStartedAt : null,
            times);
    }

    private async Task<IReadOnlyList<ClockifyChoiceDto>> FetchChoicesAsync(string key, string path, CancellationToken ct)
    {
        var payload = await SendAsync(key, HttpMethod.Get, path, null, ct);
        if (payload.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<ClockifyChoiceDto>();
        foreach (var node in payload.EnumerateArray())
        {
            var id = ReadString(node, "id");
            var name = ReadString(node, "name");
            if (!string.IsNullOrWhiteSpace(id))
            {
                items.Add(new ClockifyChoiceDto(id, string.IsNullOrWhiteSpace(name) ? id : name));
            }
        }

        return items;
    }

    private async Task<JsonElement> SendAsync(string key, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var client = http.CreateClient("Clockify");
        using var request = new HttpRequestMessage(method, ApiRoot + path);
        request.Headers.TryAddWithoutValidation("X-Api-Key", key);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("Clockify could not be reached.");
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new InvalidOperationException("Clockify refused the API key.");
            }

            if ((int)response.StatusCode == 429)
            {
                throw new InvalidOperationException("Clockify is rate limited. Wait a moment.");
            }

            if (response.StatusCode == HttpStatusCode.NotFound && method == HttpMethod.Patch)
            {
                throw new InvalidOperationException("Clockify timer is already stopped.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var detail = ReadMessage(text);
                if (method == HttpMethod.Patch && detail is not null
                    && (detail.Contains("not found", StringComparison.OrdinalIgnoreCase)
                        || detail.Contains("no time entry", StringComparison.OrdinalIgnoreCase)
                        || detail.Contains("not in progress", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("Clockify timer is already stopped.");
                }

                throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                    ? "Clockify could not be reached."
                    : detail);
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return default;
            }

            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
    }

    private async Task<ClockifyConnection?> FindAsync(string userId, CancellationToken ct) =>
        await db.ClockifyConnections.FirstOrDefaultAsync(item => item.UserId == userId, ct);

    private async Task<ClockifyConnection> RequireConnectedAsync(string userId, CancellationToken ct)
    {
        var row = await FindAsync(userId, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiKey))
        {
            throw new ValidationException("Connect Clockify first.");
        }

        return row;
    }

    private async Task RememberAsync(ClockifyConnection row, string message, CancellationToken ct)
    {
        row.LastError = Clip(message, 400);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private string Unprotect(string value)
    {
        try
        {
            return protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Clockify connection expired. Connect it again.");
        }
    }

    private static void ClearRunning(ClockifyConnection row)
    {
        row.RunningTaskId = null;
        row.RunningEntryId = null;
        row.RunningStartedAt = null;
    }

    private static int MinutesOf(ClockifyTimeLog log)
    {
        if (log.EndedAt is { } ended)
        {
            return log.Minutes > 0 ? log.Minutes : Math.Max(1, (int)Math.Round((ended - log.StartedAt).TotalMinutes));
        }

        return Math.Max(0, (int)Math.Floor((DateTimeOffset.UtcNow - log.StartedAt).TotalMinutes));
    }

    private static string Stamp(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidOperationException or ValidationException => ex.Message,
        _ => "Clockify could not be reached."
    };

    private static string? ReadString(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? ReadMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return ReadString(doc.RootElement, "message") ?? ReadString(doc.RootElement, "error");
        }
        catch (JsonException)
        {
            return text.Length <= 180 ? text : text[..180];
        }
    }
}
