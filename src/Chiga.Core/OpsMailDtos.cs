namespace Chiga.Core;

// Platform operator access mail settings (CHIGA-D-136). The provider key is
// write-only: PUT accepts it, responses report only where the credential
// comes from and never echo the key.
public sealed class MailSettingsRequest
{
    public string? From { get; set; }
    public string? ApiKey { get; set; }
}

public sealed class MailTestRequest
{
    public string? To { get; set; }
}

// Stored in the OPS KV namespace under `ops:mail:settings`; never returned.
public sealed class MailSettingsRecord
{
    public string From { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = string.Empty;
}

// The outcome of the newest provider send, stored in `ops:mail:last` so the
// platform Mail screen can show why mail is not arriving (CHIGA-D-150).
// `Status` is the provider's HTTP status (0 when the provider was unreachable)
// and `Detail` is its reply, empty when the send was accepted.
public sealed record MailSendRecord(
    string At,
    bool Ok,
    int Status,
    string Detail);

public sealed record MailSettingsResponse(
    string Mode,
    bool Ready,
    string Source,
    string From,
    string FromSource,
    bool Saved,
    string UpdatedAt,
    string UpdatedBy,
    MailSendRecord? LastSend);

public sealed record MailTestResponse(
    string To,
    string Mode,
    bool Sent);
