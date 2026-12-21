using System.Net;

namespace NoteValut.Web.Auth;

public static class AccountEmailTemplate
{
    public static string Confirmation(string lang, string name, string link)
    {
        var slovak = lang == "sk";
        var safeName = WebUtility.HtmlEncode(name);
        var safeLink = WebUtility.HtmlEncode(link);
        var title = slovak ? "Potvrďte účet" : "Confirm your account";
        var hello = slovak ? $"Ahoj {safeName}," : $"Hi {safeName},";
        var lead = slovak
            ? "Trezor ostáva zatvorený, kým tento e-mail nepotvrdíte. Jedno kliknutie a priestor sa odomkne."
            : "The vault stays closed until this email is confirmed. One click unlocks the workspace.";
        var action = slovak ? "Potvrdiť účet" : "Confirm account";
        var fallback = slovak ? "Ak tlačidlo nefunguje, otvorte tento odkaz:" : "If the button does not work, open this link:";
        var ignore = slovak
            ? "Ak ste účet nezakladali, túto správu pokojne ignorujte."
            : "If you did not create this account, you can ignore this message.";
        var stamp = slovak ? "ČAKÁ NA PODPIS" : "AWAITING SIGNATURE";
        var foot = slovak ? "Note-Valut · osobný trezor" : "Note-Valut · personal vault";
        var preheader = slovak
            ? "Potvrďte e-mail a odomknite Note-Valut."
            : "Confirm your email and unlock Note-Valut.";

        return $$"""
            <!DOCTYPE html>
            <html lang="{{(slovak ? "sk" : "en")}}">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{{WebUtility.HtmlEncode(title)}}</title>
            </head>
            <body style="margin:0;padding:0;background:#e7dcc8;color:#1a1714;">
              <div style="display:none;max-height:0;overflow:hidden;opacity:0;">{{WebUtility.HtmlEncode(preheader)}}</div>
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#e7dcc8;">
                <tr>
                  <td align="center" style="padding:36px 16px 48px;">
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="width:100%;max-width:560px;background:#fbf7ef;border:1px solid #d9cdb8;">
                      <tr>
                        <td style="height:8px;background:#efc31a;font-size:0;line-height:0;">&nbsp;</td>
                      </tr>
                      <tr>
                        <td style="padding:0;">
                          <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:28px 32px 8px;">
                                <table role="presentation" cellpadding="0" cellspacing="0">
                                  <tr>
                                    <td style="width:36px;height:36px;background:#1a1714;color:#fbf7ef;font-family:Georgia,'Times New Roman',serif;font-size:13px;font-weight:700;text-align:center;line-height:36px;">NV</td>
                                    <td style="padding-left:12px;font-family:Georgia,'Times New Roman',serif;font-size:20px;letter-spacing:-0.03em;color:#1a1714;">Note-Valut</td>
                                  </tr>
                                </table>
                              </td>
                            </tr>
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:18px 32px 0;">
                                <p style="margin:0;font-family:'Trebuchet MS',sans-serif;font-size:12px;letter-spacing:0.16em;text-transform:uppercase;color:#8a8176;">{{stamp}}</p>
                                <h1 style="margin:10px 0 0;font-family:Georgia,'Times New Roman',serif;font-size:36px;line-height:1.05;letter-spacing:-0.04em;font-weight:700;color:#1a1714;">{{WebUtility.HtmlEncode(title)}}</h1>
                              </td>
                            </tr>
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:22px 32px 0;font-family:'Trebuchet MS',sans-serif;font-size:16px;line-height:1.55;color:#1a1714;">
                                <p style="margin:0 0 12px;">{{hello}}</p>
                                <p style="margin:0;">{{lead}}</p>
                              </td>
                            </tr>
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:28px 32px 8px;">
                                <table role="presentation" cellpadding="0" cellspacing="0">
                                  <tr>
                                    <td style="background:#1a1714;">
                                      <a href="{{safeLink}}" style="display:inline-block;padding:14px 22px;font-family:'Trebuchet MS',sans-serif;font-size:15px;font-weight:700;color:#fbf7ef;text-decoration:none;">{{WebUtility.HtmlEncode(action)}}</a>
                                    </td>
                                  </tr>
                                </table>
                              </td>
                            </tr>
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:18px 32px 0;font-family:'Trebuchet MS',sans-serif;font-size:13px;line-height:1.5;color:#6d665c;">
                                <p style="margin:0 0 8px;">{{fallback}}</p>
                                <p style="margin:0;word-break:break-all;"><a href="{{safeLink}}" style="color:#1a1714;">{{safeLink}}</a></p>
                              </td>
                            </tr>
                            <tr>
                              <td width="8" style="width:8px;background:#c44a3a;font-size:0;line-height:0;">&nbsp;</td>
                              <td style="padding:28px 32px 32px;font-family:'Trebuchet MS',sans-serif;font-size:13px;line-height:1.5;color:#8a8176;">
                                {{ignore}}
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                    </table>
                    <p style="margin:18px 0 0;font-family:Georgia,'Times New Roman',serif;font-size:13px;color:#6d665c;">{{foot}}</p>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }
}
