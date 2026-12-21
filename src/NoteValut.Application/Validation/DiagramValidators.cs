using FluentValidation;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public sealed class CreateDiagramRequestValidator : AbstractValidator<CreateDiagramRequest>
{
    public CreateDiagramRequestValidator()
    {
        RuleFor(request => request.Title)
            .Custom((title, context) =>
            {
                var errors = new List<string>();
                DiagramRules.Title(title, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
    }
}

public sealed class SaveDiagramRequestValidator : AbstractValidator<SaveDiagramRequest>
{
    public SaveDiagramRequestValidator()
    {
        RuleFor(request => request.Title)
            .Custom((title, context) =>
            {
                var errors = new List<string>();
                DiagramRules.Title(title, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
        RuleFor(request => request.Graph)
            .Custom((graph, context) =>
            {
                var errors = new List<string>();
                DiagramRules.Graph(graph, errors);
                foreach (var error in errors)
                {
                    context.AddFailure(error);
                }
            });
    }
}
