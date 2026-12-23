using System.Globalization;

namespace Chiga.Core;

// Abandoned sign-up attempts (CHIGA-D-142). The public Setup wizard asks for
// an email code before it can open a shop: a successful send writes a record
// in the OPS KV namespace under `signup:attempt:<sha256(email)>` for 30 days
// and opening the shop removes it. The platform Tenants screen lists what is
// left and sends a branded follow-up email, at most one per attempt per day.
// The stored address is never returned by the list — only the masked form.
public sealed class SignupAttemptRecord
{
    public string Email { get; set; } = string.Empty;
    public string ShopName { get; set; } = string.Empty;
    public string FirstSeenAt { get; set; } = string.Empty;
    public string LastCodeAt { get; set; } = string.Empty;
    public int CodeSends { get; set; }
    public string LastFollowUpAt { get; set; } = string.Empty;
    public int FollowUpCount { get; set; }
}

public sealed record SignupAttemptRow(
    string Id,
    string MaskedEmail,
    string ShopName,
    string StateLabel,
    string FirstSeenAt,
    string LastCodeAt,
    int CodeSends,
    string LastFollowUpAt,
    int FollowUpCount,
    bool CanFollowUp);

public sealed record SignupAttemptListResponse(
    int Count,
    List<SignupAttemptRow> Attempts);

public static class SignupAttempts
{
    public const int FollowUpCooldownHours = 24;

    public static SignupAttemptRecord Touch(
        SignupAttemptRecord? existing,
        string email,
        string? shopName,
        DateTimeOffset now)
    {
        var at = now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var record = existing ?? new SignupAttemptRecord();
        if (string.IsNullOrWhiteSpace(record.FirstSeenAt))
        {
            record.FirstSeenAt = at;
        }
        record.Email = email;
        var shop = (shopName ?? string.Empty).Trim();
        if (shop.Length > 0)
        {
            record.ShopName = shop;
        }
        record.LastCodeAt = at;
        record.CodeSends += 1;
        return record;
    }

    public static bool CanFollowUp(SignupAttemptRecord record, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(record.LastFollowUpAt))
        {
            return true;
        }
        return !DateTimeOffset.TryParse(
                   record.LastFollowUpAt,
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.RoundtripKind,
                   out var last)
               || now - last >= TimeSpan.FromHours(FollowUpCooldownHours);
    }

    public static string StateLabel(SignupAttemptRecord record, DateTimeOffset now)
    {
        if (DateTimeOffset.TryParse(
                record.LastCodeAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var lastCode)
            && now - lastCode < AccessStore.CodeLifetime)
        {
            return "Waiting";
        }
        return "Expired";
    }
}
