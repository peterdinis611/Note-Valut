using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class JiraService(
    NoteValutDbContext db,
    IHttpClientFactory http,
    IMemoryCache cache,
    ITaskService tasks,
    IDataProtectionProvider protection,
    IHostEnvironment environment) : IJiraService
{
    private readonly IDataProtector protector = protection.CreateProtector("NoteValut.Jira.v1");
    private bool AllowLocalHttp => environment.IsDevelopment();

    public async Task<JiraStatusDto> GetStatusAsync(string userId, CancellationToken ct = default) =>
        ToStatus(await FindAsync(userId, ct));

    public async Task<JiraStatusDto> ConnectAsync(string userId, ConnectJiraRequest request, CancellationToken ct = default)
    {
        var site = RemoteSite.Require(request.SiteUrl, "Enter a Jira site address.", AllowLocalHttp);
        var email = (request.Email ?? string.Empty).Trim();
        if (email.Length is < 3 or > 200 || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new ValidationException("Enter the Jira account email.");
        }

        var project = NormalizeProject(request.ProjectKey);
        var row = await FindAsync(userId, ct);
        var token = request.ApiToken?.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiToken))
            {
                throw new ValidationException("Enter a Jira API token.");
            }

            token = Unprotect(row.ProtectedApiToken);
        }
        else if (token.Length is < 8 or > 400)
        {
            throw new ValidationException("Enter a Jira API token.");
        }

        var myself = await SendAsync(site, email, token, HttpMethod.Get, "/rest/api/3/myself", null, ct);
        if (myself.ValueKind == JsonValueKind.Undefined)
        {
            myself = await SendAsync(site, email, token, HttpMethod.Get, "/rest/api/2/myself", null, ct);
        }

        if (myself.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Jira could not be reached.");
        }

        if (row is null)
        {
            row = new JiraConnection { UserId = userId };
            db.JiraConnections.Add(row);
        }

        row.SiteUrl = site.GetLeftPart(UriPartial.Authority);
        row.Email = email;
        row.ProtectedApiToken = protector.Protect(token);
        row.DisplayName = ReadString(myself, "displayName") ?? ReadString(myself, "name") ?? email;
        row.AccountId = ReadString(myself, "accountId") ?? ReadString(myself, "key");
        row.ProjectKey = project;
        row.ConnectedAt = DateTimeOffset.UtcNow;
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        cache.Remove(IssueKey(userId));
        return ToStatus(row);
    }

    public async Task DisconnectAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row is not null)
        {
            db.JiraConnections.Remove(row);
            await db.SaveChangesAsync(ct);
        }

        cache.Remove(IssueKey(userId));
    }

    public async Task<IReadOnlyList<JiraIssueDto>> ListIssuesAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiToken))
        {
            return [];
        }

        if (cache.TryGetValue(IssueKey(userId), out IReadOnlyList<JiraIssueDto>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var issues = await FetchIssuesAsync(row, ct);
            cache.Set(IssueKey(userId), issues, TimeSpan.FromMinutes(2));
            row.LastSyncAt = DateTimeOffset.UtcNow;
            row.LastError = null;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return issues;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            row.LastError = Friendly(ex);
            await db.SaveChangesAsync(ct);
            throw;
        }
    }

    public async Task<JiraStatusDto> SyncAsync(string userId, CancellationToken ct = default)
    {
        cache.Remove(IssueKey(userId));
        await ListIssuesAsync(userId, ct);
        return await GetStatusAsync(userId, ct);
    }

    public async Task<TaskDto> ImportAsync(string userId, string issueKey, CancellationToken ct = default)
    {
        var key = (issueKey ?? string.Empty).Trim().ToUpperInvariant();
        if (!Regex.IsMatch(key, @"^[A-Z][A-Z0-9]+-\d+$"))
        {
            throw new ValidationException("That Jira issue key is not valid.");
        }

        var row = await RequireConnectedAsync(userId, ct);
        var site = RemoteSite.Recheck(row.SiteUrl, "Enter a Jira site address.", AllowLocalHttp);
        var token = Unprotect(row.ProtectedApiToken);
        var payload = await SendAsync(site, row.Email, token, HttpMethod.Get, $"/rest/api/3/issue/{Uri.EscapeDataString(key)}", null, ct);
        if (payload.ValueKind == JsonValueKind.Undefined)
        {
            payload = await SendAsync(site, row.Email, token, HttpMethod.Get, $"/rest/api/2/issue/{Uri.EscapeDataString(key)}", null, ct);
        }

        var issue = MapIssue(payload, row.SiteUrl);
        var existing = await db.Tasks.AsNoTracking()
            .AnyAsync(task => task.UserId == userId && task.Title.StartsWith("[" + issue.Key + "]"), ct);
        if (existing)
        {
            throw new ValidationException("That Jira issue is already a task.");
        }

        var title = PlainText.Clip($"[{issue.Key}] {issue.Title}", 200);
        var description = issue.Description is null ? issue.Url : PlainText.Clip(issue.Description + "\n\n" + issue.Url, 4000);
        return await tasks.CreateAsync(userId, new CreateTaskRequest(
            title,
            description,
            issue.DueDate,
            MapPriority(issue.Priority),
            null,
            ["Jira"]), ct);
    }

    private async Task<IReadOnlyList<JiraIssueDto>> FetchIssuesAsync(JiraConnection row, CancellationToken ct)
    {
        var site = RemoteSite.Recheck(row.SiteUrl, "Enter a Jira site address.", AllowLocalHttp);
        var token = Unprotect(row.ProtectedApiToken);
        var jql = string.IsNullOrWhiteSpace(row.ProjectKey)
            ? "assignee = currentUser() AND resolution = Unresolved ORDER BY updated DESC"
            : $"project = {row.ProjectKey} AND assignee = currentUser() AND resolution = Unresolved ORDER BY updated DESC";

        var body = JsonSerializer.Serialize(new
        {
            jql,
            maxResults = 40,
            fields = new[] { "summary", "status", "priority", "duedate", "project", "issuetype", "description" }
        });

        JsonElement payload;
        try
        {
            payload = await SendAsync(site, row.Email, token, HttpMethod.Post, "/rest/api/3/search/jql", body, ct);
        }
        catch (InvalidOperationException)
        {
            payload = default;
        }

        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("issues", out _))
        {
            var query = "/rest/api/2/search?maxResults=40&fields=summary,status,priority,duedate,project,issuetype,description&jql="
                + Uri.EscapeDataString(jql);
            payload = await SendAsync(site, row.Email, token, HttpMethod.Get, query, null, ct);
        }

        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("issues", out var issues) || issues.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Jira could not be reached.");
        }

        return issues.EnumerateArray().Select(item => MapIssue(item, row.SiteUrl)).Where(item => item.Key.Length > 0).ToList();
    }

    private async Task<JsonElement> SendAsync(Uri site, string email, string token, HttpMethod method, string path, string? json, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, RemoteSite.Combine(site, path));
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(email + ":" + token));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await Client().SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("Jira could not be reached.");
        }

        using (response)
        {
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                throw new ValidationException("Jira refused the email or API token.");
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return default;
            }

            if ((int)response.StatusCode is >= 300 and < 400 || !response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Jira could not be reached.");
            }

            var text = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text))
            {
                return default;
            }

            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
    }

    private static JiraIssueDto MapIssue(JsonElement issue, string siteUrl)
    {
        var fields = issue.TryGetProperty("fields", out var value) ? value : default;
        var key = ReadString(issue, "key") ?? string.Empty;
        var title = ReadString(fields, "summary") ?? key;
        var status = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("status", out var statusNode)
            ? ReadString(statusNode, "name") ?? ""
            : "";
        var category = fields.ValueKind == JsonValueKind.Object
            && fields.TryGetProperty("status", out var statusAgain)
            && statusAgain.TryGetProperty("statusCategory", out var categoryNode)
            ? ReadString(categoryNode, "key") ?? "new"
            : "new";
        var priority = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("priority", out var priorityNode)
            ? ReadString(priorityNode, "name")
            : null;
        DateOnly? due = null;
        if (fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("duedate", out var dueNode) && dueNode.ValueKind == JsonValueKind.String
            && DateOnly.TryParse(dueNode.GetString(), out var parsed))
        {
            due = parsed;
        }

        var project = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("project", out var projectNode)
            ? ReadString(projectNode, "key") ?? ReadString(projectNode, "name") ?? ""
            : "";
        var type = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("issuetype", out var typeNode)
            ? ReadString(typeNode, "name") ?? ""
            : "";
        string? description = null;
        if (fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("description", out var descriptionNode))
        {
            description = descriptionNode.ValueKind == JsonValueKind.String
                ? descriptionNode.GetString()
                : PlainText.FromAdf(descriptionNode);
            if (string.IsNullOrWhiteSpace(description))
            {
                description = null;
            }
            else
            {
                description = PlainText.Clip(description, 2000);
            }
        }

        return new JiraIssueDto(
            ReadString(issue, "id") ?? key,
            key,
            title,
            status,
            category,
            priority,
            due,
            project,
            type,
            siteUrl.TrimEnd('/') + "/browse/" + key,
            description);
    }

    private async Task<JiraConnection?> FindAsync(string userId, CancellationToken ct) =>
        await db.JiraConnections.FirstOrDefaultAsync(item => item.UserId == userId, ct);

    private async Task<JiraConnection> RequireConnectedAsync(string userId, CancellationToken ct)
    {
        var row = await FindAsync(userId, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiToken))
        {
            throw new ValidationException("Connect Jira first.");
        }

        return row;
    }

    private string Unprotect(string value)
    {
        try
        {
            return protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Jira connection expired. Connect it again.");
        }
    }

    private HttpClient Client() => http.CreateClient("Jira");

    private static string? NormalizeProject(string? value)
    {
        var project = value?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(project))
        {
            return null;
        }

        if (!Regex.IsMatch(project, @"^[A-Z][A-Z0-9]{1,20}$"))
        {
            throw new ValidationException("Jira project key is not valid.");
        }

        return project;
    }

    private static TaskPriority MapPriority(string? name) => name?.ToLowerInvariant() switch
    {
        "highest" or "high" or "blocker" or "critical" => TaskPriority.High,
        "lowest" or "low" or "minor" or "trivial" => TaskPriority.Low,
        _ => TaskPriority.Medium
    };

    private static JiraStatusDto ToStatus(JiraConnection? row) =>
        new(
            row is not null && !string.IsNullOrWhiteSpace(row.ProtectedApiToken),
            row?.SiteUrl,
            row?.Email,
            row?.DisplayName,
            row?.ProjectKey,
            row?.ConnectedAt,
            row?.LastSyncAt,
            row?.LastError);

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidOperationException or ValidationException => ex.Message,
        _ => "Jira could not be reached."
    };

    private static string? ReadString(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string IssueKey(string userId) => "jira-issues:" + userId;
}
