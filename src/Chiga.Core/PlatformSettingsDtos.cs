namespace Chiga.Core;

// Platform operator settings (CHIGA-D-138): onboarding policy and plan
// defaults, the TLS watchdog certificate, maintenance and the shop notice.
// One record lives in the OPS KV namespace under `ops:platform:settings`.
public sealed class PlatformSettingsRecord
{
    public string OnboardingMode { get; set; } = "open";
    public string InviteCode { get; set; } = string.Empty;
    public string DefaultPlan { get; set; } = "standard";
    public List<string> Plans { get; set; } = new() { "standard", "pro" };
    public bool Maintenance { get; set; }
    public string MaintenanceNotice { get; set; } = string.Empty;
    public string Announcement { get; set; } = string.Empty;
    public string TlsHost { get; set; } = string.Empty;
    public string TlsExpiresOn { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = string.Empty;
}

// Every property is optional: a section form sends only the fields it edits and
// the worker keeps the rest of the stored record.
public sealed class PlatformSettingsRequest
{
    public string? OnboardingMode { get; set; }
    public string? InviteCode { get; set; }
    public string? DefaultPlan { get; set; }
    public List<string>? Plans { get; set; }
    public bool? Maintenance { get; set; }
    public string? MaintenanceNotice { get; set; }
    public string? Announcement { get; set; }
    public string? TlsHost { get; set; }
    public string? TlsExpiresOn { get; set; }
}

public sealed record PlatformSettingsResponse(
    string OnboardingMode,
    string InviteCode,
    string DefaultPlan,
    List<string> Plans,
    bool Maintenance,
    string MaintenanceNotice,
    string Announcement,
    string TlsHost,
    string TlsExpiresOn,
    string UpdatedAt,
    string UpdatedBy);

// Named platform operators (CHIGA-D-138). The credential is the browser
// prehash, stored behind one salted SHA-256 like a shop prehash row; the
// password itself never reaches the worker.
//
// CHIGA-D-156 (BO-01): the record carries a role — support, billing, engineer
// or owner (design §5.1). Operators saved before roles existed read as owner.
public sealed class PlatformOperatorRecord
{
    public string Login { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public string Role { get; set; } = PlatformRoles.Owner;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = string.Empty;
}

public sealed class PlatformOperatorRequest
{
    public string? Login { get; set; }
    public string? Name { get; set; }
    public string? Prehash { get; set; }
    public bool? Active { get; set; }
    public string? Role { get; set; }
}

public sealed record PlatformOperatorRow(
    string Login,
    string Name,
    string Role,
    bool Active,
    string CreatedAt,
    string UpdatedAt,
    string UpdatedBy);

public sealed record PlatformOperatorListResponse(
    int Count,
    bool EnvironmentOperator,
    List<PlatformOperatorRow> Operators);

// Public reads for the setup wizard and the shop shell (no secrets).
public sealed record OnboardingPolicyResponse(
    string Mode,
    bool InviteRequired);

public sealed record PlatformNoticeResponse(
    bool Maintenance,
    string MaintenanceNotice,
    string Announcement);
