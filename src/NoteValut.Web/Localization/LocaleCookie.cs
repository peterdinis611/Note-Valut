using System.Globalization;

namespace NoteValut.Web.Localization;

public static class LocaleCookie
{
    public const string Name = "nv-lang";

    public static string Read(HttpContext? http)
    {
        var requested = http?.Request.Query["lang"].ToString();
        if (requested is "sk" or "en")
        {
            return requested;
        }

        var stored = http?.Request.Cookies[Name];
        if (stored is "sk" or "en")
        {
            return stored;
        }

        var header = http?.Request.Headers.AcceptLanguage.ToString() ?? "";
        return header.StartsWith("sk", StringComparison.OrdinalIgnoreCase) ? "sk" : "en";
    }

    public static CultureInfo Culture(string lang) =>
        CultureInfo.GetCultureInfo(lang == "sk" ? "sk-SK" : "en-GB");

    public static void Write(HttpResponse response, string lang)
    {
        response.Cookies.Append(Name, lang == "sk" ? "sk" : "en", new CookieOptions
        {
            Path = "/",
            MaxAge = TimeSpan.FromDays(365),
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            HttpOnly = false
        });
    }
}
