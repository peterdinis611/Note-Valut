using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace NoteValut.Web.Localization;

public sealed class Locale
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public Locale(IHttpContextAccessor http)
    {
        Lang = LocaleCookie.Read(http.HttpContext);
        Culture = LocaleCookie.Culture(Lang);
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
    }

    public string Lang { get; }
    public CultureInfo Culture { get; }
    public string HtmlLang => Lang == "sk" ? "sk" : "en";

    public string this[string key] => Catalog.Text(Lang, key);

    public string T(string key, params object?[] args) =>
        string.Format(Culture, this[key], args);

    public string Error(string? message) => Catalog.Error(Lang, message ?? "");

    public MarkupString Script() => new($"<script src=\"/i18n.js?lang={HtmlLang}\"></script>");

    public static string ScriptBody(string lang)
    {
        var chosen = lang == "sk" ? "sk" : "en";
        var payload = JsonSerializer.Serialize(new
        {
            lang = chosen,
            text = Catalog.All(chosen),
            errors = Catalog.ErrorMap(chosen)
        }, JsonOptions);
        return "window.__nvI18n=" + payload + ";" +
            "window.nvT=function(k){var a=[].slice.call(arguments,1);var t=window.__nvI18n&&window.__nvI18n.text&&window.__nvI18n.text[k]||k;return String(t).replace(/\\{(\\d+)\\}/g,function(_,i){return a[i]==null?'':String(a[i]);});};" +
            "window.nvErr=function(m){if(!m)return window.nvT('error.generic');if(!window.__nvI18n||window.__nvI18n.lang!=='sk')return m;var map=window.__nvI18n.errors||{};if(map[m])return map[m];var parts=String(m).split('. ').filter(Boolean);if(parts.length>1)return parts.map(function(part){var sentence=/\\.$/.test(part)?part:part+'.';return map[sentence]||sentence;}).join(' ');return m;};";
    }

    public string Href(string lang, string current)
    {
        var path = string.IsNullOrWhiteSpace(current) ? "/" : current;
        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return $"/locale/{(lang == "sk" ? "sk" : "en")}?redirect={Uri.EscapeDataString(path)}";
    }
}
