using NoteValut.Application.Common;

namespace NoteValut.Domain.Tests;

public class SearchIndexTests
{
    [Fact]
    public void Note_search_text_is_lowercase_plain_text()
    {
        var text = SearchIndex.ForNote("Lisbon Weekend", "<p>Pastéis in Belém</p>");
        Assert.Contains("lisbon weekend", text);
        Assert.Contains("pastéis in belém", text);
        Assert.DoesNotContain("<p>", text);
    }

    [Fact]
    public void Like_pattern_escapes_wildcards()
    {
        Assert.Equal("%vault\\_one%", SearchIndex.LikePattern("Vault_One"));
        Assert.Equal("%100\\%%", SearchIndex.LikePattern("100%"));
    }
}
