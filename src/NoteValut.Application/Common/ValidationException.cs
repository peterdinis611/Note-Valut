namespace NoteValut.Application.Common;

public sealed class ValidationException : Exception
{
    public ValidationException(IEnumerable<string> errors)
        : base(Join(errors))
    {
        Errors = Normalize(errors);
    }

    public ValidationException(string error)
        : this([error])
    {
    }

    public IReadOnlyList<string> Errors { get; }

    public static void ThrowIfAny(IReadOnlyCollection<string> errors)
    {
        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    private static IReadOnlyList<string> Normalize(IEnumerable<string> errors)
    {
        var list = errors
            .Where(error => !string.IsNullOrWhiteSpace(error))
            .Select(error => error.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return list.Count == 0 ? ["The request is not valid."] : list;
    }

    private static string Join(IEnumerable<string> errors) => string.Join(" ", Normalize(errors));
}
