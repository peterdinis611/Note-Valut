using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NoteValut.Application.Abstractions;
using NoteValut.Logs;

namespace NoteValut.Infrastructure.Email;

public sealed class AppAlertSink : IAppAlertSink, IDisposable
{
    private static readonly HashSet<string> StatusPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "/500", "/Error", "/401", "/403", "/404", "/not-found"
    };

    private readonly Channel<AppLogEntry> queue = Channel.CreateBounded<AppLogEntry>(new BoundedChannelOptions(64)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = false
    });

    private readonly ConcurrentDictionary<string, DateTimeOffset> recent = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory scopes;
    private readonly IOptions<EmailOptions> options;
    private readonly IHostEnvironment environment;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private readonly object burstGate = new();
    private readonly Queue<DateTimeOffset> burst = new();
    private int disposed;

    public AppAlertSink(
        IServiceScopeFactory scopes,
        IOptions<EmailOptions> options,
        IHostEnvironment environment)
    {
        this.scopes = scopes;
        this.options = options;
        this.environment = environment;
        loop = Task.Run(ProcessAsync);
    }

    public void Consider(AppLogEntry entry)
    {
        if (!options.Value.AlertEnabled || !IsAlert(entry) || !TryClaim(entry))
        {
            return;
        }

        queue.Writer.TryWrite(entry);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        queue.Writer.TryComplete();
        stop.Cancel();
        try
        {
            loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
        }

        stop.Dispose();
    }

    private async Task ProcessAsync()
    {
        try
        {
            await foreach (var entry in queue.Reader.ReadAllAsync(stop.Token))
            {
                await SendAsync(entry, stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SendAsync(AppLogEntry entry, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var recipients = await RecipientsAsync(scope.ServiceProvider, ct);
            if (recipients.Count == 0)
            {
                return;
            }

            var email = scope.ServiceProvider.GetRequiredService<IAppEmailSender>();
            var copy = Compose(entry);
            foreach (var to in recipients)
            {
                await email.SendAsync(new AppEmailMessage(to, copy.Subject, copy.Html, copy.Text), ct);
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // A failed alert mail must not write another Error log and start a loop.
        }
    }

    private async Task<IReadOnlyList<string>> RecipientsAsync(IServiceProvider services, CancellationToken ct)
    {
        var configured = Split(options.Value.AlertTo);
        if (configured.Count > 0)
        {
            return configured;
        }

        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in services.GetServices<IAlertRecipientSource>())
        {
            foreach (var address in await source.ListAsync(ct))
            {
                if (LooksLikeEmail(address))
                {
                    found.Add(address.Trim());
                }
            }
        }

        return found.ToList();
    }

    private (string Subject, string Html, string Text) Compose(AppLogEntry entry)
    {
        var app = string.IsNullOrWhiteSpace(environment.ApplicationName) ? "Note-Valut" : environment.ApplicationName;
        var headline = Trim(entry.Message, 120);
        var subject = $"Note-Valut alert: {headline}";
        var when = entry.At.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var logs = LogsLink();
        var text =
            $"""
            V aplikácii {app} vznikol alert.

            Čas: {when}
            Úroveň: {entry.Level}
            Zdroj: {entry.Category}
            Správa: {entry.Message}
            Cesta: {entry.Path ?? "-"}
            Stav: {entry.Status?.ToString() ?? "-"}
            {(string.IsNullOrWhiteSpace(logs) ? "" : $"Logy: {logs}\n")}
            {Trim(entry.Exception, 1500)}
            """;
        var html =
            $"""
            <p>V aplikácii <strong>{WebUtility.HtmlEncode(app)}</strong> vznikol alert.</p>
            <ul>
              <li>Čas: {WebUtility.HtmlEncode(when)}</li>
              <li>Úroveň: {WebUtility.HtmlEncode(entry.Level)}</li>
              <li>Zdroj: {WebUtility.HtmlEncode(entry.Category)}</li>
              <li>Správa: {WebUtility.HtmlEncode(entry.Message)}</li>
              <li>Cesta: {WebUtility.HtmlEncode(entry.Path ?? "-")}</li>
              <li>Stav: {WebUtility.HtmlEncode(entry.Status?.ToString() ?? "-")}</li>
            </ul>
            {(string.IsNullOrWhiteSpace(logs) ? "" : $"<p><a href=\"{WebUtility.HtmlEncode(logs)}\">Otvoriť logy</a></p>")}
            {(string.IsNullOrWhiteSpace(entry.Exception) ? "" : $"<pre>{WebUtility.HtmlEncode(Trim(entry.Exception, 1500))}</pre>")}
            """;
        return (subject, html, text);
    }

    private string LogsLink()
    {
        var root = options.Value.PublicBaseUrl?.Trim().TrimEnd('/');
        return string.IsNullOrWhiteSpace(root) ? "" : root + "/logs";
    }

    private bool TryClaim(AppLogEntry entry)
    {
        var now = DateTimeOffset.UtcNow;
        var cooldown = TimeSpan.FromMinutes(Math.Clamp(options.Value.AlertCooldownMinutes, 1, 24 * 60));
        var key = Fingerprint(entry);
        if (recent.TryGetValue(key, out var last) && now - last < cooldown)
        {
            return false;
        }

        recent[key] = now;
        foreach (var pair in recent)
        {
            if (now - pair.Value >= cooldown)
            {
                recent.TryRemove(pair.Key, out _);
            }
        }

        lock (burstGate)
        {
            while (burst.Count > 0 && now - burst.Peek() > TimeSpan.FromMinutes(10))
            {
                burst.Dequeue();
            }

            if (burst.Count >= 8)
            {
                return false;
            }

            burst.Enqueue(now);
            return true;
        }
    }

    private static bool IsAlert(AppLogEntry entry)
    {
        if (entry.Level is not ("Error" or "Critical"))
        {
            return false;
        }

        if (entry.Category.StartsWith("NoteValut.Alerts", StringComparison.Ordinal)
            || entry.Category.StartsWith("NoteValut.Logs", StringComparison.Ordinal))
        {
            return false;
        }

        var path = entry.Path ?? "";
        return !StatusPages.Contains(path);
    }

    private static string Fingerprint(AppLogEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.Exception))
        {
            var line = entry.Exception.Split('\n', 2)[0].Trim();
            return "ex|" + Trim(line, 240);
        }

        return $"{entry.Level}|{entry.Category}|{Trim(entry.Message, 240)}|{entry.Path}";
    }

    private static List<string> Split(string? value) =>
        (value ?? "")
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(LooksLikeEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool LooksLikeEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains('@') && value.Length <= 256;

    private static string Trim(string? value, int max)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max];
    }
}
