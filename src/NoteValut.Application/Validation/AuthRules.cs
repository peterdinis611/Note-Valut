using System.Net.Mail;

namespace NoteValut.Application.Validation;

public static class AuthRules
{
    public const int PasswordMin = 8;
    public const int DisplayNameMax = 80;
    public const int EmailMax = 256;

    public static List<string> ValidateLogin(string? email, string? password)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            errors.Add("Enter an email and password.");
            return errors;
        }

        ValidateEmail(email, errors);
        return errors;
    }

    public static List<string> ValidateRegister(string? email, string? password, string? displayName)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            errors.Add("Enter an email and password.");
        }
        else
        {
            ValidateEmail(email, errors);
            if (password.Length < PasswordMin)
            {
                errors.Add($"Password must be at least {PasswordMin} characters.");
            }
        }

        if (!string.IsNullOrWhiteSpace(displayName) && displayName.Trim().Length > DisplayNameMax)
        {
            errors.Add($"Name can be at most {DisplayNameMax} characters.");
        }

        return errors;
    }

    public static string RegisterErrorCode(IEnumerable<string> errors)
    {
        var text = string.Join(" ", errors);
        if (text.Contains("email and password", StringComparison.OrdinalIgnoreCase)) return "missing";
        if (text.Contains("valid email", StringComparison.OrdinalIgnoreCase)) return "email";
        if (text.Contains("at least", StringComparison.OrdinalIgnoreCase) || text.Contains("Password", StringComparison.OrdinalIgnoreCase)) return "password";
        if (text.Contains("already", StringComparison.OrdinalIgnoreCase) || text.Contains("taken", StringComparison.OrdinalIgnoreCase)) return "exists";
        if (text.Contains("Name can", StringComparison.OrdinalIgnoreCase)) return "name";
        return "1";
    }

    private static void ValidateEmail(string email, List<string> errors)
    {
        var value = email.Trim();
        if (value.Length > EmailMax || !IsEmail(value))
        {
            errors.Add("Enter a valid email.");
        }
    }

    private static bool IsEmail(string email)
    {
        try
        {
            var parsed = new MailAddress(email);
            return parsed.Address == email && email.Contains('@');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
