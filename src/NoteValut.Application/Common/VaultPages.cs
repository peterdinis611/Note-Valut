namespace NoteValut.Application.Common;

public sealed record VaultPageInfo(
    string Id,
    string Href,
    string LabelKey,
    bool AlwaysOpen = false,
    bool SuperAdminOnlyByDefault = false);

public static class VaultPages
{
    public const string Dashboard = "dashboard";
    public const string Calendar = "calendar";
    public const string Notes = "notes";
    public const string Graph = "graph";
    public const string Databases = "databases";
    public const string Templates = "templates";
    public const string Tasks = "tasks";
    public const string Events = "events";
    public const string Trips = "trips";
    public const string Diagrams = "diagrams";
    public const string Widgets = "widgets";
    public const string Settings = "settings";
    public const string Permissions = "permissions";
    public const string Logs = "logs";
    public const string Trash = "trash";
    public const string Inbox = "inbox";
    public const string Tickets = "tickets";

    public static readonly VaultPageInfo[] All =
    [
        new(Dashboard, "/dashboard", "nav.dashboard", AlwaysOpen: true),
        new(Inbox, "/inbox", "nav.inbox", AlwaysOpen: true),
        new(Tickets, "/tickets", "nav.tickets", AlwaysOpen: true),
        new(Calendar, "/calendar", "nav.calendar"),
        new(Notes, "/notes", "nav.notes"),
        new(Graph, "/graph", "nav.graph"),
        new(Databases, "/databases", "nav.databases"),
        new(Templates, "/templates", "nav.templates"),
        new(Tasks, "/tasks", "nav.tasks"),
        new(Events, "/events", "nav.events"),
        new(Trips, "/trips", "nav.trips"),
        new(Diagrams, "/diagrams", "nav.diagrams"),
        new(Widgets, "/widgets", "nav.widgets"),
        new(Trash, "/trash", "nav.trash"),
        new(Settings, "/settings", "nav.settings", AlwaysOpen: true),
        new(Permissions, "/permissions", "nav.permissions"),
        new(Logs, "/logs", "nav.logs", SuperAdminOnlyByDefault: true)
    ];

    public static VaultPageInfo? Find(string? pageId) =>
        All.FirstOrDefault(page => string.Equals(page.Id, pageId, StringComparison.Ordinal));

    public static bool IsKnown(string? pageId) => Find(pageId) is not null;

    public static IReadOnlyList<string> DefaultRoles(string pageId)
    {
        var page = Find(pageId);
        if (page is null)
        {
            return [];
        }

        if (page.Id == Permissions)
        {
            return [VaultRoles.Admin, VaultRoles.SuperAdmin];
        }

        if (page.SuperAdminOnlyByDefault)
        {
            return [VaultRoles.SuperAdmin];
        }

        return VaultRoles.All;
    }

    public static bool IsLocked(string pageId, string role)
    {
        if (role == VaultRoles.SuperAdmin)
        {
            return true;
        }

        var page = Find(pageId);
        if (page is null)
        {
            return true;
        }

        if (!VaultRoles.IsBuiltIn(role))
        {
            return page.AlwaysOpen || page.Id is Permissions or Logs;
        }

        if (page.AlwaysOpen)
        {
            return true;
        }

        if (page.Id == Permissions)
        {
            return true;
        }

        if (page.Id == Logs && role == VaultRoles.User)
        {
            return true;
        }

        return false;
    }

    public static string? FromRequestPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var clean = path.Split('?', '#')[0].Trim('/');
        if (clean.Length == 0)
        {
            return null;
        }

        if (clean.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
        {
            return FromApi(clean[4..]);
        }

        var first = clean.Split('/', 2)[0].ToLowerInvariant();
        return first switch
        {
            "dashboard" or "daily" => Dashboard,
            "inbox" => Inbox,
            "tickets" => Tickets,
            "calendar" => Calendar,
            "notes" or "folders" or "tags" => Notes,
            "graph" => Graph,
            "databases" => Databases,
            "templates" => Templates,
            "tasks" => Tasks,
            "events" => Events,
            "trips" => Trips,
            "diagrams" => Diagrams,
            "widgets" => Widgets,
            "settings" => Settings,
            "permissions" => Permissions,
            "logs" => Logs,
            "trash" => Trash,
            _ => null
        };
    }

    private static string? FromApi(string rest)
    {
        var first = rest.Split('/', 2)[0].ToLowerInvariant();
        if (first is "auth" or "")
        {
            return null;
        }

        if (first is "permissions")
        {
            return Permissions;
        }

        if (first is "notes" or "graph" or "sync-blocks" or "link-preview" or "vault-files" or "files")
        {
            return Notes;
        }

        if (first is "databases")
        {
            return Databases;
        }

        if (first is "templates")
        {
            return Templates;
        }

        if (first is "tasks" or "clockify" or "task-files")
        {
            return Tasks;
        }

        if (first is "events")
        {
            return Events;
        }

        if (first is "trips")
        {
            return Trips;
        }

        if (first is "diagrams")
        {
            return Diagrams;
        }

        if (first is "trash")
        {
            return Trash;
        }

        if (first is "tags")
        {
            return Notes;
        }

        if (first is "search" or "capture" or "reminders")
        {
            return Dashboard;
        }

        if (first is "inbox" or "presence" or "people")
        {
            return Inbox;
        }

        if (first is "tickets")
        {
            return Tickets;
        }

        if (first is "jira" or "ai" || rest.StartsWith("calendar/google", StringComparison.OrdinalIgnoreCase))
        {
            return Settings;
        }

        return null;
    }
}
