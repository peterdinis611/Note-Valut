using NoteValut.Application.Common;

namespace NoteValut.Web;

public static class UiError
{
    public static string From(Exception ex) => ex switch
    {
        ValidationException validation => validation.Message,
        InvalidOperationException => ex.Message,
        _ => "Something went wrong. Try again."
    };
}
