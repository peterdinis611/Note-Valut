using System.Net.Mail;
using FluentValidation;

namespace NoteValut.Application.Validation;

public static class AuthRules
{
    public const int PasswordMin = 8;
    public const int PasswordMax = 128;
    public const int DisplayNameMax = 80;
    public const int EmailMax = 256;

    private static readonly LoginInputValidator LoginValidator = new();
    private static readonly RegisterInputValidator RegisterValidator = new();
    private static readonly DisplayNameInputValidator DisplayNameValidator = new();
    private static readonly PasswordChangeInputValidator PasswordChangeValidator = new();
    private static readonly ResendConfirmationInputValidator ResendValidator = new();

    public static List<string> ValidateLogin(string? email, string? password) =>
        ValidationMessages.From(LoginValidator.Validate(new LoginInput(email, password)));

    public static List<string> ValidateRegister(string? email, string? password, string? displayName) =>
        ValidationMessages.From(RegisterValidator.Validate(new RegisterInput(email, password, displayName)));

    public static List<string> ValidateDisplayName(string? displayName) =>
        ValidationMessages.From(DisplayNameValidator.Validate(new DisplayNameInput(displayName)));

    public static List<string> ValidatePasswordChange(string? current, string? next, string? confirm) =>
        ValidationMessages.From(PasswordChangeValidator.Validate(new PasswordChangeInput(current, next, confirm)));

    public static List<string> ValidateResend(string? email) =>
        ValidationMessages.From(ResendValidator.Validate(new ResendConfirmationInput(email)));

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

    public static bool IsEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var value = email.Trim();
        if (value.Length > EmailMax)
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
                .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.");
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
                .WithMessage($"Password can be at most {AuthRules.PasswordMax} characters.");
            RuleFor(input => input)
                .Must(input => string.Equals(input.Next, input.Confirm, StringComparison.Ordinal))
                .WithMessage("The new passwords do not match.");
            RuleFor(input => input)
                .Must(input => !string.Equals(input.Current, input.Next, StringComparison.Ordinal))
                .WithMessage("Choose a password that is different from the current one.");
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
