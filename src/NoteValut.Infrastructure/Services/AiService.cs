using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class AiService(
    NoteValutDbContext db,
    IHttpClientFactory http,
    INoteService notes,
    ITaskService tasks,
    IEventService events,
    IDataProtectionProvider protection,
    IHostEnvironment environment) : IAiService
{
    private static readonly HashSet<string> Actions = ["chat", "summarize", "rewrite", "continue", "tasks"];
    private readonly IDataProtector protector = protection.CreateProtector("NoteValut.Ai.v1");
    private bool AllowLocalHttp => environment.IsDevelopment();

    public async Task<AiStatusDto> GetStatusAsync(string userId, CancellationToken ct = default) =>
        ToStatus(await FindAsync(userId, ct));

    public async Task<AiStatusDto> SaveAsync(string userId, SaveAiRequest request, CancellationToken ct = default)
    {
        var site = RemoteSite.Require(
            string.IsNullOrWhiteSpace(request.BaseUrl) ? "https://api.openai.com/v1" : request.BaseUrl,
            "Enter an AI API address.",
            allowLocalHttp: AllowLocalHttp);
        var model = (request.Model ?? string.Empty).Trim();
        if (model.Length is < 1 or > 80)
        {
            throw new ValidationException("Enter an AI model name.");
        }

        var row = await FindAsync(userId, ct);
        var key = request.ApiKey?.Trim();
        var local = site.IsLoopback;
        if (string.IsNullOrWhiteSpace(key))
        {
            if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiKey))
            {
                if (!local)
                {
                    throw new ValidationException("Enter an AI API key.");
                }

                key = "local";
            }
            else
            {
                key = Unprotect(row.ProtectedApiKey);
            }
        }
        else if (key.Length is < 8 or > 400)
        {
            throw new ValidationException("Enter an AI API key.");
        }

        await ProbeAsync(site, model, key, ct);

        if (row is null)
        {
            row = new AiConnection { UserId = userId };
            db.AiConnections.Add(row);
        }

        row.BaseUrl = site.ToString().TrimEnd('/');
        row.Model = model;
        row.ProtectedApiKey = protector.Protect(key);
        row.ConnectedAt = DateTimeOffset.UtcNow;
        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return ToStatus(row);
    }

    public async Task DisconnectAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row is not null)
        {
            db.AiConnections.Remove(row);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<AiAskDto> AskAsync(string userId, AiAskRequest request, CancellationToken ct = default)
    {
        var action = (request.Action ?? "chat").Trim().ToLowerInvariant();
        if (!Actions.Contains(action))
        {
            throw new ValidationException("That AI action is not valid.");
        }

        var prompt = (request.Prompt ?? string.Empty).Trim();
        if (action == "chat" && prompt.Length is < 1 or > 4000)
        {
            throw new ValidationException("Write a question for the assistant.");
        }

        if (prompt.Length > 4000)
        {
            throw new ValidationException("The AI prompt can be at most 4000 characters.");
        }

        var row = await RequireConnectedAsync(userId, ct);
        var language = request.Language == "sk" ? "Slovak" : "English";
        var context = PlainText.Clip(PlainText.FromHtml(request.Context), 12000);
        if (action == "chat")
        {
            context = await VaultContextAsync(userId, context, ct);
        }

        var text = await CompleteAsync(row, action, prompt, context, language, ct);
        row.LastError = null;
        await db.SaveChangesAsync(ct);
        return new AiAskDto(text, ToHtml(text));
    }

    private async Task ProbeAsync(Uri site, string model, string key, CancellationToken ct)
    {
        try
        {
            await CompleteRawAsync(site, model, key, "Reply with the single word OK.", "ping", ct);
        }
        catch (ValidationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(Friendly(ex));
        }
    }

    private async Task<string> CompleteAsync(AiConnection row, string action, string prompt, string context, string language, CancellationToken ct)
    {
        var system = action switch
        {
            "summarize" => $"Summarize the note in {language}. Keep 4 to 8 sentences. Return only the summary.",
            "rewrite" => $"Rewrite the note more clearly in {language}. Keep the meaning. Return only the rewritten note.",
            "continue" => $"Continue the note in {language} with one useful paragraph. Return only the new paragraph.",
            "tasks" => $"Extract actionable tasks from the note. Write one task per line in {language}. No numbering.",
            _ => $"You are the Note-Valut assistant. Answer in {language}. Use the vault context when it helps. Be concise."
        };

        var user = action == "chat"
            ? $"Vault context:\n{context}\n\nQuestion:\n{prompt}"
            : string.IsNullOrWhiteSpace(prompt)
                ? $"Note:\n{context}"
                : $"Instruction:\n{prompt}\n\nNote:\n{context}";

        if (string.IsNullOrWhiteSpace(context) && action != "chat")
        {
            throw new ValidationException("This page has no text for the assistant.");
        }

        try
        {
            var site = RemoteSite.Recheck(row.BaseUrl, "Enter an AI API address.", AllowLocalHttp);
            return await CompleteRawAsync(site, row.Model, Unprotect(row.ProtectedApiKey), system, user, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            row.LastError = Friendly(ex);
            await db.SaveChangesAsync(ct);
            throw new InvalidOperationException(row.LastError);
        }
    }

    private async Task<string> CompleteRawAsync(Uri site, string model, string key, string system, string user, CancellationToken ct)
    {
        var url = site.ToString().TrimEnd('/') + "/chat/completions";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (!string.Equals(key, "local", StringComparison.Ordinal))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            model,
            temperature = 0.3,
            messages = new[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user }
            }
        }), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await Client().SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("AI could not be reached.");
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                throw new ValidationException("The AI API key was refused.");
            }

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                throw new InvalidOperationException("AI could not be reached.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("AI could not be reached.");
            }

            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
            if (string.IsNullOrWhiteSpace(content))
            {
                throw new InvalidOperationException("The assistant returned an empty answer.");
            }

            return content.Trim();
        }
    }

    private async Task<string> VaultContextAsync(string userId, string extra, CancellationToken ct)
    {
        var openTasks = await tasks.ListAsync(userId, new TaskQuery { Page = 1, PageSize = 12 }, ct);
        var pages = await notes.ListAsync(userId, new NoteQuery(), ct);
        var start = DateTimeOffset.Now.Date;
        var agenda = await events.ListRangeAsync(userId, new EventRangeQuery
        {
            From = start,
            To = start.AddDays(2)
        }, ct);

        var builder = new StringBuilder();
        builder.AppendLine("Open tasks:");
        foreach (var task in openTasks.Items.Where(item => item.Status != Domain.Enums.WorkStatus.Done).Take(12))
        {
            builder.Append("- ").Append(task.Title).Append(" (").Append(task.Status).AppendLine(")");
        }

        builder.AppendLine("Recent pages:");
        foreach (var page in pages.OrderByDescending(item => item.UpdatedAt).Take(8))
        {
            builder.Append("- ").Append(page.Title);
            if (!string.IsNullOrWhiteSpace(page.Preview))
            {
                builder.Append(": ").Append(PlainText.Clip(page.Preview, 160));
            }

            builder.AppendLine();
        }

        builder.AppendLine("Events:");
        foreach (var item in agenda.Take(8))
        {
            builder.Append("- ").Append(item.Title).Append(" @ ").Append(item.Start.ToString("g")).AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(extra))
        {
            builder.AppendLine(extra);
        }

        return PlainText.Clip(builder.ToString(), 12000);
    }

    private async Task<AiConnection?> FindAsync(string userId, CancellationToken ct) =>
        await db.AiConnections.FirstOrDefaultAsync(item => item.UserId == userId, ct);

    private async Task<AiConnection> RequireConnectedAsync(string userId, CancellationToken ct)
    {
        var row = await FindAsync(userId, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.ProtectedApiKey))
        {
            throw new ValidationException("Connect an AI provider first.");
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
            throw new InvalidOperationException("AI connection expired. Connect it again.");
        }
    }

    private HttpClient Client() => http.CreateClient("Ai");

    private static AiStatusDto ToStatus(AiConnection? row) =>
        new(
            row is not null && !string.IsNullOrWhiteSpace(row.ProtectedApiKey),
            row?.BaseUrl ?? "https://api.openai.com/v1",
            row?.Model ?? "gpt-4o-mini",
            row?.ConnectedAt,
            row?.LastError);

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidOperationException or ValidationException => ex.Message,
        JsonException or KeyNotFoundException or InvalidOperationException => "The assistant returned an empty answer.",
        _ => "AI could not be reached."
    };

    internal static string ToHtml(string text)
    {
        var blocks = Regex.Split(text.Replace("\r\n", "\n"), @"\n{2,}");
        var builder = new StringBuilder();
        foreach (var block in blocks)
        {
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length == 0)
            {
                continue;
            }

            if (lines.All(line => line.StartsWith("- ") || line.StartsWith("* ")))
            {
                builder.Append("<ul>");
                foreach (var line in lines)
                {
                    builder.Append("<li>").Append(System.Net.WebUtility.HtmlEncode(line[2..])).Append("</li>");
                }

                builder.Append("</ul>");
                continue;
            }

            builder.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(string.Join(" ", lines))).Append("</p>");
        }

        return builder.Length == 0 ? "<p></p>" : builder.ToString();
    }
}
