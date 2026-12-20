using NoteValut.Application.Common;
using NoteValut.Web.Localization;

namespace NoteValut.Web;

public static class UiError
{
    public static string From(Exception ex) => Catalog.Error(Catalog.CurrentLang(), Raw(ex));

    private static string Raw(Exception ex) => ex switch
    {
        ValidationException validation => validation.Message,
        InvalidOperationException => ex.Message,
        _ => "Something went wrong. Try again."
    };
}
