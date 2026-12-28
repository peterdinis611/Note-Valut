using System.Globalization;
using System.Net.Mail;
using System.Text;
using FluentValidation;

namespace NoteValut.Application.Validation;

public static class AuthRules
{
    public const int PasswordMin = 8;
    public const int PasswordMax = 128;
    public const int DisplayNameMax = 80;
    public const int JobTitleMax = 80;
    public const int BioMax = 280;
    public const int CityMax = 80;
    public static readonly string[] ClockFormats = ["24h", "12h"];
    public const int EmailMax = 256;
    public const int TimeZoneMax = 80;
    public static readonly string[] FocusChoices = ["work", "study", "personal", "mixed"];

    private static readonly LoginInputValidator LoginValidator = new();
    private static readonly RegisterInputValidator RegisterValidator = new();
    private static readonly DisplayNameInputValidator DisplayNameValidator = new();
    private static readonly PasswordChangeInputValidator PasswordChangeValidator = new();
    private static readonly PasswordResetInputValidator PasswordResetValidator = new();
    private static readonly ResendConfirmationInputValidator ResendValidator = new();
    private static readonly OnboardingInputValidator OnboardingValidator = new();

    public static List<string> ValidateLogin(string? email, string? password) =>
        ValidationMessages.From(LoginValidator.Validate(new LoginInput(email, password)));

    public static List<string> ValidateRegister(string? email, string? password, string? displayName) =>
        ValidationMessages.From(RegisterValidator.Validate(new RegisterInput(email, password, displayName)));

    public static List<string> ValidateDisplayName(string? displayName) =>
        ValidationMessages.From(DisplayNameValidator.Validate(new DisplayNameInput(displayName)));

    public static List<string> ValidateProfile(string? displayName, string? jobTitle, string? bio, string? city, string? clockFormat)
    {
        var errors = ValidateDisplayName(displayName);
        if ((jobTitle ?? "").Trim().Length > JobTitleMax)
        {
            errors.Add($"Job title can be at most {JobTitleMax} characters.");
        }

        if ((bio ?? "").Trim().Length > BioMax)
        {
            errors.Add($"Bio can be at most {BioMax} characters.");
        }

        if ((city ?? "").Trim().Length > CityMax)
        {
            errors.Add($"City can be at most {CityMax} characters.");
        }

        var clock = string.IsNullOrWhiteSpace(clockFormat) ? "24h" : clockFormat.Trim();
        if (!ClockFormats.Contains(clock, StringComparer.Ordinal))
        {
            errors.Add("Choose a 24-hour or 12-hour clock.");
        }

        return errors;
    }

    public static string NormalizeClock(string? clockFormat)
    {
        var clock = string.IsNullOrWhiteSpace(clockFormat) ? "24h" : clockFormat.Trim();
        return ClockFormats.Contains(clock, StringComparer.Ordinal) ? clock : "24h";
    }

    public static List<string> ValidatePasswordChange(string? current, string? next, string? confirm) =>
        ValidationMessages.From(PasswordChangeValidator.Validate(new PasswordChangeInput(current, next, confirm)));

    public static List<string> ValidatePasswordReset(string? next, string? confirm) =>
        ValidationMessages.From(PasswordResetValidator.Validate(new PasswordResetInput(next, confirm)));

    public static bool IsStrongPassword(string? password) =>
        !string.IsNullOrEmpty(password)
        && password.Any(char.IsUpper)
        && password.Any(char.IsLower)
        && password.Any(char.IsDigit)
        && password.Any(ch => !char.IsLetterOrDigit(ch));

    public static List<string> ValidateResend(string? email) =>
        ValidationMessages.From(ResendValidator.Validate(new ResendConfirmationInput(email)));

    public static List<string> ValidateOnboarding(OnboardingInput input) =>
        ValidationMessages.From(OnboardingValidator.Validate(input));

    public static bool IsClock(string? value) =>
        TimeOnly.TryParseExact(value, "HH:mm", out _);

    public static bool IsTimeZone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > TimeZoneMax)
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(value.Trim());
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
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

    public static string NormalizeEmail(string? email)
    {
        var value = (email ?? "").Trim().Normalize(NormalizationForm.FormKC);
        return value.ToLowerInvariant();
    }

    public static bool IsEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var value = NormalizeEmail(email);
        if (value.Length is 0 or > EmailMax || MixesScripts(value) || HasFormatChars(email))
        {
            return false;
        }

        try
        {
            var parsed = new MailAddress(value);
            return parsed.Address == value && value.Contains('@');
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool HasFormatChars(string email)
    {
        foreach (var ch in email)
        {
            if (char.IsControl(ch) || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format)
            {
                return true;
            }
        }

        return false;
    }

    private static bool MixesScripts(string value)
    {
        var latin = false;
        var cyrillic = false;
        var greek = false;
        foreach (var ch in value)
        {
            if (ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
            {
                latin = true;
            }
            else if (ch is >= '\u0400' and <= '\u04FF')
            {
                cyrillic = true;
            }
            else if (ch is >= '\u0370' and <= '\u03FF')
            {
                greek = true;
            }
        }

        return (latin ? 1 : 0) + (cyrillic ? 1 : 0) + (greek ? 1 : 0) > 1;
    }
}

public sealed class LoginInputValidator : AbstractValidator<LoginInput>
{
    public LoginInputValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleFor(input => input)
            .Must(input => !string.IsNullOrWhiteSpace(input.Email) && !string.IsNullOrWhiteSpace(input.Password))
            .WithMessage("Enter an email and password.");
        RuleFor(input => input.Email)
            .Must(AuthRules.IsEmail)
            .WithMessage("Enter a valid email.");
        RuleFor(input => input.Password)
            .Must(password => string.IsNullOrWhiteSpace(password) || password.Length <= AuthRules.PasswordMax)
            .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.");
    }
}

public sealed class RegisterInputValidator : AbstractValidator<RegisterInput>
{
    public RegisterInputValidator()
    {
        RuleFor(input => input)
            .Must(input => !string.IsNullOrWhiteSpace(input.Email) && !string.IsNullOrWhiteSpace(input.Password))
            .WithMessage("Enter an email and password.");

        When(input => !string.IsNullOrWhiteSpace(input.Email) && !string.IsNullOrWhiteSpace(input.Password), () =>
        {
            RuleFor(input => input.Email)
                .Must(AuthRules.IsEmail)
                .WithMessage("Enter a valid email.");
            RuleFor(input => input.Password)
                .Must(password => password!.Length >= AuthRules.PasswordMin)
                .WithMessage($"Password must be at least {AuthRules.PasswordMin} characters.")
                .Must(password => password!.Length <= AuthRules.PasswordMax)
                .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.")
                .Must(AuthRules.IsStrongPassword)
                .WithMessage("Password needs an uppercase letter, a lowercase letter, a number, and a symbol.");
        });

        When(input => !string.IsNullOrWhiteSpace(input.DisplayName), () =>
        {
            RuleFor(input => input.DisplayName)
                .Must(name => name!.Trim().Length <= AuthRules.DisplayNameMax)
                .WithMessage($"Name can be at most {AuthRules.DisplayNameMax} characters.");
        });
    }
}

public sealed class DisplayNameInputValidator : AbstractValidator<DisplayNameInput>
{
    public DisplayNameInputValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleFor(input => input.DisplayName)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Enter a name for this vault.");
        RuleFor(input => input.DisplayName)
            .Must(name => name!.Trim().Length <= AuthRules.DisplayNameMax)
            .WithMessage($"Name can be at most {AuthRules.DisplayNameMax} characters.");
    }
}

public sealed class PasswordChangeInputValidator : AbstractValidator<PasswordChangeInput>
{
    public PasswordChangeInputValidator()
    {
        RuleFor(input => input)
            .Must(input =>
                !string.IsNullOrWhiteSpace(input.Current)
                && !string.IsNullOrWhiteSpace(input.Next)
                && !string.IsNullOrWhiteSpace(input.Confirm))
            .WithMessage("Enter the current password and the new one twice.");

        When(input =>
            !string.IsNullOrWhiteSpace(input.Current)
            && !string.IsNullOrWhiteSpace(input.Next)
            && !string.IsNullOrWhiteSpace(input.Confirm), () =>
        {
            RuleFor(input => input.Next)
                .Must(password => password!.Length >= AuthRules.PasswordMin)
                .WithMessage($"Password must be at least {AuthRules.PasswordMin} characters.")
                .Must(password => password!.Length <= AuthRules.PasswordMax)
                .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.")
                .Must(AuthRules.IsStrongPassword)
                .WithMessage("Password needs an uppercase letter, a lowercase letter, a number, and a symbol.");
            RuleFor(input => input)
                .Must(input => string.Equals(input.Next, input.Confirm, StringComparison.Ordinal))
                .WithMessage("The new passwords do not match.");
            RuleFor(input => input)
                .Must(input => !string.Equals(input.Current, input.Next, StringComparison.Ordinal))
                .WithMessage("Choose a password that is different from the current one.");
        });
    }
}

public sealed class PasswordResetInputValidator : AbstractValidator<PasswordResetInput>
{
    public PasswordResetInputValidator()
    {
        RuleFor(input => input)
            .Must(input => !string.IsNullOrWhiteSpace(input.Next) && !string.IsNullOrWhiteSpace(input.Confirm))
            .WithMessage("Enter the new password twice.");

        When(input => !string.IsNullOrWhiteSpace(input.Next) && !string.IsNullOrWhiteSpace(input.Confirm), () =>
        {
            RuleFor(input => input.Next)
                .Must(password => password!.Length >= AuthRules.PasswordMin)
                .WithMessage($"Password must be at least {AuthRules.PasswordMin} characters.")
                .Must(password => password!.Length <= AuthRules.PasswordMax)
                .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.")
                .Must(AuthRules.IsStrongPassword)
                .WithMessage("Password needs an uppercase letter, a lowercase letter, a number, and a symbol.");
            RuleFor(input => input)
                .Must(input => string.Equals(input.Next, input.Confirm, StringComparison.Ordinal))
                .WithMessage("The new passwords do not match.");
        });
    }
}

public sealed class ResendConfirmationInputValidator : AbstractValidator<ResendConfirmationInput>
{
    public ResendConfirmationInputValidator()
    {
        RuleFor(input => input.Email)
            .Must(AuthRules.IsEmail)
            .WithMessage("Enter a valid email.");
    }
}

public sealed class OnboardingInputValidator : AbstractValidator<OnboardingInput>
{
    public OnboardingInputValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleFor(input => input.DisplayName)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Enter a name for this vault.");
        RuleFor(input => input.DisplayName)
            .Must(name => name!.Trim().Length <= AuthRules.DisplayNameMax)
            .WithMessage($"Name can be at most {AuthRules.DisplayNameMax} characters.");
        RuleFor(input => input.Language)
            .Must(lang => lang is "sk" or "en")
            .WithMessage("Choose Slovak or English.");
        RuleFor(input => input.Theme)
            .Must(theme => theme is "light" or "dark")
            .WithMessage("Choose a light or dark vault.");
        RuleFor(input => input.TimeZoneId)
            .Must(AuthRules.IsTimeZone)
            .WithMessage("Choose a valid time zone.");
        RuleFor(input => input.WeekStartsOn)
            .InclusiveBetween(0, 6)
            .WithMessage("Choose the day your week starts.");
        RuleFor(input => input.WorkdayStart)
            .Must(AuthRules.IsClock)
            .WithMessage("Enter a workday start as HH:mm.");
        RuleFor(input => input.WorkdayEnd)
            .Must(AuthRules.IsClock)
            .WithMessage("Enter a workday end as HH:mm.");
        RuleFor(input => input)
            .Must(input => TimeOnly.ParseExact(input.WorkdayEnd!, "HH:mm") > TimeOnly.ParseExact(input.WorkdayStart!, "HH:mm"))
            .WithMessage("The workday needs to end after it starts.");
        RuleFor(input => input.Focus)
            .Must(focus => AuthRules.FocusChoices.Contains(focus))
            .WithMessage("Choose what this vault is for.");
    }
}
