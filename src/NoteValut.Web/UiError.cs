using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Common;
using NoteValut.Web.Localization;

namespace NoteValut.Web;

public static class UiError
{
    public static string From(Exception ex) => Catalog.Error(Catalog.CurrentLang(), Raw(ex));

    private static string Raw(Exception ex) => ex switch
    {
        ValidationException validation => validation.Message,
        InvalidOperationException invalid when !string.IsNullOrWhiteSpace(invalid.Message) => invalid.Message,
        UnauthorizedAccessException => "Not signed in.",
        HttpRequestException => "The vault could not be reached.",
        JsonException => "The request is not valid.",
        ArgumentException => "The request is not valid.",
        DbUpdateException => "The vault could not save that.",
        _ => "Something went wrong. Try again."
    };
}
