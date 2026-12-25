namespace Chiga.Core;

/// <summary>
/// The shop lifecycle (BO-02, CHIGA-D-156): the six states a shop can be in,
/// the moves the platform may make between them and the reason codes every
/// removal of access carries. The state lives in tenant meta as
/// `tenant.lifecycle`; `tenant.suspended` stays as the compatibility mirror
/// (`1` only while suspended).
/// </summary>
public static class TenantLifecycle
{
    public const string Active = "active";
    public const string Grace = "grace";
    public const string Restricted = "restricted";
    public const string Suspended = "suspended";
    public const string Canceled = "canceled";
    public const string Closed = "closed";

    public static readonly string[] All =
    {
        Active, Grace, Restricted, Suspended, Canceled, Closed,
    };

    public static readonly string[] ReasonCodes =
    {
        "invoice_overdue", "abuse", "legal", "security", "owner_request",
    };

    public static bool IsState(string? state)
        => state is Active or Grace or Restricted or Suspended or Canceled or Closed;

    public static bool IsReasonCode(string? code)
        => code is "invoice_overdue" or "abuse" or "legal" or "security" or "owner_request";

    public static string Normalize(string? state)
    {
        var value = (state ?? string.Empty).Trim().ToLowerInvariant();
        return IsState(value) ? value : Active;
    }

    public static string Label(string? state) => Normalize(state) switch
    {
        Grace => "Grace period",
        Restricted => "Restricted · read only",
        Suspended => "Suspended",
        Canceled => "Canceled",
        Closed => "Closed",
        _ => "Active",
    };

    public static string StatusLabel(string? state, string? graceEndsOn, string? closeOn)
        => Normalize(state) switch
        {
            Grace => string.IsNullOrWhiteSpace(graceEndsOn)
                ? "Grace period"
                : $"Grace period · ends {graceEndsOn.Trim()}",
            Restricted => "Restricted · read only",
            Suspended => "Suspended",
            Canceled => string.IsNullOrWhiteSpace(closeOn)
                ? "Canceled"
                : $"Canceled · closes {closeOn.Trim()}",
            Closed => "Closed",
            _ => "Active",
        };

    // Writes are refused in every state past active; reads and export stay.
    public static bool RefusesWrites(string? state)
        => Normalize(state) is Restricted or Suspended or Canceled or Closed;

    // Only a closed shop has the tenant API turned off entirely.
    public static bool RefusesAll(string? state)
        => Normalize(state) == Closed;

    public static string? WriteRefusal(string? state) => Normalize(state) switch
    {
        Restricted => "Shop · restricted",
        Suspended => "Shop · suspended",
        Canceled => "Shop · canceled",
        Closed => "Shop · closed",
        _ => null,
    };

    // The transition table (design §5.2). Staying in the same state is not a
    // transition: the caller answers `Shop state · already in state` first.
    public static bool CanTransition(string? from, string? to)
    {
        var source = Normalize(from);
        var target = (to ?? string.Empty).Trim().ToLowerInvariant();
        if (!IsState(target) || string.Equals(source, target, StringComparison.Ordinal))
        {
            return false;
        }
        return (source, target) switch
        {
            (Active, Grace) => true,
            (Active, Suspended) => true,
            (Active, Canceled) => true,
            (Grace, Active) => true,
            (Grace, Restricted) => true,
            (Grace, Suspended) => true,
            (Grace, Canceled) => true,
            (Restricted, Active) => true,
            (Restricted, Suspended) => true,
            (Restricted, Canceled) => true,
            (Suspended, Active) => true,
            (Suspended, Canceled) => true,
            (Canceled, Active) => true,
            (Canceled, Closed) => true,
            _ => false,
        };
    }

    // Restricted, suspended and canceled take access away and must name why;
    // grace, resume and close do not.
    public static bool RequiresReasonCode(string? state)
        => Normalize(state) is Restricted or Suspended or Canceled;

    // The platform action that moves a shop into the target state, used for
    // the approval action name (`tenant.suspend`, `tenant.cancel`).
    public static string? ApprovalAction(string? target) => Normalize(target) switch
    {
        Suspended => "tenant.suspend",
        Canceled => "tenant.cancel",
        _ => null,
    };
}
