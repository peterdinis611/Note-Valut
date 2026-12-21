namespace NoteValut.Application.Dtos;

public sealed class HackerNewsQuery
{
    public string Feed { get; set; } = "top";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public bool Refresh { get; set; }
    public string? Search { get; set; }
}

public sealed class HackerNewsStoryDto
{
    public int Id { get; init; }
    public int Rank { get; init; }
    public required string Title { get; init; }
    public required string Href { get; init; }
    public required string DiscussionHref { get; init; }
    public string? Host { get; init; }
    public string? By { get; init; }
    public int Score { get; init; }
    public int Comments { get; init; }
    public DateTimeOffset PostedAt { get; init; }
    public required string Kind { get; init; }
}
