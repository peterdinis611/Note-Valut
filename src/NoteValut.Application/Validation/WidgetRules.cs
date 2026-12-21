namespace NoteValut.Application.Validation;

public static class WidgetRules
{
    public const int NameMax = 80;
    public const int SourceMax = 20_000;
    public const int CountMax = 8;

    public static readonly string[] Slots = ["recent", "tasks", "today", "upcoming"];

    public const string StarterSource =
        """
        function render(vault) {
          const open = vault.tasks.filter((task) => task.status !== "done").slice(0, 6);
          const rows = open.map((task) => `<li>${escapeHtml(task.title)}</li>`).join("");
          return `<p>${vault.openTasks} open</p><ul>${rows || "<li>Nothing open</li>"}</ul>`;
        }

        function escapeHtml(value) {
          return String(value).replace(/[&<>"']/g, (ch) => ({
            "&": "&amp;",
            "<": "&lt;",
            ">": "&gt;",
            '"': "&quot;",
            "'": "&#39;"
          }[ch]));
        }
        """;

    public static string Name(string? name, List<string> errors)
    {
        var value = name?.Trim() ?? "";
        if (value.Length == 0)
        {
            errors.Add("Widget name is required.");
        }
        else if (value.Length > NameMax)
        {
            errors.Add("Widget name can be at most 80 characters.");
        }

        return value;
    }

    public static string Source(string? source, List<string> errors)
    {
        var value = source ?? "";
        if (value.Trim().Length == 0)
        {
            errors.Add("Widget code is required.");
        }
        else if (value.Length > SourceMax)
        {
            errors.Add("Widget code can be at most 20000 characters.");
        }

        if (value.Contains("</script", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("<script", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Widget code cannot include a script tag.");
        }

        return value;
    }

    public static string? Replaces(string? slot, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(slot))
        {
            return null;
        }

        var value = slot.Trim().ToLowerInvariant();
        if (!Slots.Contains(value))
        {
            errors.Add("Choose a dashboard widget to replace.");
        }

        return value;
    }
}
