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

public sealed class LoremQuery
{
    public string Length { get; set; } = "medium";
    public int Count { get; set; } = 3;
    public bool Refresh { get; set; }
}

public sealed class LoremPassageDto
{
    public required string Length { get; init; }
    public required IReadOnlyList<string> Paragraphs { get; init; }
    public int Words { get; init; }
}

public sealed class PicsumQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 6;
    public bool Grayscale { get; set; }
    public bool Refresh { get; set; }
}

public sealed class PicsumPhotoDto
{
    public required string Id { get; init; }
    public required string Author { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public required string Thumb { get; init; }
    public required string Href { get; init; }
}

public sealed class BbcQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 6;
    public bool Refresh { get; set; }
    public string? Search { get; set; }
}

public sealed class BbcStoryDto
{
    public required string Id { get; init; }
    public int Rank { get; init; }
    public required string Title { get; init; }
    public required string Href { get; init; }
    public string? Summary { get; init; }
    public string? Image { get; init; }
    public DateTimeOffset PostedAt { get; init; }
}
