using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class AuthRulesTests
{
    [Fact]
    public void Login_requires_email_and_password()
    {
        var errors = AuthRules.ValidateLogin(" ", "");
        Assert.Contains("Enter an email and password.", errors);
    }

    [Fact]
    public void Login_rejects_overlong_password()
    {
        var errors = AuthRules.ValidateLogin("ada@example.com", new string('a', AuthRules.PasswordMax + 1));
        Assert.Contains($"Password can be at most {AuthRules.PasswordMax} characters.", errors);
    }

    [Fact]
    public void Register_accepts_a_normal_account()
    {
        var errors = AuthRules.ValidateRegister("ada@example.com", "NoteValut1!", "Ada");
        Assert.Empty(errors);
    }

    [Fact]
    public void Register_rejects_a_password_without_a_symbol()
    {
        var errors = AuthRules.ValidateRegister("ada@example.com", "NoteValut1", "Ada");
        Assert.Contains("Password needs an uppercase letter, a lowercase letter, a number, and a symbol.", errors);
    }

    [Fact]
    public void Register_rejects_invalid_email()
    {
        var errors = AuthRules.ValidateRegister("ada.example.com", "NoteValut1!", "Ada");
        Assert.Contains("Enter a valid email.", errors);
    }

    [Fact]
    public void Register_rejects_long_display_name()
    {
        var errors = AuthRules.ValidateRegister("ada@example.com", "NoteValut1!", new string('A', AuthRules.DisplayNameMax + 1));
        Assert.Contains($"Name can be at most {AuthRules.DisplayNameMax} characters.", errors);
    }

    [Theory]
    [InlineData("Enter an email and password.", "missing")]
    [InlineData("Enter a valid email.", "email")]
    [InlineData("Password must be at least 8 characters.", "password")]
    [InlineData("That email already has a workspace.", "exists")]
    [InlineData("Name can be at most 80 characters.", "name")]
    [InlineData("Something else", "1")]
    public void Register_error_codes_match_messages(string error, string code)
    {
        Assert.Equal(code, AuthRules.RegisterErrorCode([error]));
    }

    [Fact]
    public void Display_name_is_required()
    {
        var errors = AuthRules.ValidateDisplayName("  ");
        Assert.Contains("Enter a name for this vault.", errors);
    }

    [Fact]
    public void Profile_accepts_optional_details_and_a_clock()
    {
        var errors = AuthRules.ValidateProfile("Ada", "Archivist", "Keeps the shelves.", "Košice", "12h");
        Assert.Empty(errors);
    }

    [Fact]
    public void Profile_rejects_a_long_bio_and_an_unknown_clock()
    {
        var errors = AuthRules.ValidateProfile("Ada", "Archivist", new string('x', AuthRules.BioMax + 1), "Košice", "ampm");
        Assert.Contains($"Bio can be at most {AuthRules.BioMax} characters.", errors);
        Assert.Contains("Choose a 24-hour or 12-hour clock.", errors);
    }

    [Fact]
    public void Password_change_requires_matching_new_passwords()
    {
        var errors = AuthRules.ValidatePasswordChange("NoteValut1!", "NoteValut2!", "NoteValut3!");
        Assert.Contains("The new passwords do not match.", errors);
    }

    [Fact]
    public void Password_change_rejects_reusing_the_current_password()
    {
        var errors = AuthRules.ValidatePasswordChange("NoteValut1!", "NoteValut1!", "NoteValut1!");
        Assert.Contains("Choose a password that is different from the current one.", errors);
    }

    [Fact]
    public void Resend_requires_a_valid_email()
    {
        var errors = AuthRules.ValidateResend("not-an-email");
        Assert.Contains("Enter a valid email.", errors);
    }

    [Fact]
    public void Onboarding_accepts_a_complete_profile()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding());
        Assert.Empty(errors);
    }

    [Fact]
    public void Onboarding_rejects_unknown_language()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { Language = "de" });
        Assert.Contains("Choose Slovak or English.", errors);
    }

    [Fact]
    public void Onboarding_rejects_unknown_theme()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { Theme = "sepia" });
        Assert.Contains("Choose a light or dark vault.", errors);
    }

    [Fact]
    public void Onboarding_rejects_unknown_timezone()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { TimeZoneId = "Not/AZone" });
        Assert.Contains("Choose a valid time zone.", errors);
    }

    [Fact]
    public void Onboarding_rejects_week_start_outside_range()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { WeekStartsOn = 9 });
        Assert.Contains("Choose the day your week starts.", errors);
    }

    [Fact]
    public void Onboarding_requires_clock_format()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { WorkdayStart = "9:00" });
        Assert.Contains("Enter a workday start as HH:mm.", errors);
    }

    [Fact]
    public void Onboarding_requires_workday_end_after_start()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { WorkdayStart = "17:00", WorkdayEnd = "09:00" });
        Assert.Contains("The workday needs to end after it starts.", errors);
    }

    [Fact]
    public void Onboarding_rejects_unknown_focus()
    {
        var errors = AuthRules.ValidateOnboarding(ValidOnboarding() with { Focus = "gaming" });
        Assert.Contains("Choose what this vault is for.", errors);
    }

    [Theory]
    [InlineData("09:00", true)]
    [InlineData("23:59", true)]
    [InlineData("9:00", false)]
    [InlineData("24:00", false)]
    [InlineData("", false)]
    public void Clock_values_use_hh_mm(string value, bool expected)
    {
        Assert.Equal(expected, AuthRules.IsClock(value));
    }

    [Theory]
    [InlineData("Europe/Bratislava", true)]
    [InlineData("UTC", true)]
    [InlineData("Not/AZone", false)]
    [InlineData("", false)]
    public void Time_zones_must_exist_on_the_machine(string value, bool expected)
    {
        Assert.Equal(expected, AuthRules.IsTimeZone(value));
    }

    [Theory]
    [InlineData("ada@example.com", true)]
    [InlineData("Ada <ada@example.com>", false)]
    [InlineData("ada@", false)]
    [InlineData("", false)]
    [InlineData("аda@example.com", false)]
    [InlineData("ada@example.com\u200b", false)]
    public void Emails_must_be_plain_addresses(string value, bool expected)
    {
        Assert.Equal(expected, AuthRules.IsEmail(value));
    }

    private static OnboardingInput ValidOnboarding() =>
        new("Ada Lovelace", "sk", "dark", "Europe/Bratislava", 1, "09:00", "17:00", "mixed");
}
