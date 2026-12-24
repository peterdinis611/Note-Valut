namespace NoteValut.Application.Validation;

public static class NoteAppearance
{
    public const string IconPrefix = "icon:";
    public const string FilePrefix = "file:";

    public static readonly string[] Icons =
    [
        "book", "bookmark", "briefcase", "camera", "coffee", "compass", "database",
        "feather", "flag", "flame", "folder", "gift", "globe", "heart", "house",
        "image", "key-round", "leaf", "lightbulb", "luggage", "map", "map-pin",
        "mountain", "music", "newspaper", "notebook-pen", "palette", "pencil",
        "pin", "plane", "sparkles", "star", "tag", "target", "tent", "users",
        "utensils", "wallet", "wrench", "zap"
    ];

    public static string? IconName(string? icon)
    {
        var value = icon?.Trim();
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(IconPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = value[IconPrefix.Length..];
        return LucidePageIcons.Contains(name) ? name : null;
    }

    public static Guid? CoverFileId(string? cover)
    {
        var value = cover?.Trim();
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Guid.TryParse(value[FilePrefix.Length..], out var id) ? id : null;
    }

    public static string CoverFile(Guid id) => FilePrefix + id.ToString("D");
}
