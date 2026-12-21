using FluentValidation.Results;
using NoteValut.Application.Common;

namespace NoteValut.Application.Validation;

public static class ValidationMessages
{
    public static List<string> From(ValidationResult result)
    {
        if (result.IsValid)
        {
            return [];
        }

        return result.Errors
            .Select(error => error.ErrorMessage)
            .Where(error => !string.IsNullOrWhiteSpace(error))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public static void ThrowIfInvalid(ValidationResult result) =>
        ValidationException.ThrowIfAny(From(result));
}
