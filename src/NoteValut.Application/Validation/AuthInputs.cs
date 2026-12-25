namespace NoteValut.Application.Validation;

public sealed record LoginInput(string? Email, string? Password);

public sealed record RegisterInput(string? Email, string? Password, string? DisplayName);

public sealed record DisplayNameInput(string? DisplayName);

public sealed record PasswordChangeInput(string? Current, string? Next, string? Confirm);

public sealed record PasswordResetInput(string? Next, string? Confirm);

public sealed record ResendConfirmationInput(string? Email);

public sealed record OnboardingInput(
    string? DisplayName,
    string? Language,
    string? Theme,
    string? TimeZoneId,
    int WeekStartsOn,
    string? WorkdayStart,
    string? WorkdayEnd,
    string? Focus);

public sealed record WorkStatusInput(Domain.Enums.WorkStatus Status);
