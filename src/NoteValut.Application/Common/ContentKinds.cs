namespace NoteValut.Application.Common;

public static class ContentKinds
{
    public const string Note = "note";
    public const string Database = "database";
    public const string Task = "task";

    public static bool IsKnown(string? kind) =>
        kind is Note or Database or Task;
}
