using System.Text;

namespace Chiga.Core;

/// <summary>
/// The outbound access emails (CHIGA-D-132 · CHIGA-D-139): verifying an
/// address, a password reset code and the platform test email. Every message
/// is a branded HTML template with a plain-text fallback. Neither carries a
/// link, an image or a button — a feature-phone mail client can still read
/// the code and a fishing mail cannot copy a branded action. The code never
/// appears in a subject line.
/// </summary>
public static class AccessMail
{
    public const string VerifySubject = "Chiga · Verify email";
    public const string ResetSubject = "Chiga · Reset password";
    public const string TestSubject = "Chiga · Test email";
    public const string SetupFollowUpSubject = "Chiga · Finish setup";

    public static AccessMailMessage Verify(string shopName, string email, string code)
    {
        var shop = Clean(shopName);
        var context = shop.Length == 0 ? "Chiga" : shop;
        return new(
            email,
            VerifySubject,
            Body(shopName)
            + "\n\n"
            + "Your email code is " + code + ".\n"
            + "It expires in " + Minutes + " minutes.\n"
            + "If you did not ask for this, ignore this email.\n",
            Layout(
                title: "Verify your email",
                preheader: "Your Chiga verification code is " + code + " · expires in " + Minutes + " minutes",
                shop: shop,
                heading: "Verify your email",
                paragraphs: new[]
                {
                    "Enter this code in Chiga for " + context + " to verify this address.",
                },
                code: code,
                codeNote: "Expires in " + Minutes + " minutes · one use only",
                details: null,
                footnotes: new[]
                {
                    "If you did not ask for this, ignore this email. Nobody can use the code without access to this inbox.",
                }));
    }

    public static AccessMailMessage Reset(string shopName, string email, string login, string code)
    {
        var shop = Clean(shopName);
        var context = shop.Length == 0 ? "Chiga" : shop;
        var account = Clean(login);
        return new(
            email,
            ResetSubject,
            Body(shopName)
            + "\n\n"
            + "A password reset was asked for " + account + ".\n"
            + "Your reset code is " + code + ".\n"
            + "It expires in " + Minutes + " minutes.\n"
            + "All sessions are signed out when the code is used.\n"
            + "If you did not ask for this, ignore this email.\n",
            Layout(
                title: "Reset your password",
                preheader: "Your Chiga reset code is " + code + " · expires in " + Minutes + " minutes",
                shop: shop,
                heading: "Reset your password",
                paragraphs: new[]
                {
                    "A password reset was asked for " + account + " on " + context + ".",
                    "Enter this code to choose a new password. All sessions are signed out when the code is used.",
                },
                code: code,
                codeNote: "Expires in " + Minutes + " minutes · one use only",
                details: null,
                footnotes: new[]
                {
                    "If you did not ask for this, ignore this email; the password stays the same.",
                }));
    }

    public static AccessMailMessage Test(string email, string from)
    {
        var sender = Clean(from);
        return new(
            email,
            TestSubject,
            "Chiga access mail test.\n"
            + "Sender: " + sender + ".\n",
            Layout(
                title: "Test email",
                preheader: "Chiga outbound mail works with this sender",
                shop: string.Empty,
                heading: "Test email",
                paragraphs: new[]
                {
                    "Outbound mail from Chiga works. This message was sent from the platform Mail screen to confirm the saved sender and key.",
                },
                code: null,
                codeNote: null,
                details: new[]
                {
                    ("Sender", sender),
                    ("Purpose", "Platform mail test"),
                },
                footnotes: new[]
                {
                    "If you did not expect this message, the platform operator sent it from the Mail screen.",
                }));
    }

    public static AccessMailMessage SetupFollowUp(string shopName, string email)
    {
        var shop = Clean(shopName);
        var context = shop.Length == 0 ? "Chiga" : shop;
        var address = Clean(email);
        return new(
            email,
            SetupFollowUpSubject,
            Body(shopName)
            + "\n\n"
            + "Your shop setup on Chiga was started for " + address + " and not finished.\n"
            + "Open Chiga Setup and send a new email code to this address to finish the four steps.\n"
            + "If you did not start a shop setup, ignore this email.\n",
            Layout(
                title: "Finish setup",
                preheader: "Your Chiga shop setup was started and not finished",
                shop: shop,
                heading: "Finish setup",
                paragraphs: new[]
                {
                    "A shop setup on " + context + " was started for " + address + " and not finished.",
                    "Open Chiga Setup, send a new email code to this address and finish the four steps: shop, owner, sachet line and money.",
                },
                code: null,
                codeNote: null,
                details: new[]
                {
                    ("Shop", context),
                    ("Email", address),
                    ("Status", "Setup not finished"),
                },
                footnotes: new[]
                {
                    "If you did not start a shop setup, ignore this email. No shop is opened until the wizard is finished.",
                }));
    }

    private static int Minutes => (int)AccessStore.CodeLifetime.TotalMinutes;

    private static string Body(string shopName)
        => string.IsNullOrWhiteSpace(shopName) ? "Chiga" : shopName.Trim();

    private static string Clean(string? value) => (value ?? string.Empty).Trim();

    private static string Layout(
        string title,
        string preheader,
        string shop,
        string heading,
        string[] paragraphs,
        string? code,
        string? codeNote,
        (string Label, string Value)[]? details,
        string[] footnotes)
    {
        var html = new StringBuilder(4096);
        html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n");
        html.Append("<meta charset=\"utf-8\">\n");
        html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        html.Append("<meta name=\"color-scheme\" content=\"light\">\n");
        html.Append("<meta name=\"supported-color-schemes\" content=\"light\">\n");
        html.Append("<title>").Append(E(title)).Append("</title>\n");
        html.Append("</head>\n");
        html.Append("<body style=\"margin:0;padding:0;background:#f5f5f5;color:#0a0a0a;"
            + "font-family:Inter,ui-sans-serif,system-ui,-apple-system,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;"
            + "-webkit-font-smoothing:antialiased;\">\n");
        html.Append("<div style=\"display:none;font-size:1px;line-height:1px;max-height:0;max-width:0;"
            + "opacity:0;overflow:hidden;mso-hide:all;color:#f5f5f5;\">")
            .Append(E(preheader))
            .Append("&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;&nbsp;&zwnj;</div>\n");
        html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background:#f5f5f5;\">\n");
        html.Append("<tr><td align=\"center\" style=\"padding:32px 16px;\">\n");
        html.Append("<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" ")
            .Append("style=\"width:100%;max-width:600px;background:#ffffff;border:1px solid #e4e4e7;border-radius:8px;overflow:hidden;\">\n");
        html.Append("<tr><td style=\"padding:0;background:#18181b;height:4px;line-height:4px;font-size:0;\">&nbsp;</td></tr>\n");
        html.Append("<tr><td style=\"padding:28px 32px 0 32px;\">\n");
        html.Append("<div style=\"font-size:18px;font-weight:600;line-height:1.2;color:#0a0a0a;\">Chiga</div>\n");
        if (shop.Length > 0)
        {
            html.Append("<div style=\"margin-top:4px;font-size:13px;line-height:1.5;color:#52525b;\">")
                .Append(E(shop))
                .Append("</div>\n");
        }
        html.Append("</td></tr>\n");
        html.Append("<tr><td style=\"padding:28px 32px 0 32px;\">\n");
        html.Append("<h1 style=\"margin:0;font-size:24px;font-weight:600;line-height:1.25;color:#0a0a0a;\">")
            .Append(E(heading))
            .Append("</h1>\n");
        foreach (var paragraph in paragraphs)
        {
            html.Append("<p style=\"margin:12px 0 0 0;font-size:14px;line-height:1.6;color:#52525b;\">")
                .Append(E(paragraph))
                .Append("</p>\n");
        }
        html.Append("</td></tr>\n");
        if (!string.IsNullOrEmpty(code))
        {
            html.Append("<tr><td style=\"padding:24px 32px 0 32px;\">\n");
            html.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr>\n");
            html.Append("<td style=\"padding:14px 20px;background:#f5f5f5;border:1px solid #e4e4e7;border-radius:8px;"
                + "font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,'Liberation Mono',monospace;"
                + "font-size:30px;font-weight:600;line-height:1.1;letter-spacing:8px;color:#0a0a0a;\">")
                .Append(E(code))
                .Append("</td></tr></table>\n");
            if (!string.IsNullOrEmpty(codeNote))
            {
                html.Append("<p style=\"margin:12px 0 0 0;font-size:13px;line-height:1.5;color:#52525b;\">")
                    .Append(E(codeNote))
                    .Append("</p>\n");
            }
            html.Append("</td></tr>\n");
        }
        if (details is { Length: > 0 })
        {
            html.Append("<tr><td style=\"padding:24px 32px 0 32px;\">\n");
            html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" ")
                .Append("style=\"background:#f5f5f5;border:1px solid #e4e4e7;border-radius:8px;\">\n");
            foreach (var (label, value) in details)
            {
                html.Append("<tr>\n");
                html.Append("<td style=\"padding:10px 16px;font-size:12px;line-height:1.5;color:#52525b;white-space:nowrap;vertical-align:top;width:96px;\">")
                    .Append(E(label))
                    .Append("</td>\n");
                html.Append("<td style=\"padding:10px 16px 10px 0;font-size:13px;line-height:1.5;color:#0a0a0a;word-break:break-word;\">")
                    .Append(E(value))
                    .Append("</td>\n");
                html.Append("</tr>\n");
            }
            html.Append("</table>\n</td></tr>\n");
        }
        foreach (var note in footnotes)
        {
            html.Append("<tr><td style=\"padding:24px 32px 0 32px;\">\n");
            html.Append("<p style=\"margin:0;font-size:13px;line-height:1.6;color:#52525b;\">")
                .Append(E(note))
                .Append("</p>\n");
            html.Append("</td></tr>\n");
        }
        html.Append("<tr><td style=\"padding:24px 32px 28px 32px;\">\n");
        html.Append("<div style=\"border-top:1px solid #e4e4e7;padding-top:16px;font-size:12px;line-height:1.6;color:#52525b;\">")
            .Append("Chiga · shop bookkeeping")
            .Append("<br>Automated message")
            .Append(" · do not reply")
            .Append("</div>\n");
        html.Append("</td></tr>\n");
        html.Append("</table>\n</td></tr>\n</table>\n</body>\n</html>");
        return html.ToString();
    }

    private static string E(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        var escaped = new StringBuilder(value.Length + 16);
        foreach (var c in value)
        {
            switch (c)
            {
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '"':
                    escaped.Append("&quot;");
                    break;
                case '\'':
                    escaped.Append("&#39;");
                    break;
                default:
                    escaped.Append(c);
                    break;
            }
        }
        return escaped.ToString();
    }
}
