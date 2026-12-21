using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class GoogleCalendarService(
    NoteValutDbContext db,
    IHttpClientFactory http,
    IMemoryCache cache,
    IDataProtectionProvider protection) : IGoogleCalendarService
{
    private const string Scope = "openid email https://www.googleapis.com/auth/calendar.readonly";
    private readonly IDataProtector protector = protection.CreateProtector("NoteValut.GoogleCalendar.v1");

    public async Task<GoogleCalendarStatusDto> GetStatusAsync(string userId, string redirectUri, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        IReadOnlyList<GoogleCalendarChoiceDto> calendars = [];
        if (row is not null && IsConnected(row))
        {
            try
            {
                calendars = await ListCalendarsAsync(row, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                row.LastError = Friendly(ex);
                await db.SaveChangesAsync(ct);
            }
        }

        return ToStatus(row, redirectUri, calendars);
    }

    public async Task<GoogleCalendarStatusDto> SaveCredentialsAsync(string userId, string redirectUri, SaveGoogleCalendarRequest request, CancellationToken ct = default)
    {
        var clientId = (request.ClientId ?? string.Empty).Trim();
        if (clientId.Length is < 8 or > 200)
        {
            throw new ValidationException("Google Calendar client ID is required.");
        }

        var row = await FindAsync(userId, ct);
        var secret = request.ClientSecret?.Trim();
        if (string.IsNullOrWhiteSpace(secret))
        {
            if (row is null || string.IsNullOrWhiteSpace(row.ProtectedClientSecret))
            {
                throw new ValidationException("Google Calendar client secret is required.");
            }
        }
        else if (secret.Length is < 8 or > 200)
        {
            throw new ValidationException("Google Calendar client secret is required.");
        }

        if (row is null)
        {
            row = new GoogleCalendarConnection { UserId = userId };
            db.GoogleCalendarConnections.Add(row);
        }

        var credentialsChanged = !string.Equals(row.ClientId, clientId, StringComparison.Ordinal)
            || !string.IsNullOrWhiteSpace(secret);
        row.ClientId = clientId;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            row.ProtectedClientSecret = protector.Protect(secret);
        }

        if (credentialsChanged && IsConnected(row))
        {
            ClearTokens(row);
        }

        row.LastError = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        Forget(userId);
        return await GetStatusAsync(userId, redirectUri, ct);
    }

    public async Task<string> CreateAuthorizationUrlAsync(string userId, string redirectUri, CancellationToken ct = default)
    {
        var row = await RequireCredentialsAsync(userId, ct);
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        cache.Set(StateKey(state), new PendingAuth(userId, redirectUri), TimeSpan.FromMinutes(10));
        var query = new Dictionary<string, string>
        {
            ["client_id"] = row.ClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = Scope,
            ["access_type"] = "offline",
            ["prompt"] = "consent",
            ["state"] = state,
            ["include_granted_scopes"] = "true"
        };
        return "https://accounts.google.com/o/oauth2/v2/auth?" + string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }

    public async Task CompleteAuthorizationAsync(string userId, string code, string state, string redirectUri, CancellationToken ct = default)
    {
        if (!cache.TryGetValue(StateKey(state), out PendingAuth? pending) || pending is null || pending.UserId != userId)
        {
            throw new ValidationException("Google Calendar connection was refused.");
        }

        cache.Remove(StateKey(state));
        if (!string.Equals(pending.RedirectUri, redirectUri, StringComparison.Ordinal))
        {
            throw new ValidationException("Google Calendar connection was refused.");
        }

        var row = await RequireCredentialsAsync(userId, ct);
        var secret = Unprotect(row.ProtectedClientSecret);
        using var response = await Client().PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = row.ClientId,
            ["client_secret"] = secret,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code"
        }), ct);
        var payload = await ReadJsonAsync(response, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Google Calendar connection was refused.");
        }

        var access = payload.GetProperty("access_token").GetString();
        var refresh = payload.TryGetProperty("refresh_token", out var refreshNode) ? refreshNode.GetString() : null;
        if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh))
        {
            throw new InvalidOperationException("Google Calendar connection was refused.");
        }

        row.ProtectedAccessToken = protector.Protect(access);
        row.ProtectedRefreshToken = protector.Protect(refresh);
        row.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(ReadExpires(payload));
        row.AccountEmail = await ReadEmailAsync(access, payload, ct);
        row.ConnectedAt = DateTimeOffset.UtcNow;
        row.CalendarIds = "[\"primary\"]";
        row.LastError = null;
        row.LastSyncAt = DateTimeOffset.UtcNow;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        Forget(userId);
    }

    public async Task<GoogleCalendarStatusDto> SaveCalendarsAsync(string userId, string redirectUri, SaveGoogleCalendarsRequest request, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        var ids = (request.CalendarIds ?? [])
            .Select(id => id.Trim())
            .Where(id => id.Length is > 0 and <= 180)
            .Distinct(StringComparer.Ordinal)
            .Take(8)
            .ToList();
        if (ids.Count == 0)
        {
            throw new ValidationException("Choose at least one Google calendar.");
        }

        row.CalendarIds = JsonSerializer.Serialize(ids);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.LastError = null;
        await db.SaveChangesAsync(ct);
        Forget(userId);
        return await GetStatusAsync(userId, redirectUri, ct);
    }

    public async Task<GoogleCalendarStatusDto> SyncAsync(string userId, string redirectUri, CancellationToken ct = default)
    {
        var row = await RequireConnectedAsync(userId, ct);
        Forget(userId);
        var from = DateTimeOffset.UtcNow.AddDays(-1);
        await ListEventsAsync(userId, from, from.AddDays(8), ct);
        row = await RequireConnectedAsync(userId, ct);
        row.LastSyncAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetStatusAsync(userId, redirectUri, ct);
    }

    public async Task DisconnectAsync(string userId, CancellationToken ct = default)
    {
        var row = await FindAsync(userId, ct);
        if (row is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(row.ProtectedRefreshToken))
        {
            try
            {
                var token = Unprotect(row.ProtectedRefreshToken);
                await Client().PostAsync("https://oauth2.googleapis.com/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = token
                }), ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Local disconnect still proceeds if Google cannot be reached.
            }
        }

        db.GoogleCalendarConnections.Remove(row);
        await db.SaveChangesAsync(ct);
        Forget(userId);
    }

    public async Task<IReadOnlyList<EventDto>> ListEventsAsync(string userId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        var row = await db.GoogleCalendarConnections.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId, ct);
        if (row is null || !IsConnected(row))
        {
            return [];
        }

        var key = EventKey(userId, from, to);
        if (cache.TryGetValue(key, out IReadOnlyList<EventDto>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var tracked = await RequireConnectedAsync(userId, ct);
            var token = await AccessTokenAsync(tracked, ct);
            var calendars = ReadIds(tracked.CalendarIds);
            var events = new List<EventDto>();
            foreach (var calendarId in calendars)
            {
                events.AddRange(await FetchCalendarAsync(token, calendarId, from, to, ct));
            }

            tracked.LastError = null;
            tracked.LastSyncAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            var result = events.OrderBy(item => item.Start).ToList();
            cache.Set(key, (IReadOnlyList<EventDto>)result, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2),
                ExpirationTokens = { new Microsoft.Extensions.Primitives.CancellationChangeToken(ChangeToken(userId).Token) }
            });
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var tracked = await FindAsync(userId, ct);
            if (tracked is not null)
            {
                tracked.LastError = Friendly(ex);
                await db.SaveChangesAsync(ct);
            }

            throw;
        }
    }

    private async Task<List<EventDto>> FetchCalendarAsync(string token, string calendarId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var events = new List<EventDto>();
        string? page = null;
        for (var i = 0; i < 4; i++)
        {
            var url = "https://www.googleapis.com/calendar/v3/calendars/" + Uri.EscapeDataString(calendarId)
                + "/events?singleEvents=true&orderBy=startTime&maxResults=250"
                + "&timeMin=" + Uri.EscapeDataString(from.UtcDateTime.ToString("o"))
                + "&timeMax=" + Uri.EscapeDataString(to.UtcDateTime.ToString("o"));
            if (!string.IsNullOrWhiteSpace(page))
            {
                url += "&pageToken=" + Uri.EscapeDataString(page);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await Client().SendAsync(request, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                throw new InvalidOperationException("Google Calendar sign-in expired. Connect it again.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Google Calendar could not be reached.");
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("items", out var items))
            {
                foreach (var item in items.EnumerateArray())
                {
                    var mapped = MapEvent(calendarId, item);
                    if (mapped is not null)
                    {
                        events.Add(mapped);
                    }
                }
            }

            page = doc.RootElement.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
            if (string.IsNullOrWhiteSpace(page))
            {
                break;
            }
        }

        return events;
    }

    private static EventDto? MapEvent(string calendarId, JsonElement item)
    {
        if (item.TryGetProperty("status", out var status) && status.GetString() == "cancelled")
        {
            return null;
        }

        var id = item.TryGetProperty("id", out var idNode) ? idNode.GetString() : null;
        if (string.IsNullOrWhiteSpace(id) || !item.TryGetProperty("start", out var startNode))
        {
            return null;
        }

        var allDay = startNode.TryGetProperty("date", out _);
        if (!TryReadInstant(startNode, allDay, out var start))
        {
            return null;
        }

        DateTimeOffset end;
        if (item.TryGetProperty("end", out var endNode) && TryReadInstant(endNode, allDay, out var parsedEnd) && parsedEnd > start)
        {
            end = parsedEnd;
        }
        else
        {
            end = allDay ? start.AddDays(1) : start.AddHours(1);
        }

        var title = item.TryGetProperty("summary", out var summary) ? summary.GetString() : null;
        var description = item.TryGetProperty("description", out var notes) ? notes.GetString() : null;
        var link = item.TryGetProperty("htmlLink", out var href) ? href.GetString() : null;
        if (!string.IsNullOrWhiteSpace(link) && !link.StartsWith("https://www.google.com/calendar/", StringComparison.OrdinalIgnoreCase)
            && !link.StartsWith("https://calendar.google.com/", StringComparison.OrdinalIgnoreCase))
        {
            link = null;
        }

        return new EventDto(
            StableId(calendarId, id),
            string.IsNullOrWhiteSpace(title) ? "Google Calendar" : title.Trim(),
            start,
            end,
            string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            null,
            null,
            [],
            "google",
            link,
            allDay);
    }

    private static bool TryReadInstant(JsonElement node, bool allDay, out DateTimeOffset value)
    {
        value = default;
        if (allDay)
        {
            var date = node.TryGetProperty("date", out var dateNode) ? dateNode.GetString() : null;
            if (!DateOnly.TryParse(date, out var day))
            {
                return false;
            }

            value = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue)));
            return true;
        }

        var raw = node.TryGetProperty("dateTime", out var timeNode) ? timeNode.GetString() : null;
        return DateTimeOffset.TryParse(raw, out value);
    }

    private async Task<IReadOnlyList<GoogleCalendarChoiceDto>> ListCalendarsAsync(GoogleCalendarConnection row, CancellationToken ct)
    {
        var tracked = await RequireConnectedAsync(row.UserId, ct);
        var token = await AccessTokenAsync(tracked, ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/calendar/v3/users/me/calendarList?minAccessRole=reader&maxResults=50");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Client().SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Google Calendar could not be reached.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var selected = new HashSet<string>(ReadIds(tracked.CalendarIds), StringComparer.Ordinal);
        var calendars = new List<GoogleCalendarChoiceDto>();
        if (doc.RootElement.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idNode) ? idNode.GetString() : null;
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var name = item.TryGetProperty("summary", out var summary) ? summary.GetString() : id;
                var primary = item.TryGetProperty("primary", out var primaryNode) && primaryNode.ValueKind == JsonValueKind.True;
                calendars.Add(new GoogleCalendarChoiceDto(id, string.IsNullOrWhiteSpace(name) ? id : name, selected.Contains(id) || (primary && selected.Contains("primary")), primary));
            }
        }

        return calendars;
    }

    private async Task<string> AccessTokenAsync(GoogleCalendarConnection row, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(row.ProtectedAccessToken)
            && row.AccessTokenExpiresAt is { } expires
            && expires > DateTimeOffset.UtcNow.AddMinutes(1))
        {
            return Unprotect(row.ProtectedAccessToken);
        }

        if (string.IsNullOrWhiteSpace(row.ProtectedRefreshToken))
        {
            throw new InvalidOperationException("Google Calendar sign-in expired. Connect it again.");
        }

        using var response = await Client().PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = row.ClientId,
            ["client_secret"] = Unprotect(row.ProtectedClientSecret),
            ["refresh_token"] = Unprotect(row.ProtectedRefreshToken),
            ["grant_type"] = "refresh_token"
        }), ct);
        var payload = await ReadJsonAsync(response, ct);
        if (!response.IsSuccessStatusCode || !payload.TryGetProperty("access_token", out var accessNode))
        {
            ClearTokens(row);
            row.LastError = "Google Calendar sign-in expired. Connect it again.";
            await db.SaveChangesAsync(ct);
            throw new InvalidOperationException("Google Calendar sign-in expired. Connect it again.");
        }

        var access = accessNode.GetString() ?? string.Empty;
        row.ProtectedAccessToken = protector.Protect(access);
        row.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(ReadExpires(payload));
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return access;
    }

    private async Task<string?> ReadEmailAsync(string access, JsonElement tokenPayload, CancellationToken ct)
    {
        if (tokenPayload.TryGetProperty("id_token", out var idNode))
        {
            var email = EmailFromIdToken(idNode.GetString());
            if (!string.IsNullOrWhiteSpace(email))
            {
                return email;
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v2/userinfo");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var response = await Client().SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("email", out var emailNode) ? emailNode.GetString() : null;
    }

    private static string? EmailFromIdToken(string? idToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        var parts = idToken.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }

        try
        {
            var json = Encoding.UTF8.GetString(Base64Url(parts[1]));
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("email", out var email) ? email.GetString() : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    private static byte[] Base64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }

    private async Task<GoogleCalendarConnection?> FindAsync(string userId, CancellationToken ct) =>
        await db.GoogleCalendarConnections.FirstOrDefaultAsync(item => item.UserId == userId, ct);

    private async Task<GoogleCalendarConnection> RequireCredentialsAsync(string userId, CancellationToken ct)
    {
        var row = await FindAsync(userId, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.ClientId) || string.IsNullOrWhiteSpace(row.ProtectedClientSecret))
        {
            throw new ValidationException("Save the Google Calendar client before connecting.");
        }

        return row;
    }

    private async Task<GoogleCalendarConnection> RequireConnectedAsync(string userId, CancellationToken ct)
    {
        var row = await RequireCredentialsAsync(userId, ct);
        if (!IsConnected(row))
        {
            throw new ValidationException("Google Calendar sign-in expired. Connect it again.");
        }

        return row;
    }

    private static bool IsConnected(GoogleCalendarConnection row) =>
        !string.IsNullOrWhiteSpace(row.ProtectedRefreshToken);

    private static void ClearTokens(GoogleCalendarConnection row)
    {
        row.ProtectedRefreshToken = null;
        row.ProtectedAccessToken = null;
        row.AccessTokenExpiresAt = null;
        row.AccountEmail = null;
        row.ConnectedAt = null;
    }

    private string Unprotect(string value)
    {
        try
        {
            return protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Google Calendar sign-in expired. Connect it again.");
        }
    }

    private HttpClient Client() => http.CreateClient("GoogleCalendar");

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static int ReadExpires(JsonElement payload) =>
        payload.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var seconds) ? Math.Clamp(seconds, 60, 3600) : 3500;

    private static List<string> ReadIds(string raw)
    {
        try
        {
            var ids = JsonSerializer.Deserialize<List<string>>(raw);
            return ids is { Count: > 0 } ? ids : ["primary"];
        }
        catch (JsonException)
        {
            return ["primary"];
        }
    }

    private static Guid StableId(string calendarId, string eventId)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("gcal:" + calendarId + ":" + eventId));
        return new Guid(hash);
    }

    private static GoogleCalendarStatusDto ToStatus(GoogleCalendarConnection? row, string redirectUri, IReadOnlyList<GoogleCalendarChoiceDto> calendars) =>
        new(
            row is not null && !string.IsNullOrWhiteSpace(row.ClientId) && !string.IsNullOrWhiteSpace(row.ProtectedClientSecret),
            row is not null && IsConnected(row),
            row?.ClientId,
            row?.AccountEmail,
            redirectUri,
            row?.ConnectedAt,
            row?.LastSyncAt,
            row?.LastError,
            calendars);

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidOperationException or ValidationException => ex.Message,
        _ => "Google Calendar could not be reached."
    };

    private void Forget(string userId)
    {
        if (cache.TryGetValue(GateKey(userId), out CancellationTokenSource? gate) && gate is not null)
        {
            gate.Cancel();
            cache.Remove(GateKey(userId));
        }
    }

    private CancellationTokenSource ChangeToken(string userId) =>
        cache.GetOrCreate(GateKey(userId), entry =>
        {
            entry.Priority = CacheItemPriority.NeverRemove;
            return new CancellationTokenSource();
        })!;

    private static string StateKey(string state) => "gcal-state:" + state;
    private static string GateKey(string userId) => "gcal-gate:" + userId;
    private static string EventKey(string userId, DateTimeOffset from, DateTimeOffset to) =>
        $"gcal-events:{userId}:{from.UtcTicks}:{to.UtcTicks}";

    private sealed record PendingAuth(string UserId, string RedirectUri);
}
