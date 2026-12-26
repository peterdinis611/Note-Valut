using Microsoft.AspNetCore.Identity;

namespace NoteValut.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
    public bool OnboardingCompleted { get; set; }
    public string TimeZoneId { get; set; } = string.Empty;
    public int WeekStartsOn { get; set; } = 1;
    public string WorkdayStart { get; set; } = "09:00";
    public string WorkdayEnd { get; set; } = "17:00";
    public string Focus { get; set; } = "mixed";
    public string Language { get; set; } = string.Empty;
    public string Theme { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string ClockFormat { get; set; } = "24h";
    public bool ReminderEmail { get; set; }
    public bool InboxEmail { get; set; } = true;
    public bool InboxBrowser { get; set; } = true;
}
