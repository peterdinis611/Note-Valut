namespace NoteValut.Web.Auth;

public sealed record LoginRequest(string Email, string Password);

public sealed record RegisterRequest(string Email, string Password, string? DisplayName);

public sealed record ResendConfirmationRequest(string Email);

public sealed record RegisterPendingResponse(bool PendingConfirmation, string Email, bool EmailSent);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record AuthUserDto(string Id, string Email, string DisplayName);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessExpiresAt,
    DateTimeOffset RefreshExpiresAt,
    AuthUserDto User);

public sealed record LoginAttempt(AuthResponse? Auth, bool Unconfirmed, bool Locked = false);
