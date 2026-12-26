namespace NoteValut.Application.Common;

public static class TicketRules
{
    public const int TitleMin = 4;
    public const int TitleMax = 160;
    public const int BodyMin = 8;
    public const int BodyMax = 4000;
    public const int PlaceMax = 200;
    public const int OpenLimit = 30;

    public static readonly string[] Kinds = ["broken", "bug", "access", "other"];
    public static readonly string[] Statuses = ["open", "progress", "waiting", "resolved", "closed"];

    public static bool IsKind(string? kind) =>
        Kinds.Contains(kind, StringComparer.Ordinal);

    public static bool IsStatus(string? status) =>
        Statuses.Contains(status, StringComparer.Ordinal);

    public static bool IsOpen(string? status) =>
        status is "open" or "progress" or "waiting";

    public static string? NormalizePlace(string? place)
    {
        var value = (place ?? "").Trim();
        if (value.Length == 0)
        {
            return "";
        }

        if (value.Length > PlaceMax
            || !value.StartsWith('/')
            || value.StartsWith("//")
            || value.Contains('\\')
            || value.Contains('\n')
            || value.Contains('\r'))
        {
            return null;
        }

        return value;
    }

    public static void Title(string? title, List<string> errors)
    {
        var value = (title ?? "").Trim();
        if (value.Length < TitleMin)
        {
            errors.Add("Enter a short title for the ticket.");
        }
        else if (value.Length > TitleMax)
        {
            errors.Add("Ticket title can be at most 160 characters.");
        }
    }

    public static void Body(string? body, List<string> errors, bool reply = false)
    {
        var value = (body ?? "").Trim();
        var min = reply ? 2 : BodyMin;
        if (value.Length < min)
        {
            errors.Add(reply ? "Write a reply." : "Describe what is not working.");
        }
        else if (value.Length > BodyMax)
        {
            errors.Add("Ticket text can be at most 4000 characters.");
        }
    }
}
