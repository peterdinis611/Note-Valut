using Microsoft.AspNetCore.Identity;

namespace NoteValut.Admin.Auth;

public static class AdminPasswords
{
    private static readonly PasswordHasher<AdminOperator> Hasher = new();

    public static string Hash(AdminOperator user, string password) => Hasher.HashPassword(user, password);

    public static bool Verify(AdminOperator user, string password) =>
        Hasher.VerifyHashedPassword(user, user.PasswordHash, password) is PasswordVerificationResult.Success
            or PasswordVerificationResult.SuccessRehashNeeded;

    public static string? Validate(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            return "Use at least 8 characters.";
        }

        if (!password.Any(char.IsUpper) || !password.Any(char.IsLower) || !password.Any(char.IsDigit)
            || password.All(char.IsLetterOrDigit))
        {
            return "Use upper case, lower case, a number and a symbol.";
        }

        return null;
    }
}
