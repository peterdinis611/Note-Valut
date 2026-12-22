using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class TemplateCatalogTests
{
    [Fact]
    public void Catalog_has_stable_keys_in_both_languages()
    {
        var english = TemplateCatalog.All("en");
        var slovak = TemplateCatalog.All("sk");
        Assert.Equal(10, english.Count);
        Assert.Equal(english.Select(item => item.Key), slovak.Select(item => item.Key));
        Assert.Equal(english.Select(item => item.Id), slovak.Select(item => item.Id));
        Assert.Contains(english, item => item.Title == "Meeting notes");
        Assert.Contains(slovak, item => item.Title == "Zápis zo stretnutia");
    }

    [Fact]
    public void Unknown_keys_are_missing()
    {
        Assert.Null(TemplateCatalog.Find("nope"));
        Assert.NotNull(TemplateCatalog.Find("bug"));
    }
}
