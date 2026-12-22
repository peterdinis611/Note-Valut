using Microsoft.AspNetCore.Components.Authorization;

namespace NoteValut.Web.Auth;

public sealed record UserClockSnapshot(DateOnly Today, int Hour, TimeZoneInfo Zone, int WeekStartsOn, string WorkdayStart, string WorkdayEnd, string ClockFormat = "24h")
{
    public string Format(DateTime value, IFormatProvider? culture = null) =>
        ClockFormat == "12h"
            ? value.ToString("h:mm tt", culture)
            : value.ToString("HH:mm", culture);
}

public sealed class UserClock(JwtTokenService tokens, AuthenticationStateProvider auth)
{
    public async Task<UserClockSnapshot> LoadAsync()
    {
        var userId = await auth.RequireUserIdAsync();
        var profile = await tokens.GetOnboardingProfileAsync(userId);
        var account = await tokens.GetUserAsync(userId);
        var zone = Resolve(profile?.TimeZoneId);
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        return new UserClockSnapshot(
            DateOnly.FromDateTime(now.DateTime),
            now.Hour,
            zone,
            profile?.WeekStartsOn ?? 1,
            profile?.WorkdayStart ?? "09:00",
            profile?.WorkdayEnd ?? "17:00",
            account?.ClockFormat == "12h" ? "12h" : "24h");
    }

    public static TimeZoneInfo Resolve(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.Local;
    }

    public static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
