namespace NoteValut.Application.Dtos;

public sealed class LobstersQuery
{
    public string Feed { get; set; } = "hottest";
    public string? Tag { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
    public bool Refresh { get; set; }
    public string? Search { get; set; }
}

public sealed class LobstersStoryDto
{
    public required string Id { get; init; }
    public int Rank { get; init; }
    public required string Title { get; init; }
    public required string Href { get; init; }
    public required string DiscussionHref { get; init; }
    public string? Host { get; init; }
    public string? By { get; init; }
    public int Score { get; init; }
    public int Comments { get; init; }
    public DateTimeOffset PostedAt { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed class DevQuery
{
    public string Feed { get; set; } = "top";
    public string? Tag { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
    public bool Refresh { get; set; }
    public string? Search { get; set; }
}

public sealed class DevArticleDto
{
    public int Id { get; init; }
    public int Rank { get; init; }
    public required string Title { get; init; }
    public required string Href { get; init; }
    public string? By { get; init; }
    public int Reactions { get; init; }
    public int Comments { get; init; }
    public int ReadingMinutes { get; init; }
    public DateTimeOffset PostedAt { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed class OsvQuery
{
    public string Ecosystem { get; set; } = "npm";
    public string? Package { get; set; }
    public string? Version { get; set; }
    public bool Refresh { get; set; }
}

public sealed class OsvVulnDto
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Href { get; init; }
    public string? Severity { get; init; }
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public string? Fixed { get; init; }
    public DateTimeOffset? Modified { get; init; }
}

public sealed class OsvLookupDto
{
    public required string Ecosystem { get; init; }
    public required string Package { get; init; }
    public string? Version { get; init; }
    public required IReadOnlyList<OsvVulnDto> Items { get; init; }
}
