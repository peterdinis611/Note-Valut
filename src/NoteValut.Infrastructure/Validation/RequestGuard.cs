using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Common;
using NoteValut.Application.Validation;

namespace NoteValut.Infrastructure.Validation;

public sealed class RequestGuard(IServiceProvider services)
{
    public IReadOnlyList<string> Errors<T>(T instance) where T : notnull
    {
        var validator = services.GetService<IValidator<T>>();
        if (validator is null)
        {
            return ["The request is not valid."];
        }

        return ValidationMessages.From(validator.Validate(instance));
    }

    public void Check<T>(T instance) where T : notnull
    {
        NoteValut.Application.Common.ValidationException.ThrowIfAny(Errors(instance).ToList());
    }
}
