using FluentValidation;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Application.Validation;

public static class TripRules
{
    public static bool DatesAreValid(DateOnly start, DateOnly end, out string? error)
    {
        error = null;
        if (end < start)
        {
            error = "The trip cannot end before it starts.";
            return false;
        }

        if (end.DayNumber - start.DayNumber + 1 > PlannerRules.TripDaysMax)
        {
            error = $"A trip can last at most {PlannerRules.TripDaysMax} days.";
            return false;
        }

        return true;
    }

    public static string RequireDestination(string? destination) => destination?.Trim() ?? "";

    public static string RequirePlace(string? place) => place?.Trim() ?? "";

    public static string RequirePackLabel(string? label) => label?.Trim() ?? "";

    public static string? OptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class CreateTripRequestValidator : AbstractValidator<CreateTripRequest>
{
    public CreateTripRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Destination)
            .Must(destination => !string.IsNullOrWhiteSpace(destination))
            .WithMessage("Destination is required.")
            .Must(destination => string.IsNullOrWhiteSpace(destination) || destination.Trim().Length <= PlannerRules.DestinationMax)
            .WithMessage($"Destination can be at most {PlannerRules.DestinationMax} characters.");
        RuleFor(request => request.Summary)
            .Must(summary => string.IsNullOrWhiteSpace(summary) || summary.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request)
            .Must(request => TripRules.DatesAreValid(request.StartDate, request.EndDate, out _))
            .WithMessage(request =>
            {
                TripRules.DatesAreValid(request.StartDate, request.EndDate, out var error);
                return error ?? "Trip dates are not valid.";
            });
    }
}

public sealed class UpdateTripRequestValidator : AbstractValidator<UpdateTripRequest>
{
    public UpdateTripRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Destination)
            .Must(destination => !string.IsNullOrWhiteSpace(destination))
            .WithMessage("Destination is required.")
            .Must(destination => string.IsNullOrWhiteSpace(destination) || destination.Trim().Length <= PlannerRules.DestinationMax)
            .WithMessage($"Destination can be at most {PlannerRules.DestinationMax} characters.");
        RuleFor(request => request.Summary)
            .Must(summary => string.IsNullOrWhiteSpace(summary) || summary.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Status)
            .Must(status => Enum.IsDefined(status))
            .WithMessage("Choose a trip status.");
        RuleFor(request => request)
            .Must(request => TripRules.DatesAreValid(request.StartDate, request.EndDate, out _))
            .WithMessage(request =>
            {
                TripRules.DatesAreValid(request.StartDate, request.EndDate, out var error);
                return error ?? "Trip dates are not valid.";
            });
    }
}

public sealed class SaveTripStopRequestValidator : AbstractValidator<SaveTripStopRequest>
{
    public SaveTripStopRequestValidator()
    {
        RuleFor(request => request.Place)
            .Must(place => !string.IsNullOrWhiteSpace(place))
            .WithMessage("A stop needs a place.")
            .Must(place => string.IsNullOrWhiteSpace(place) || place.Trim().Length <= PlannerRules.StopPlaceMax)
            .WithMessage($"A place can be at most {PlannerRules.StopPlaceMax} characters.");
        RuleFor(request => request.Detail)
            .Must(detail => string.IsNullOrWhiteSpace(detail) || detail.Trim().Length <= PlannerRules.StopDetailMax)
            .WithMessage($"A stop note can be at most {PlannerRules.StopDetailMax} characters.");
    }
}

public sealed class SaveTripPackRequestValidator : AbstractValidator<SaveTripPackRequest>
{
    public SaveTripPackRequestValidator()
    {
        RuleFor(request => request.Label)
            .Must(label => !string.IsNullOrWhiteSpace(label))
            .WithMessage("A packing item needs a name.")
            .Must(label => string.IsNullOrWhiteSpace(label) || label.Trim().Length <= PlannerRules.PackLabelMax)
            .WithMessage($"A packing item can be at most {PlannerRules.PackLabelMax} characters.");
    }
}
