namespace NoteValut.Domain.Enums;

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

public enum WorkStatus
{
    Todo = 0,
    InProgress = 1,
    Done = 2
}

public enum RecurrenceKind
{
    Daily = 0,
    Weekly = 1
}

public enum FolderKind
{
    Mixed = 0,
    Notes = 1,
    Tasks = 2
}

public enum TripStatus
{
    Planning = 0,
    Traveling = 1,
    Done = 2
}

public enum NoteBlockKind
{
    Paragraph = 0,
    Heading = 1,
    Bullet = 2,
    Checklist = 3
}
