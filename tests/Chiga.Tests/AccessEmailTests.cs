using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class AccessEmailTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private const string OwnerLogin = "owner@chiga.local";
    private const string OwnerPassword = "correct-horse-battery";
    private const string OwnerEmail = "Owner@AdomOps.GH";
    private const string NormalizedEmail = "owner@adomops.gh";

    private static string WrongCode(string code)
        => code == "000000" ? "111111" : "000000";

    private static AccessRefusalException Refused(Action action)
        => Assert.Throws<AccessRefusalException>(action);

    [Fact]
    public void Email_Code_Verifies_An_Address_And_Records_The_Audit_Row()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        var owner = store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);

        var initial = store.GetEmailState(owner.Id);
        Assert.Null(initial.Email);
        Assert.Null(initial.Masked);
        Assert.False(initial.Verified);
        Assert.False(initial.Pending);

        var invalid = Refused(() => store.RequestEmailCode(owner.Id, "not-an-email"));
        Assert.Equal(400, invalid.Status);
        Assert.Equal("Email · invalid", invalid.State);
        Assert.Equal(
            "Email · invalid",
            Refused(() => store.RequestEmailCode(owner.Id, "owner@adomops")).State);

        var issued = store.RequestEmailCode(owner.Id, OwnerEmail);
        Assert.NotNull(issued);
        Assert.Equal(NormalizedEmail, issued!.Email);
        Assert.Equal(6, issued.Code.Length);
        Assert.All(issued.Code, c => Assert.True(char.IsAsciiDigit(c)));
        Assert.Equal("o***@adomops.gh", issued.Snapshot.Masked);
        Assert.False(issued.Snapshot.Verified);
        Assert.True(issued.Snapshot.Pending);

        // The code lives hashed in tenant_meta, never in clear text.
        var stored = db.Exec(
            "SELECT value FROM tenant_meta WHERE key = ?",
            "access.email." + owner.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Rows.Single().GetString("value");
        Assert.DoesNotContain(issued.Code, stored);
        Assert.Contains(NormalizedEmail, stored);

        var wrong = Refused(() => store.VerifyEmailCode(owner.Id, WrongCode(issued.Code)));
        Assert.Equal(422, wrong.Status);
        Assert.Equal("Email code · invalid", wrong.State);

        var verified = store.VerifyEmailCode(owner.Id, " " + issued.Code + " ");
        Assert.True(verified.Verified);
        Assert.Equal(NormalizedEmail, verified.Email);
        Assert.Equal("o***@adomops.gh", verified.Masked);
        Assert.Equal(now.ToString("O"), verified.VerifiedAt);
        Assert.False(verified.Pending);

        var state = store.GetEmailState(owner.Id);
        Assert.True(state.Verified);
        Assert.False(state.Pending);

        // Same address already verified: no second mail.
        Assert.Null(store.RequestEmailCode(owner.Id, OwnerEmail));

        var audit = db.Exec(
            "SELECT actor, object, action, reason, kind FROM audit_trail ORDER BY id").Rows
            .Single();
        Assert.Equal("Auntie Akos", audit.GetString("actor"));
        Assert.Equal("Access", audit.GetString("object"));
        Assert.Equal("Email verified", audit.GetString("action"));
        Assert.Equal(NormalizedEmail, audit.GetString("reason"));
        Assert.Equal("access_email", audit.GetString("kind"));
    }

    [Fact]
    public void Email_Code_Expires_After_Fifteen_Minutes_And_Locks_After_Five_Wrong_Tries()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        var owner = store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);

        var issued = store.RequestEmailCode(owner.Id, OwnerEmail)!;
        now = now.Add(AccessStore.CodeLifetime).Add(TimeSpan.FromSeconds(1));
        var expired = Refused(() => store.VerifyEmailCode(owner.Id, issued.Code));
        Assert.Equal(422, expired.Status);
        Assert.Equal("Email code · expired", expired.State);
        Assert.False(store.GetEmailState(owner.Id).Pending);

        var second = store.RequestEmailCode(owner.Id, OwnerEmail)!;
        for (var attempt = 0; attempt < AccessStore.MaxCodeAttempts; attempt++)
        {
            var wrong = Refused(() => store.VerifyEmailCode(owner.Id, WrongCode(second.Code)));
            Assert.Equal("Email code · invalid", wrong.State);
        }

        // The fifth miss clears the pending code, so even the right code fails.
        var afterLock = Refused(() => store.VerifyEmailCode(owner.Id, second.Code));
        Assert.Equal("Email code · invalid", afterLock.State);

        // Three codes an hour, then the next request is refused until the hour
        // turns.
        now = FixedNow.Add(TimeSpan.FromHours(2));
        Assert.NotNull(store.RequestEmailCode(owner.Id, "first@adomops.gh"));
        Assert.NotNull(store.RequestEmailCode(owner.Id, "second@adomops.gh"));
        Assert.NotNull(store.RequestEmailCode(owner.Id, "third@adomops.gh"));
        var throttled = Refused(() => store.RequestEmailCode(owner.Id, "fourth@adomops.gh"));
        Assert.Equal(429, throttled.Status);
        Assert.Equal("Email · too many codes", throttled.State);

        now = now.Add(TimeSpan.FromHours(1));
        Assert.NotNull(store.RequestEmailCode(owner.Id, "fourth@adomops.gh"));
    }

    [Fact]
    public void Forgot_And_Reset_Changes_The_Password_Revokes_Sessions_And_Spends_The_Code()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        var owner = store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);
        var session = store.SignIn(OwnerLogin, OwnerPassword, "browser")!;
        var asked = store.RequestEmailCode(owner.Id, OwnerEmail)!;
        store.VerifyEmailCode(owner.Id, asked.Code);

        Assert.Null(store.RequestPasswordReset("nobody@chiga.local"));
        store.CreateUser("Yaw Mensah", "yaw@chiga.local", "yaw-pass-1");
        Assert.Null(store.RequestPasswordReset("yaw@chiga.local"));

        var issued = store.RequestPasswordReset(OwnerLogin);
        Assert.NotNull(issued);
        Assert.Equal(NormalizedEmail, issued!.Email);
        Assert.Equal(OwnerLogin, issued.Login);
        Assert.Equal(6, issued.Code.Length);

        var wrong = Refused(() => store.ResetPassword(OwnerLogin, WrongCode(issued.Code), "new-owner-pass", null));
        Assert.Equal(422, wrong.Status);
        Assert.Equal("Reset code · invalid", wrong.State);

        store.ResetPassword(" Owner@Chiga.Local ", issued.Code, "new-owner-pass", null);

        Assert.Null(store.SignIn(OwnerLogin, OwnerPassword, "browser"));
        var next = store.SignIn(OwnerLogin, "new-owner-pass", "browser");
        Assert.NotNull(next);
        Assert.Equal(AccessSessionState.Expired, store.LookupSession(session.SessionToken).State);

        var spent = Refused(() => store.ResetPassword(OwnerLogin, issued.Code, "another-pass", null));
        Assert.Equal("Reset code · invalid", spent.State);

        var audit = db.Exec(
            "SELECT actor, object, action, reason, document, kind FROM audit_trail " +
            "WHERE kind = 'access_reset' ORDER BY id").Rows
            .Single();
        Assert.Equal("Auntie Akos", audit.GetString("actor"));
        Assert.Equal("Access", audit.GetString("object"));
        Assert.Equal("Password reset", audit.GetString("action"));
        Assert.Equal("Email code · sessions signed out", audit.GetString("reason"));
        Assert.Equal("o***@adomops.gh", audit.GetString("document"));
        Assert.Equal("access_reset", audit.GetString("kind"));

        // Three requests an hour, then the fourth is refused — and an unknown
        // login is refused on the same count, so the throttle never tells a
        // missing login from a real one (CHIGA-D-150).
        Assert.NotNull(store.RequestPasswordReset(OwnerLogin));
        Assert.NotNull(store.RequestPasswordReset(OwnerLogin));
        var throttled = Refused(() => store.RequestPasswordReset(OwnerLogin));
        Assert.Equal(429, throttled.Status);
        Assert.Equal("Reset · too many codes", throttled.State);
        Assert.Null(store.RequestPasswordReset("nobody@chiga.local"));
        Assert.Null(store.RequestPasswordReset("nobody@chiga.local"));
        var nobodyThrottled = Refused(() => store.RequestPasswordReset("nobody@chiga.local"));
        Assert.Equal(429, nobodyThrottled.Status);
        Assert.Equal("Reset · too many codes", nobodyThrottled.State);

        // The hourly window reopens every login, real or not.
        now = now.Add(TimeSpan.FromHours(1));
        Assert.NotNull(store.RequestPasswordReset(OwnerLogin));
        Assert.Null(store.RequestPasswordReset("nobody@chiga.local"));
    }

    [Fact]
    public void Reset_Expires_Accepts_A_Prehash_And_Clears_The_Sign_In_Lockout()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        var owner = store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);
        var issuedEmail = store.RequestEmailCode(owner.Id, OwnerEmail)!;
        store.VerifyEmailCode(owner.Id, issuedEmail.Code);

        // Five wrong sign-ins lock the login; the reset clears the lockout.
        for (var attempt = 0; attempt < AccessStore.MaxFailedAttempts; attempt++)
        {
            Assert.Null(store.SignIn(OwnerLogin, "wrong-password", "browser"));
        }
        var locked = Refused(() => store.SignIn(OwnerLogin, OwnerPassword, "browser"));
        Assert.Equal("Credentials · locked", locked.State);

        var issued = store.RequestPasswordReset(OwnerLogin)!;
        var missingSecret = Refused(() => store.ResetPassword(OwnerLogin, issued.Code, null, null));
        Assert.Equal(400, missingSecret.Status);
        Assert.Equal("Access · refused", missingSecret.State);
        var badPrehash = Refused(() => store.ResetPassword(OwnerLogin, issued.Code, "new-owner-pass", "not-a-prehash"));
        Assert.Equal("Access · refused", badPrehash.State);

        var prehash = AccessCrypto.NewToken();
        store.ResetPassword(OwnerLogin, issued.Code, null, prehash);
        var session = store.SignIn(OwnerLogin, null, "browser", prehash);
        Assert.NotNull(session);
        Assert.Null(store.SignIn(OwnerLogin, "new-owner-pass", "browser"));

        var second = store.RequestPasswordReset(OwnerLogin)!;
        now = now.Add(AccessStore.CodeLifetime).Add(TimeSpan.FromSeconds(1));
        var expired = Refused(() => store.ResetPassword(OwnerLogin, second.Code, "third-pass", null));
        Assert.Equal(422, expired.Status);
        Assert.Equal("Reset code · expired", expired.State);
    }

    [Fact]
    public void Mail_Templates_Carry_The_Code_And_State_Serialization_Keeps_It_Out()
    {
        var code = AccessCrypto.NewNumericCode();
        Assert.Equal(6, code.Length);
        Assert.All(code, c => Assert.True(char.IsAsciiDigit(c)));

        var verify = AccessMail.Verify("Adom Nsuo Pure Water", NormalizedEmail, "123456");
        Assert.Equal(NormalizedEmail, verify.To);
        Assert.Equal("Chiga · Verify email", verify.Subject);
        Assert.Contains("123456", verify.Text);
        Assert.Contains("Adom Nsuo Pure Water", verify.Text);
        Assert.Contains("15 minutes", verify.Text);
        Assert.StartsWith("<!doctype html>", verify.Html);
        Assert.Contains("<title>Verify your email</title>", verify.Html);
        Assert.Contains("123456", verify.Html);
        Assert.Contains("Adom Nsuo Pure Water", verify.Html);
        Assert.Contains("15 minutes", verify.Html);
        Assert.DoesNotContain("123456", verify.Subject);
        Assert.DoesNotContain("href=", verify.Html);
        Assert.DoesNotContain("<script", verify.Html);

        var reset = AccessMail.Reset("Adom Nsuo Pure Water", NormalizedEmail, OwnerLogin, "654321");
        Assert.Equal(NormalizedEmail, reset.To);
        Assert.Equal("Chiga · Reset password", reset.Subject);
        Assert.Contains("654321", reset.Text);
        Assert.Contains(OwnerLogin, reset.Text);
        Assert.Contains("15 minutes", reset.Text);
        Assert.StartsWith("<!doctype html>", reset.Html);
        Assert.Contains("Reset your password", reset.Html);
        Assert.Contains("654321", reset.Html);
        Assert.Contains(OwnerLogin, reset.Html);
        Assert.Contains("All sessions are signed out", reset.Html);
        Assert.DoesNotContain("654321", reset.Subject);
        Assert.DoesNotContain("href=", reset.Html);

        var state = new AccessEmailStateResponse(
            NormalizedEmail,
            "o***@adomops.gh",
            true,
            FixedNow.ToString("O"),
            true,
            "Email verified");
        var delivery = new AccessEmailDelivery(state, verify);
        var json = JsonSerializer.Serialize(delivery, AccessJsonContext.Default.AccessEmailDelivery);
        Assert.Contains("\"mailReady\":true", json);
        Assert.Contains("\"masked\":\"o***@adomops.gh\"", json);
        Assert.Contains("\"mail\":{", json);
        Assert.Contains("\"text\":", json);
        Assert.Contains("\"html\":", json);

        var publicJson = JsonSerializer.Serialize(state, AccessJsonContext.Default.AccessEmailStateResponse);
        Assert.DoesNotContain("123456", publicJson);

        var forgot = new AccessPasswordForgotDelivery(new AccessPasswordForgotResponse(true), reset);
        var forgotJson = JsonSerializer.Serialize(
            forgot,
            AccessJsonContext.Default.AccessPasswordForgotDelivery);
        Assert.Contains("\"accepted\":true", forgotJson);
        Assert.Contains("654321", forgotJson);
        var parsed = JsonSerializer.Deserialize(
            forgotJson,
            AccessJsonContext.Default.AccessPasswordForgotDelivery);
        Assert.NotNull(parsed);
        Assert.True(parsed!.State.Accepted);
        Assert.Equal(reset.Subject, parsed.Mail!.Subject);

        var sink = JsonSerializer.Serialize(
            new MailSinkResponse(new List<AccessMailMessage> { verify }),
            AccessJsonContext.Default.MailSinkResponse);
        Assert.Contains("\"mails\":[", sink);
        var sinkBack = JsonSerializer.Deserialize(sink, AccessJsonContext.Default.MailSinkResponse);
        Assert.NotNull(sinkBack);
        Assert.Equal("Chiga · Verify email", sinkBack!.Mails.Single().Subject);
        Assert.Equal(verify.Text, sinkBack.Mails.Single().Text);
        Assert.Equal(verify.Html, sinkBack.Mails.Single().Html);
    }

    [Fact]
    public void Mail_Templates_Escape_Dynamic_Text_And_The_Test_Mail_Names_The_Sender()
    {
        var hostile = AccessMail.Verify("<Adom & Co> \"Water\"", NormalizedEmail, "123456");
        Assert.Contains("&lt;Adom &amp; Co&gt; &quot;Water&quot;", hostile.Html);
        Assert.DoesNotContain("<Adom", hostile.Html);
        Assert.DoesNotContain("href=", hostile.Html);

        var test = AccessMail.Test("ops@chiga.app", "Chiga <no-reply@chiga.app>");
        Assert.Equal("ops@chiga.app", test.To);
        Assert.Equal("Chiga · Test email", test.Subject);
        Assert.Contains("Chiga access mail test.", test.Text);
        Assert.Contains("Chiga <no-reply@chiga.app>", test.Text);
        Assert.StartsWith("<!doctype html>", test.Html);
        Assert.Contains("Test email", test.Html);
        Assert.Contains("Chiga &lt;no-reply@chiga.app&gt;", test.Html);
        Assert.Contains("Platform mail test", test.Html);
        Assert.DoesNotContain("<no-reply", test.Html);
        Assert.DoesNotContain("href=", test.Html);
        Assert.DoesNotContain("<script", test.Html);
    }

    [Fact]
    public void Setup_Follow_Up_Mail_Names_The_Shop_And_Carries_No_Link_Or_Code()
    {
        var followUp = AccessMail.SetupFollowUp("Adom Nsuo Pure Water", NormalizedEmail);
        Assert.Equal(NormalizedEmail, followUp.To);
        Assert.Equal("Chiga · Finish setup", followUp.Subject);
        Assert.Contains("Adom Nsuo Pure Water", followUp.Text);
        Assert.Contains(NormalizedEmail, followUp.Text);
        Assert.Contains("not finished", followUp.Text);
        Assert.Contains("Chiga Setup", followUp.Text);
        Assert.StartsWith("<!doctype html>", followUp.Html);
        Assert.Contains("<title>Finish setup</title>", followUp.Html);
        Assert.Contains("Adom Nsuo Pure Water", followUp.Html);
        Assert.Contains("Setup not finished", followUp.Html);
        Assert.Contains("Chiga Setup", followUp.Html);
        Assert.DoesNotContain("href=", followUp.Html);
        Assert.DoesNotContain("<script", followUp.Html);
        Assert.DoesNotContain("<img", followUp.Html);

        var nameless = AccessMail.SetupFollowUp("  ", NormalizedEmail);
        Assert.Contains("Chiga", nameless.Html);
        Assert.DoesNotContain("href=", nameless.Html);

        var hostile = AccessMail.SetupFollowUp("<Adom & Co> \"Water\"", NormalizedEmail);
        Assert.Contains("&lt;Adom &amp; Co&gt; &quot;Water&quot;", hostile.Html);
        Assert.DoesNotContain("<Adom", hostile.Html);
        Assert.DoesNotContain("href=", hostile.Html);
    }
}
