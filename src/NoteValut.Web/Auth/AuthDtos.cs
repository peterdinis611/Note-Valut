namespace NoteValut.Web.Auth;

public sealed record LoginRequest(string Email, string Password);

public sealed record RegisterRequest(string Email, string Password, string? DisplayName);

public sealed record ResendConfirmationRequest(string Email);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string UserId, string Token, string Password, string ConfirmPassword);

public sealed record DeleteAccountRequest(string? Password, string ConfirmEmail);

public sealed record RegisterPendingResponse(bool PendingConfirmation, string Email, bool EmailSent);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record AuthUserDto(
    string Id,
    string Email,
    string DisplayName,
    bool OnboardingCompleted = true,
    string JobTitle = "",
    string Bio = "",
    string City = "",
    string ClockFormat = "24h",
    bool HasPassword = true,
    bool ReminderEmail = false,
    bool InboxEmail = true,
    bool InboxBrowser = true);

public sealed record ProfileUpdateRequest(
    string? DisplayName,
    string? JobTitle,
    string? Bio,
    string? City,
    string? ClockFormat);

public sealed record OnboardingRequest(
    string? DisplayName,
    string? Language,
    string? Theme,
    string? TimeZoneId,
    int WeekStartsOn,
    string? WorkdayStart,
    string? WorkdayEnd,
    string? Focus);

public sealed record OnboardingProfileDto(
    string DisplayName,
    string Email,
    bool OnboardingCompleted,
    string TimeZoneId,
    int WeekStartsOn,
    string WorkdayStart,
    string WorkdayEnd,
    string Focus,
    string Language,
    string Theme);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessExpiresAt,
    DateTimeOffset RefreshExpiresAt,
    AuthUserDto User);

public sealed record LoginAttempt(AuthResponse? Auth, bool Unconfirmed, bool Locked = false);
