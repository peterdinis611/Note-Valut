using System.Globalization;

namespace NoteValut.Admin.Localization;

public sealed class AdminLocale
{
    public AdminLocale(IHttpContextAccessor http)
    {
        Lang = Read(http.HttpContext);
        Culture = CultureInfo.GetCultureInfo(Lang == "sk" ? "sk-SK" : "en-GB");
    }

    public string Lang { get; }
    public CultureInfo Culture { get; }
    public string HtmlLang => Lang == "sk" ? "sk" : "en";

    public string this[string key] => AdminCatalog.Text(Lang, key);

    public string T(string key, params object?[] args) => string.Format(Culture, this[key], args);

    public static string Read(HttpContext? http)
    {
        var query = http?.Request.Query["lang"].ToString();
        if (query is "sk" or "en")
        {
            return query;
        }

        var cookie = http?.Request.Cookies[Auth.AdminCookies.Lang];
        if (cookie is "sk" or "en")
        {
            return cookie;
        }

        var header = http?.Request.Headers.AcceptLanguage.ToString() ?? "";
        return header.StartsWith("sk", StringComparison.OrdinalIgnoreCase) ? "sk" : "en";
    }
}
