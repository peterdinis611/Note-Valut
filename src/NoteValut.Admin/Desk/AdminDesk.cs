using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using NoteValut.Admin.Auth;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Admin.Desk;

public sealed class AdminDesk(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    AdminDirectory operators,
    IAppEmailSender email,
    IConfiguration config,
    IHostEnvironment env,
    ILogger<AdminDesk> logger)
{
    public async Task EnsureAdminAsync(string actorId)
    {
        var actor = await operators.RequireAsync(actorId);
        if (!AdminRoles.IsKnown(actor.Role))
        {
            throw new InvalidOperationException("Only an admin can change the project.");
        }
    }

    public async Task<AdminOverview> OverviewAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var now = DateTimeOffset.UtcNow;
        var people = await users.Users.ToListAsync();
        var locked = people.Count(user => user.LockoutEnd is { } end && end > now);
        var unconfirmed = people.Count(user => !user.EmailConfirmed);
        var admins = 0;
        foreach (var user in people)
        {
            if (VaultRoles.CanManageAccess(await users.GetRolesAsync(user)))
            {
                admins++;
            }
        }

        var notes = await db.Notes.IgnoreQueryFilters().Select(item => item.DeletedAt).ToListAsync();
        var tasks = await db.Tasks.IgnoreQueryFilters().Select(item => item.DeletedAt).ToListAsync();
        var databases = await db.Databases.IgnoreQueryFilters().CountAsync();
        var files = await db.VaultFiles.CountAsync() + await db.NoteFiles.IgnoreQueryFilters().CountAsync();
        var shares = await db.ContentShares.CountAsync();
        var publicLinks = (await db.Notes.IgnoreQueryFilters().Select(item => item.ShareToken).ToListAsync())
            .Count(token => !string.IsNullOrWhiteSpace(token));
        var sessions = await ActiveSessions().CountAsync();
        var integrations = await IntegrationCountAsync();
        var integrationErrors = await IntegrationErrorCountAsync();
        var openTickets = (await db.SupportTickets.AsNoTracking().Select(item => item.Status).ToListAsync())
            .Count(status => status is "open" or "progress" or "waiting");

        return new AdminOverview(
            people.Count,
            admins,
            locked,
            unconfirmed,
            notes.Count(item => item is null),
            notes.Count(item => item is not null),
            tasks.Count(item => item is null),
            databases,
            files,
            shares,
            publicLinks,
            sessions,
            integrations,
            integrationErrors,
            openTickets,
            people.Where(user => !user.EmailConfirmed).Select(Name).Take(6).ToList(),
            people.Where(user => user.LockoutEnd is { } end && end > now).Select(Name).Take(6).ToList());
    }

    public async Task<IReadOnlyList<VaultRow>> VaultsAsync(string actorId, string? search)
    {
        await EnsureAdminAsync(actorId);
        var term = (search ?? "").Trim();
        var people = await users.Users.OrderBy(item => item.Email).ToListAsync();
        var notes = await db.Notes.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var tasks = await db.Tasks.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var events = await db.Events.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var databases = await db.Databases.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var noteFiles = await db.NoteFiles.IgnoreQueryFilters().Select(item => new { item.UserId, item.Size }).ToListAsync();
        var vaultFiles = await db.VaultFiles.Select(item => new { item.UserId, item.Size }).ToListAsync();

        var rows = new List<VaultRow>();
        foreach (var user in people)
        {
            var name = Name(user);
            if (term.Length > 0
                && !name.Contains(term, StringComparison.OrdinalIgnoreCase)
                && !(user.Email ?? "").Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var userNotes = notes.Where(item => item.UserId == user.Id).ToList();
            rows.Add(new VaultRow(
                user.Id,
                name,
                user.Email ?? "",
                userNotes.Count(item => item.DeletedAt is null),
                userNotes.Count(item => item.DeletedAt is not null),
                tasks.Count(item => item.UserId == user.Id && item.DeletedAt is null),
                events.Count(item => item.UserId == user.Id && item.DeletedAt is null),
                databases.Count(item => item.UserId == user.Id && item.DeletedAt is null),
                noteFiles.Count(item => item.UserId == user.Id) + vaultFiles.Count(item => item.UserId == user.Id),
                noteFiles.Where(item => item.UserId == user.Id).Sum(item => item.Size)
                    + vaultFiles.Where(item => item.UserId == user.Id).Sum(item => item.Size)));
        }

        return rows;
    }

    public async Task<IReadOnlyList<UserTableRow>> AccountsAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var now = DateTimeOffset.UtcNow;
        var people = await users.Users.ToListAsync();
        var notes = await db.Notes.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt, item.ShareToken }).ToListAsync();
        var tasks = await db.Tasks.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var databases = await db.Databases.IgnoreQueryFilters().Select(item => new { item.UserId, item.DeletedAt }).ToListAsync();
        var noteFiles = await db.NoteFiles.IgnoreQueryFilters().Select(item => new { item.UserId, item.Size }).ToListAsync();
        var vaultFiles = await db.VaultFiles.Select(item => new { item.UserId, item.Size }).ToListAsync();
        var shares = await db.ContentShares.Select(item => item.OwnerId).ToListAsync();
        var sessions = await ActiveSessions().Select(item => new { item.UserId, item.CreatedAtUtc }).ToListAsync();
        var google = await db.GoogleCalendarConnections.Select(item => item.UserId).ToListAsync();
        var jira = await db.JiraConnections.Select(item => item.UserId).ToListAsync();
        var clockify = await db.ClockifyConnections.Select(item => item.UserId).ToListAsync();
        var ai = await db.AiConnections.Select(item => item.UserId).ToListAsync();

        var rows = new List<UserTableRow>(people.Count);
        foreach (var user in people)
        {
            var roles = await users.GetRolesAsync(user);
            var userNotes = notes.Where(item => item.UserId == user.Id).ToList();
            var connected = new List<string>();
            if (google.Contains(user.Id)) connected.Add("google");
            if (jira.Contains(user.Id)) connected.Add("jira");
            if (clockify.Contains(user.Id)) connected.Add("clockify");
            if (ai.Contains(user.Id)) connected.Add("ai");
            var last = sessions.Where(item => item.UserId == user.Id).Select(item => item.CreatedAtUtc).DefaultIfEmpty().Max();

            rows.Add(new UserTableRow(
                user.Id,
                Name(user),
                user.Email ?? "",
                user.PhoneNumber ?? "",
                roles.ToArray(),
                user.EmailConfirmed,
                user.LockoutEnd is { } end && end > now,
                user.AccessFailedCount,
                user.TwoFactorEnabled,
                user.OnboardingCompleted,
                user.Language,
                user.TimeZoneId,
                user.Theme,
                user.JobTitle,
                user.City,
                user.ReminderEmail,
                userNotes.Count(item => item.DeletedAt is null),
                userNotes.Count(item => item.DeletedAt is not null),
                tasks.Count(item => item.UserId == user.Id && item.DeletedAt is null),
                databases.Count(item => item.UserId == user.Id && item.DeletedAt is null),
                noteFiles.Count(item => item.UserId == user.Id) + vaultFiles.Count(item => item.UserId == user.Id),
                noteFiles.Where(item => item.UserId == user.Id).Sum(item => item.Size)
                    + vaultFiles.Where(item => item.UserId == user.Id).Sum(item => item.Size),
                sessions.Count(item => item.UserId == user.Id),
                shares.Count(item => item == user.Id),
                userNotes.Count(item => !string.IsNullOrWhiteSpace(item.ShareToken)),
                connected,
                last == default ? null : last,
                string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase)));
        }

        return rows;
    }

    public async Task<AccountDetail?> AccountAsync(string actorId, string userId)
    {
        await EnsureAdminAsync(actorId);
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return null;
        }

        var roles = await users.GetRolesAsync(user);
        var vault = (await VaultsAsync(actorId, user.Email)).FirstOrDefault(item => item.UserId == user.Id);
        var sessions = await ActiveSessions().CountAsync(item => item.UserId == user.Id);
        var shares = await db.ContentShares.CountAsync(item => item.OwnerId == user.Id);
        var links = (await db.Notes.IgnoreQueryFilters().Where(item => item.UserId == user.Id).Select(item => item.ShareToken).ToListAsync())
            .Count(token => !string.IsNullOrWhiteSpace(token));
        var connected = await ConnectionsForAsync(user.Id);

        return new AccountDetail(
            user.Id,
            Name(user),
            user.Email ?? "",
            roles.ToArray(),
            user.EmailConfirmed,
            user.LockoutEnd is { } end && end > DateTimeOffset.UtcNow,
            user.AccessFailedCount,
            user.LockoutEnd,
            user.OnboardingCompleted,
            user.Language,
            user.TimeZoneId,
            string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase),
            vault ?? new VaultRow(user.Id, Name(user), user.Email ?? "", 0, 0, 0, 0, 0, 0, 0),
            sessions,
            shares,
            links,
            connected);
    }

    public async Task<IReadOnlyList<ShareRow>> SharesAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var people = await users.Users.ToDictionaryAsync(item => item.Id, Name);
        var notes = await db.Notes.IgnoreQueryFilters().Select(item => new { item.Id, item.Title }).ToDictionaryAsync(item => item.Id, item => item.Title);
        var databases = await db.Databases.IgnoreQueryFilters().Select(item => new { item.Id, item.Title }).ToDictionaryAsync(item => item.Id, item => item.Title);
        var tasks = await db.Tasks.IgnoreQueryFilters().Select(item => new { item.Id, item.Title }).ToDictionaryAsync(item => item.Id, item => item.Title);
        var shares = await db.ContentShares.AsNoTracking().ToListAsync();

        return shares.OrderByDescending(share => share.CreatedAt).Select(share => new ShareRow(
            share.Id,
            share.Kind,
            share.ItemId,
            TitleFor(share.Kind, share.ItemId, notes, databases, tasks),
            people.GetValueOrDefault(share.OwnerId, share.OwnerId),
            share.OwnerId,
            share.Role,
            share.CanEdit,
            share.CreatedAt)).ToList();
    }

    public async Task RevokeShareAsync(string actorId, Guid shareId)
    {
        await EnsureAdminAsync(actorId);
        var share = await db.ContentShares.FirstOrDefaultAsync(item => item.Id == shareId)
            ?? throw new InvalidOperationException("That share is gone.");
        db.ContentShares.Remove(share);
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<PublicLinkRow>> PublicLinksAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var people = await users.Users.ToDictionaryAsync(item => item.Id, Name);
        var notes = await db.Notes.IgnoreQueryFilters()
            .Select(item => new { item.Id, item.UserId, item.Title, item.ShareToken, item.SharedAt })
            .ToListAsync();

        return notes
            .Where(item => !string.IsNullOrWhiteSpace(item.ShareToken))
            .OrderByDescending(item => item.SharedAt)
            .Select(item => new PublicLinkRow(
                item.Id,
                item.Title,
                people.GetValueOrDefault(item.UserId, item.UserId),
                item.UserId,
                item.SharedAt))
            .ToList();
    }

    public async Task RevokePublicLinkAsync(string actorId, Guid noteId)
    {
        await EnsureAdminAsync(actorId);
        var note = await db.Notes.IgnoreQueryFilters().FirstOrDefaultAsync(item => item.Id == noteId)
            ?? throw new InvalidOperationException("That page is gone.");
        note.ShareToken = null;
        note.SharedAt = null;
        await db.SaveChangesAsync();
    }

    public async Task<SecurityBoard> SecurityAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var now = DateTimeOffset.UtcNow;
        var people = await users.Users.ToListAsync();
        var names = people.ToDictionary(item => item.Id, Name);
        var sessions = await ActiveSessions()
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToListAsync();

        return new SecurityBoard(
            people.Where(user => user.LockoutEnd is { } end && end > now)
                .Select(user => new WatchRow(user.Id, Name(user), user.Email ?? "", user.AccessFailedCount, user.LockoutEnd))
                .ToList(),
            people.Where(user => user.AccessFailedCount > 0)
                .Select(user => new WatchRow(user.Id, Name(user), user.Email ?? "", user.AccessFailedCount, user.LockoutEnd))
                .ToList(),
            sessions.Count,
            sessions.Take(40).Select(token => new SessionRow(
                token.Id,
                token.UserId,
                names.GetValueOrDefault(token.UserId, token.UserId),
                token.CreatedAtUtc,
                token.ExpiresAtUtc)).ToList());
    }

    public async Task RevokeSessionAsync(string actorId, Guid sessionId)
    {
        await EnsureAdminAsync(actorId);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(item => item.Id == sessionId)
            ?? throw new InvalidOperationException("That session is gone.");
        token.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await StampAsync(token.UserId);
    }

    public async Task RevokeAllSessionsAsync(string actorId, string userId)
    {
        await EnsureAdminAsync(actorId);
        var active = await db.RefreshTokens.Where(item => item.UserId == userId && item.RevokedAtUtc == null).ToListAsync();
        var stamp = DateTime.UtcNow;
        foreach (var token in active)
        {
            token.RevokedAtUtc = stamp;
        }

        await db.SaveChangesAsync();
        await StampAsync(userId);
    }

    public async Task<IReadOnlyList<IntegrationRow>> IntegrationsAsync(string actorId)
    {
        await EnsureAdminAsync(actorId);
        var people = await users.Users.ToDictionaryAsync(item => item.Id, Name);
        var rows = new List<IntegrationRow>();

        foreach (var item in await db.GoogleCalendarConnections.AsNoTracking().ToListAsync())
        {
            rows.Add(new IntegrationRow(item.UserId, people.GetValueOrDefault(item.UserId, item.UserId), "google", item.AccountEmail ?? "", item.ConnectedAt, item.LastSyncAt, item.LastError));
        }

        foreach (var item in await db.JiraConnections.AsNoTracking().ToListAsync())
        {
            rows.Add(new IntegrationRow(item.UserId, people.GetValueOrDefault(item.UserId, item.UserId), "jira", item.DisplayName ?? item.Email, item.ConnectedAt, item.LastSyncAt, item.LastError));
        }

        foreach (var item in await db.ClockifyConnections.AsNoTracking().ToListAsync())
        {
            rows.Add(new IntegrationRow(item.UserId, people.GetValueOrDefault(item.UserId, item.UserId), "clockify", item.DisplayName ?? item.Email ?? "", item.ConnectedAt, null, item.LastError));
        }

        foreach (var item in await db.AiConnections.AsNoTracking().ToListAsync())
        {
            rows.Add(new IntegrationRow(item.UserId, people.GetValueOrDefault(item.UserId, item.UserId), "ai", item.Model, item.ConnectedAt, null, item.LastError));
        }

        return rows.OrderBy(item => item.Owner).ThenBy(item => item.Kind).ToList();
    }

    public async Task DisconnectAsync(string actorId, string userId, string kind)
    {
        await EnsureAdminAsync(actorId);
        switch (kind)
        {
            case "google":
                db.GoogleCalendarConnections.RemoveRange(db.GoogleCalendarConnections.Where(item => item.UserId == userId));
                break;
            case "jira":
                db.JiraConnections.RemoveRange(db.JiraConnections.Where(item => item.UserId == userId));
                break;
            case "clockify":
                db.ClockifyConnections.RemoveRange(db.ClockifyConnections.Where(item => item.UserId == userId));
                break;
            case "ai":
                db.AiConnections.RemoveRange(db.AiConnections.Where(item => item.UserId == userId));
                break;
            default:
                throw new InvalidOperationException("Unknown integration.");
        }

        await db.SaveChangesAsync();
    }

    public async Task SendResetAsync(string actorId, string userId, string lang)
    {
        await EnsureAdminAsync(actorId);
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("That account is gone.");
        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The demo password stays fixed.");
        }

        if (!user.EmailConfirmed)
        {
            throw new InvalidOperationException("Confirm the email first.");
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{VaultBase()}/reset-password?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(encoded)}";
        var name = Name(user);
        var slovak = lang == "sk";
        await email.SendAsync(new AppEmailMessage(
            user.Email ?? "",
            slovak ? "Obnova hesla Note-Valut" : "Reset your Note-Valut password",
            $"<p>{(slovak ? "Nové heslo nastavíte týmto odkazom" : "Set a new password with this link")}: <a href=\"{link}\">{link}</a></p>",
            slovak
                ? $"Ahoj {name},\n\nNové heslo nastavíte týmto odkazom:\n{link}\n"
                : $"Hi {name},\n\nSet a new password with this link:\n{link}\n"));

        if (env.IsDevelopment())
        {
            logger.LogInformation("Admin password reset link for {Email}: {Link}", user.Email, link);
        }
    }

    public async Task SendConfirmAsync(string actorId, string userId, string lang)
    {
        await EnsureAdminAsync(actorId);
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("That account is gone.");
        if (user.EmailConfirmed)
        {
            return;
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{VaultBase()}/account/confirm-email?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(encoded)}";
        var name = Name(user);
        var slovak = lang == "sk";
        await email.SendAsync(new AppEmailMessage(
            user.Email ?? "",
            slovak ? "Potvrďte účet Note-Valut" : "Confirm your Note-Valut account",
            $"<p>{(slovak ? "Potvrďte účet týmto odkazom" : "Confirm the account with this link")}: <a href=\"{link}\">{link}</a></p>",
            slovak
                ? $"Ahoj {name},\n\nPotvrďte účet Note-Valut týmto odkazom:\n{link}\n"
                : $"Hi {name},\n\nConfirm your Note-Valut account with this link:\n{link}\n"));

        if (env.IsDevelopment())
        {
            logger.LogInformation("Admin confirmation link for {Email}: {Link}", user.Email, link);
        }
    }

    public StorageReport Storage()
    {
        return new StorageReport(
            FileSize(config.GetConnectionString("Default")),
            FileSize(config.GetConnectionString("Logs")),
            FolderSize(FilesRoot()),
            MailCount());
    }

    private IQueryable<RefreshToken> ActiveSessions() =>
        db.RefreshTokens.Where(item => item.RevokedAtUtc == null && item.ExpiresAtUtc > DateTime.UtcNow);

    private async Task StampAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is not null)
        {
            await users.UpdateSecurityStampAsync(user);
        }
    }

    private async Task<int> IntegrationCountAsync() =>
        await db.GoogleCalendarConnections.CountAsync()
        + await db.JiraConnections.CountAsync()
        + await db.ClockifyConnections.CountAsync()
        + await db.AiConnections.CountAsync();

    private async Task<int> IntegrationErrorCountAsync()
    {
        var errors = 0;
        errors += await db.GoogleCalendarConnections.CountAsync(item => item.LastError != null && item.LastError != "");
        errors += await db.JiraConnections.CountAsync(item => item.LastError != null && item.LastError != "");
        errors += await db.ClockifyConnections.CountAsync(item => item.LastError != null && item.LastError != "");
        errors += await db.AiConnections.CountAsync(item => item.LastError != null && item.LastError != "");
        return errors;
    }

    private async Task<IReadOnlyList<string>> ConnectionsForAsync(string userId)
    {
        var kinds = new List<string>();
        if (await db.GoogleCalendarConnections.AnyAsync(item => item.UserId == userId)) kinds.Add("google");
        if (await db.JiraConnections.AnyAsync(item => item.UserId == userId)) kinds.Add("jira");
        if (await db.ClockifyConnections.AnyAsync(item => item.UserId == userId)) kinds.Add("clockify");
        if (await db.AiConnections.AnyAsync(item => item.UserId == userId)) kinds.Add("ai");
        return kinds;
    }

    private string VaultBase() =>
        (config["Vault:PublicBaseUrl"] ?? config["Email:PublicBaseUrl"] ?? "http://localhost:5269").TrimEnd('/');

    private string FilesRoot()
    {
        var root = config["Storage:FilesRoot"];
        return string.IsNullOrWhiteSpace(root) ? Path.Combine(env.ContentRootPath, "App_Data", "files") : root;
    }

    private int MailCount()
    {
        var pickup = config["Email:PickupDirectory"];
        if (string.IsNullOrWhiteSpace(pickup))
        {
            return 0;
        }

        var path = Path.IsPathRooted(pickup) ? pickup : Path.Combine(env.ContentRootPath, pickup);
        return Directory.Exists(path) ? Directory.GetFiles(path, "*.eml").Length : 0;
    }

    private long FileSize(string? connection)
    {
        var path = SqlitePath(connection);
        return path is not null && File.Exists(path) ? new FileInfo(path).Length : 0;
    }

    private long FolderSize(string path)
    {
        if (!Directory.Exists(path))
        {
            var relative = Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(env.ContentRootPath, path));
            if (!Directory.Exists(relative))
            {
                return 0;
            }

            path = relative;
        }

        return Directory.GetFiles(path, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
    }

    private string? SqlitePath(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
        {
            return null;
        }

        const string prefix = "Data Source=";
        var start = connection.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        var value = connection[(start + prefix.Length)..].Split(';')[0].Trim();
        return Path.IsPathRooted(value) ? value : Path.GetFullPath(Path.Combine(env.ContentRootPath, value));
    }

    private static string Name(ApplicationUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName;

    private static string TitleFor(
        string kind,
        Guid itemId,
        IReadOnlyDictionary<Guid, string> notes,
        IReadOnlyDictionary<Guid, string> databases,
        IReadOnlyDictionary<Guid, string> tasks) =>
        kind switch
        {
            "note" => notes.GetValueOrDefault(itemId, itemId.ToString("N")[..8]),
            "database" => databases.GetValueOrDefault(itemId, itemId.ToString("N")[..8]),
            "task" => tasks.GetValueOrDefault(itemId, itemId.ToString("N")[..8]),
            _ => itemId.ToString("N")[..8]
        };
}

public sealed record AdminOverview(
    int Accounts,
    int Admins,
    int Locked,
    int Unconfirmed,
    int Notes,
    int Trash,
    int Tasks,
    int Databases,
    int Files,
    int Shares,
    int PublicLinks,
    int Sessions,
    int Integrations,
    int IntegrationErrors,
    int OpenTickets,
    IReadOnlyList<string> UnconfirmedNames,
    IReadOnlyList<string> LockedNames);

public sealed record UserTableRow(
    string Id,
    string Name,
    string Email,
    string Phone,
    string[] Roles,
    bool Confirmed,
    bool Locked,
    int Failed,
    bool TwoFactor,
    bool Onboarding,
    string Language,
    string TimeZone,
    string Theme,
    string JobTitle,
    string City,
    bool ReminderEmail,
    int Notes,
    int Trash,
    int Tasks,
    int Databases,
    int Files,
    long Bytes,
    int Sessions,
    int Shares,
    int PublicLinks,
    IReadOnlyList<string> Integrations,
    DateTime? LastSessionUtc,
    bool Demo);

public sealed record VaultRow(
    string UserId,
    string Name,
    string Email,
    int Notes,
    int Trash,
    int Tasks,
    int Events,
    int Databases,
    int Files,
    long Bytes);

public sealed record AccountDetail(
    string Id,
    string Name,
    string Email,
    string[] Roles,
    bool Confirmed,
    bool Locked,
    int Failed,
    DateTimeOffset? LockoutEnd,
    bool Onboarding,
    string Language,
    string TimeZone,
    bool Demo,
    VaultRow Vault,
    int Sessions,
    int Shares,
    int PublicLinks,
    IReadOnlyList<string> Integrations);

public sealed record ShareRow(
    Guid Id,
    string Kind,
    Guid ItemId,
    string Title,
    string Owner,
    string OwnerId,
    string Role,
    bool CanEdit,
    DateTimeOffset CreatedAt);

public sealed record PublicLinkRow(Guid NoteId, string Title, string Owner, string OwnerId, DateTimeOffset? SharedAt);

public sealed record WatchRow(string UserId, string Name, string Email, int Failed, DateTimeOffset? LockoutEnd);

public sealed record SessionRow(Guid Id, string UserId, string Owner, DateTime CreatedAtUtc, DateTime ExpiresAtUtc);

public sealed record SecurityBoard(
    IReadOnlyList<WatchRow> Locked,
    IReadOnlyList<WatchRow> Failed,
    int SessionCount,
    IReadOnlyList<SessionRow> Sessions);

public sealed record IntegrationRow(
    string UserId,
    string Owner,
    string Kind,
    string Label,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastSyncAt,
    string? LastError);

public sealed record StorageReport(long VaultDb, long LogsDb, long Files, int Mail);
