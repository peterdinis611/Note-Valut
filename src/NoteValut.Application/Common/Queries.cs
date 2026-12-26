using NoteValut.Domain.Enums;

namespace NoteValut.Application.Common;

public sealed class TaskQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public WorkStatus? Status { get; set; }
    public TaskPriority? Priority { get; set; }
    public Guid? FolderId { get; set; }
    public Guid? TagId { get; set; }
    public string? Search { get; set; }
    public DateOnly? DueOn { get; set; }
    public DateOnly? DueFrom { get; set; }
    public DateOnly? DueTo { get; set; }
}

public sealed class EventRangeQuery
{
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public Guid? TagId { get; set; }
    public bool Untagged { get; set; }
    public string? Search { get; set; }
}

public sealed class SearchQuery
{
    public string Term { get; set; } = string.Empty;
    public int Limit { get; set; } = 12;
    public string? Language { get; set; }
    public string? Kind { get; set; }
    public Guid? TagId { get; set; }
    public Guid? FolderId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public sealed class NoteQuery
{
    public Guid? FolderId { get; set; }
    public Guid? ParentId { get; set; }
    public bool RootsOnly { get; set; }
    public bool IncludeDescendants { get; set; }
    public bool UnfiledOnly { get; set; }
    public bool PinnedOnly { get; set; }
    public bool ExcludePinned { get; set; }
    public string? Search { get; set; }
    public int Limit { get; set; } = 40;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
}

public sealed class DiagramQuery
{
    public string? Search { get; set; }
    public int Limit { get; set; } = 40;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
}

public sealed class TemplateQuery
{
    public string? Search { get; set; }
    public string? Language { get; set; }
    public string? Category { get; set; }
    public int Limit { get; set; } = 80;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
}
