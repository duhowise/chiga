namespace Chiga.Core;

/// <summary>
/// Capability names for the platform back office (CHIGA-D-156). A route asks
/// for one capability; a role holds a fixed set (design §5.1). `owner` holds
/// every capability.
/// </summary>
public static class PlatformCapabilities
{
    public const string TenantsRead = "tenants:read";
    // Name and plan edit, refresh and refresh-all.
    public const string TenantsWrite = "tenants:write";
    // Health, alerts, errors, telemetry and verification reads.
    public const string HealthRead = "health:read";
    public const string Backup = "backup:write";
    public const string SettingsRead = "settings:read";
    public const string SettingsWrite = "settings:write";
    public const string Operators = "operators:write";
    public const string Mail = "mail:write";
    public const string OnboardingRead = "onboarding:read";
    public const string OnboardingWrite = "onboarding:write";
    public const string ApprovalsDecide = "approvals:decide";
    // Suspend, cancel, resume and close: owner only (suspend and cancel also
    // need an approved, unused reference).
    public const string LifecycleOwner = "lifecycle:owner";
    // The platform audit trail read: owner only.
    public const string AuditRead = "audit:read";
}

/// <summary>
/// The four platform operator roles (design §5.1, CHIGA-D-156). Records saved
/// before roles existed read as `owner` so no operator is locked out (X-3).
/// </summary>
public static class PlatformRoles
{
    public const string Owner = "owner";
    public const string Billing = "billing";
    public const string Engineer = "engineer";
    public const string Support = "support";

    public static readonly string[] All = { Owner, Billing, Engineer, Support };

    public static bool IsRole(string? role)
        => role is Owner or Billing or Engineer or Support;

    public static string Normalize(string? role)
    {
        var value = (role ?? string.Empty).Trim().ToLowerInvariant();
        return IsRole(value) ? value : Owner;
    }

    public static bool IsCapable(string? role, string? capability)
    {
        if (string.IsNullOrWhiteSpace(capability))
        {
            return true;
        }
        var normalized = Normalize(role);
        if (string.Equals(normalized, Owner, StringComparison.Ordinal))
        {
            return true;
        }
        return normalized switch
        {
            Support => capability is PlatformCapabilities.TenantsRead
                or PlatformCapabilities.HealthRead
                or PlatformCapabilities.OnboardingRead
                or PlatformCapabilities.OnboardingWrite
                or PlatformCapabilities.SettingsRead,
            Billing => capability is PlatformCapabilities.TenantsRead
                or PlatformCapabilities.TenantsWrite
                or PlatformCapabilities.OnboardingRead
                or PlatformCapabilities.SettingsRead,
            Engineer => capability is PlatformCapabilities.TenantsRead
                or PlatformCapabilities.HealthRead
                or PlatformCapabilities.Backup
                or PlatformCapabilities.OnboardingRead
                or PlatformCapabilities.SettingsRead,
            _ => false,
        };
    }
}
