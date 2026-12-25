using System.Net;

namespace NoteValut.Web.Auth;

public static class AccountEmailTemplate
{
    private const string Font =
        "-apple-system,BlinkMacSystemFont,'Segoe UI',Helvetica,Arial,sans-serif";

    private const string Ink = "#37352f";
    private const string Muted = "#787774";
    private const string Line = "#e9e9e7";
    private const string Soft = "#f7f6f3";

    public static string Confirmation(string lang, string name, string link)
    {
        var sk = lang.StartsWith("sk", StringComparison.OrdinalIgnoreCase);
        string T(string slovak, string english) => WebUtility.HtmlEncode(sk ? slovak : english);

        var safeName = WebUtility.HtmlEncode(name?.Trim() ?? "");
        var safeLink = WebUtility.HtmlEncode(link);

        var greetingWord = T("Dobrý deň", "Hi");
        var hello = safeName.Length > 0 ? $"{greetingWord}, {safeName}," : $"{greetingWord},";

        var title = T("Potvrďte svoj účet", "Confirm your account");
        var steps =
            Todo(true, T("Vytvoriť účet", "Create your account")) +
            Todo(false, T("Potvrdiť e-mailovú adresu", "Confirm your email address")) +
            Todo(false, T("Napísať prvú poznámku", "Write your first note"));

        return $$"""
            <!DOCTYPE html>
            <html lang="{{(sk ? "sk" : "en")}}">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <meta name="color-scheme" content="light" />
              <title>{{title}}</title>
              <style>
                @media only screen and (max-width: 600px) {
                  .page { padding: 24px 20px !important; }
                  .title { font-size: 28px !important; }
                }
              </style>
            </head>
            <body style="margin:0;padding:0;background:#ffffff;color:{{Ink}};">
              <div style="display:none;max-height:0;overflow:hidden;opacity:0;">{{T("Ostáva jeden krok: potvrďte svoj e-mail.", "One step left: confirm your email.")}}</div>
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
                <tr>
                  <td align="center">
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:580px;">
                      <tr>
                        <td class="page" align="left" style="padding:48px 32px;font-family:{{Font}};font-size:16px;line-height:1.6;color:{{Ink}};">

                          <p style="margin:0 0 32px;font-size:14px;color:{{Muted}};">🗄️&nbsp; Note-Valut&nbsp; / &nbsp;{{T("Účet", "Account")}}</p>

                          <div style="font-size:52px;line-height:1;margin:0 0 16px;">🔐</div>
                          <h1 class="title" style="margin:0 0 24px;font-size:36px;line-height:1.2;font-weight:700;">{{title}}</h1>

                          <p style="margin:0 0 8px;">{{hello}}</p>
                          <p style="margin:0 0 24px;">{{T("váš trezor je takmer pripravený. Potvrďte e-mailovú adresu a môžete začať.", "your vault is almost ready. Confirm your email address to get started.")}}</p>

                          <table role="presentation" cellpadding="0" cellspacing="0" style="margin:0 0 32px;">
                            <tr>
                              <td bgcolor="#2383e2" style="border-radius:6px;">
                                <a href="{{safeLink}}" style="display:inline-block;padding:11px 20px;font-size:15px;font-weight:600;color:#ffffff;text-decoration:none;">{{T("Potvrdiť účet", "Confirm account")}}</a>
                              </td>
                            </tr>
                          </table>

                          <p style="margin:0 0 8px;font-size:18px;font-weight:600;">{{T("Ako začať", "Getting started")}}</p>
                          <table role="presentation" cellpadding="0" cellspacing="0" style="margin:0 0 24px;">
                            {{steps}}
                          </table>

                          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin:0 0 24px;">
                            <tr>
                              <td valign="top" width="28" bgcolor="{{Soft}}" style="padding:16px 0 16px 16px;border-radius:6px 0 0 6px;">💡</td>
                              <td bgcolor="{{Soft}}" style="padding:16px;font-size:14px;border-radius:0 6px 6px 0;">{{T("Ak ste si účet nevytvorili, túto správu môžete ignorovať.", "If you did not create this account, you can ignore this message.")}}</td>
                            </tr>
                          </table>

                          <div style="border-top:1px solid {{Line}};padding-top:20px;font-size:13px;color:{{Muted}};">
                            <p style="margin:0 0 6px;">{{T("Ak tlačidlo nefunguje, otvorte tento odkaz:", "If the button does not work, open this link:")}}</p>
                            <p style="margin:0 0 24px;word-break:break-all;"><a href="{{safeLink}}" style="color:{{Muted}};">{{safeLink}}</a></p>
                            <p style="margin:0;">{{T("Note-Valut · osobný trezor", "Note-Valut · personal vault")}}</p>
                          </div>

                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    public static string Reset(string lang, string name, string link)
    {
        var sk = lang.StartsWith("sk", StringComparison.OrdinalIgnoreCase);
        string T(string slovak, string english) => WebUtility.HtmlEncode(sk ? slovak : english);

        var safeName = WebUtility.HtmlEncode(name?.Trim() ?? "");
        var safeLink = WebUtility.HtmlEncode(link);
        var greetingWord = T("Dobrý deň", "Hi");
        var hello = safeName.Length > 0 ? $"{greetingWord}, {safeName}," : $"{greetingWord},";
        var title = T("Nastavte nové heslo", "Set a new password");

        return $$"""
            <!DOCTYPE html>
            <html lang="{{(sk ? "sk" : "en")}}">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{{title}}</title>
            </head>
            <body style="margin:0;padding:0;background:#ffffff;color:{{Ink}};">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
                <tr>
                  <td align="center">
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:580px;">
                      <tr>
                        <td style="padding:48px 32px;font-family:{{Font}};font-size:16px;line-height:1.6;color:{{Ink}};">
                          <p style="margin:0 0 32px;font-size:14px;color:{{Muted}};">Note-Valut</p>
                          <h1 style="margin:0 0 24px;font-size:32px;line-height:1.2;">{{title}}</h1>
                          <p style="margin:0 0 8px;">{{hello}}</p>
                          <p style="margin:0 0 24px;">{{T("otvorte odkaz a zvoľte nové heslo. Staré relácie sa potom zatvoria.", "open the link and choose a new password. Other sessions will then close.")}}</p>
                          <p style="margin:0 0 24px;"><a href="{{safeLink}}" style="display:inline-block;padding:11px 20px;background:#2383e2;color:#ffffff;text-decoration:none;border-radius:6px;font-weight:600;">{{T("Obnoviť heslo", "Reset password")}}</a></p>
                          <p style="margin:0 0 8px;font-size:13px;color:{{Muted}};">{{T("Ak tlačidlo nefunguje, otvorte tento odkaz:", "If the button does not work, open this link:")}}</p>
                          <p style="margin:0;word-break:break-all;font-size:13px;"><a href="{{safeLink}}" style="color:{{Muted}};">{{safeLink}}</a></p>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    // Jeden riadok zoznamu úloh v štýle Notion. Text musí byť už HTML-enkódovaný.
    private static string Todo(bool done, string text)
    {
        var box = done ? "☑" : "☐";
        var boxColor = done ? "#2383e2" : Ink;
        var textStyle = done ? $"color:{Muted};text-decoration:line-through;" : $"color:{Ink};";

        return $"""
            <tr>
              <td valign="top" width="28" style="font-size:18px;line-height:28px;color:{boxColor};">{box}</td>
              <td style="font-family:{Font};font-size:16px;line-height:28px;{textStyle}">{text}</td>
            </tr>
            """;
    }
}