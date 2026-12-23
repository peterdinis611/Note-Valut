using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Common;

namespace NoteValut.Web.Api;

public static class ApiErrors
{
    public static (int Status, string Message, IReadOnlyList<string> Errors) Map(Exception ex) => ex switch
    {
        ValidationException validation => (StatusCodes.Status400BadRequest, validation.Message, validation.Errors),
        InvalidOperationException invalid => (StatusCodes.Status400BadRequest, invalid.Message, [invalid.Message]),
        ArgumentException => (StatusCodes.Status400BadRequest, "The request is not valid.", ["The request is not valid."]),
        BadHttpRequestException => (StatusCodes.Status400BadRequest, "The request is not valid.", ["The request is not valid."]),
        JsonException => (StatusCodes.Status400BadRequest, "The request is not valid.", ["The request is not valid."]),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Not signed in.", ["Not signed in."]),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The vault could not save that.", ["The vault could not save that."]),
        DbUpdateException => (StatusCodes.Status409Conflict, "The vault could not save that.", ["The vault could not save that."]),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong. Try again.", ["Something went wrong. Try again."])
    };
}
