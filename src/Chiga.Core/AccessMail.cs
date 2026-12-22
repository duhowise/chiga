namespace Chiga.Core;

/// <summary>
/// The two access emails (CHIGA-D-132): verifying an address and a password
/// reset code. Plain text, no links — a feature-phone mail client reads it and
/// a fishing mail cannot copy a brand button. The code never appears in a
/// subject line.
/// </summary>
public static class AccessMail
{
    public const string VerifySubject = "NsuoSika · Verify email";
    public const string ResetSubject = "NsuoSika · Reset password";

    public static AccessMailMessage Verify(string shopName, string email, string code)
        => new(
            email,
            VerifySubject,
            Body(shopName)
            + "\n\n"
            + "Your email code is " + code + ".\n"
            + "It expires in " + Minutes + " minutes.\n"
            + "If you did not ask for this, ignore this email.\n");

    public static AccessMailMessage Reset(string shopName, string email, string login, string code)
        => new(
            email,
            ResetSubject,
            Body(shopName)
            + "\n\n"
            + "A password reset was asked for " + login + ".\n"
            + "Your reset code is " + code + ".\n"
            + "It expires in " + Minutes + " minutes.\n"
            + "All sessions are signed out when the code is used.\n"
            + "If you did not ask for this, ignore this email.\n");

    private static int Minutes => (int)AccessStore.CodeLifetime.TotalMinutes;

    private static string Body(string shopName)
        => string.IsNullOrWhiteSpace(shopName) ? "NsuoSika" : shopName.Trim();
}
