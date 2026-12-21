using FluentValidation;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public sealed class SaveCustomWidgetRequestValidator : AbstractValidator<SaveCustomWidgetRequest>
{
    public SaveCustomWidgetRequestValidator()
    {
        RuleFor(request => request.Name)
            .Custom((name, context) =>
            {
                var errors = new List<string>();
                WidgetRules.Name(name, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
        RuleFor(request => request.Source)
            .Custom((source, context) =>
            {
                var errors = new List<string>();
                WidgetRules.Source(source, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
        RuleFor(request => request.Replaces)
            .Custom((slot, context) =>
            {
                var errors = new List<string>();
                WidgetRules.Replaces(slot, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
    }
}
