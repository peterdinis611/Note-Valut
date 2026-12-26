using FluentValidation;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public sealed class CreateSupportTicketRequestValidator : AbstractValidator<CreateSupportTicketRequest>
{
    public CreateSupportTicketRequestValidator()
    {
        RuleFor(request => request.Title).Custom((title, context) =>
        {
            var errors = new List<string>();
            TicketRules.Title(title, errors);
            foreach (var error in errors)
            {
                context.AddFailure(error);
            }
        });
        RuleFor(request => request.Body).Custom((body, context) =>
        {
            var errors = new List<string>();
            TicketRules.Body(body, errors);
            foreach (var error in errors)
            {
                context.AddFailure(error);
            }
        });
        RuleFor(request => request.Kind)
            .Must(TicketRules.IsKind)
            .WithMessage("Choose what kind of problem this is.");
        RuleFor(request => request.Place)
            .Must(place => TicketRules.NormalizePlace(place) is not null)
            .WithMessage("The page path is not valid.");
    }
}

public sealed class ReplySupportTicketRequestValidator : AbstractValidator<ReplySupportTicketRequest>
{
    public ReplySupportTicketRequestValidator()
    {
        RuleFor(request => request.Body).Custom((body, context) =>
        {
            var errors = new List<string>();
            TicketRules.Body(body, errors, reply: true);
            foreach (var error in errors)
            {
                context.AddFailure(error);
            }
        });
    }
}

public sealed class SetSupportTicketStatusRequestValidator : AbstractValidator<SetSupportTicketStatusRequest>
{
    public SetSupportTicketStatusRequestValidator()
    {
        RuleFor(request => request.Status)
            .Must(TicketRules.IsStatus)
            .WithMessage("That ticket status is not valid.");
    }
}
