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

public sealed record MailSettingsResponse(
    string Mode,
    bool Ready,
    string Source,
    string From,
    string FromSource,
    bool Saved,
    string UpdatedAt,
    string UpdatedBy);

public sealed record MailTestResponse(
    string To,
    string Mode,
    bool Sent);
