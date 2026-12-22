using Microsoft.AspNetCore.Http;
using NoteValut.Web.Auth;
using NoteValut.Web.Localization;

namespace NoteValut.Web.Tests;

public class UserClockAndLocaleTests
{
    [Fact]
    public void Unknown_timezone_falls_back_to_local()
    {
        var zone = UserClock.Resolve("Not/AZone");
        Assert.Equal(TimeZoneInfo.Local.Id, zone.Id);
    }

    [Fact]
    public void Known_timezone_is_resolved()
    {
        var zone = UserClock.Resolve("UTC");
        Assert.Equal("UTC", zone.Id);
        var start = UserClock.StartOfDay(new DateOnly(2026, 12, 22), zone);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), start);
    }

    [Fact]
    public void Locale_cookie_wins_over_accept_language()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.AcceptLanguage = "sk";
        http.Request.Headers.Cookie = "nv-lang=en";
        Assert.Equal("en", LocaleCookie.Read(http));
    }

    [Fact]
    public void Slovak_accept_language_is_used_when_cookie_is_missing()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.AcceptLanguage = "sk-SK,sk;q=0.9";
        Assert.Equal("sk", LocaleCookie.Read(http));
    }
}
