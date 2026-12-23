using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record ApiError(string Error);

public sealed record TenantBrandingResponse(string Tenant, string Name);

public sealed record AccessBootstrapRequest(string Name, string Login, string? Password, string? Prehash);

public sealed record AccessSignInRequest(string? Login, string? Password, string? Prehash)
{
    // The retired browser salt's prehash, sent beside the current one so a
    // stored prehash row can move to the current derivation (CHIGA-D-133).
    public string? LegacyPrehash { get; init; }
}

public sealed record AccessCreateUserRequest(string Name, string Login, string? Password, string? Prehash);

public sealed record AccessCreateRoleRequest(string Name, string? Description);

public sealed record AccessUserSummary(
    long Id,
    string Name,
    string Login,
    bool Active,
    List<string> Roles,
    string CreatedAt);

public sealed record AccessSessionResponse(
    AccessUserSummary User,
    List<string> Permissions,
    string CsrfToken,
    string ExpiresAt);

public sealed record AccessPermissionView(string Name, string Label, string Group);

public sealed record AccessMemberView(long Id, string Name, string Login);

public sealed record AccessRoleView(
    string Name,
    string Description,
    bool System,
    List<string> Grants,
    List<AccessMemberView> Members,
    int GrantCount,
    int MemberCount);

public sealed record AccessRolesResponse(
    int DefaultCount,
    int CustomCount,
    List<AccessPermissionView> Catalog,
    List<AccessRoleView> Roles);

public sealed record AccessCatalogResponse(string Tenant, List<AccessPermissionView> Catalog);

public sealed record AccessUsersResponse(List<AccessUserSummary> Users);

public sealed record AccessRevokeResponse(int Revoked);

// Email verification and password reset (CHIGA-D-132): the address on the
// signed-in user's account, the code sent to it, and the reset that code
// unlocks. Codes are never returned to a session — only the dev mail sink
// sees them.
public sealed record AccessEmailRequest(string? Email);

public sealed record AccessEmailVerifyRequest(string? Code);

public sealed record AccessEmailStateResponse(
    string? Email,
    string? Masked,
    bool Verified,
    string? VerifiedAt,
    bool MailReady,
    string? Notice);

public sealed record AccessPasswordForgotRequest(string? Login);

public sealed record AccessPasswordForgotResponse(bool Accepted);

public sealed record AccessPasswordResetRequest(
    string? Login,
    string? Code,
    string? Password,
    string? Prehash);

public sealed record AccessPasswordResetResponse(bool Reset);

// The store's snapshot of an address; the code itself never travels in a
// state response, only in the mail the Worker sends.
public sealed record AccessEmailSnapshot(
    string? Email,
    string? Masked,
    bool Verified,
    string? VerifiedAt,
    bool Pending);

public sealed record AccessEmailCodeIssued(
    AccessEmailSnapshot Snapshot,
    string Email,
    string Code);

public sealed record AccessResetIssued(
    string Email,
    string Login,
    string Code);

// Worker ↔ Durable Object boundary only: the state a client may see plus the
// message the Worker must send. Never returned to a client as-is. Text is the
// plain-text fallback and Html the branded template (CHIGA-D-139).
public sealed record AccessMailMessage(string To, string Subject, string Text, string Html);

public sealed record AccessEmailDelivery(AccessEmailStateResponse State, AccessMailMessage? Mail);

public sealed record AccessPasswordForgotDelivery(
    AccessPasswordForgotResponse State,
    AccessMailMessage? Mail);

public sealed record MailSinkResponse(List<AccessMailMessage> Mails);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(TenantBrandingResponse))]
[JsonSerializable(typeof(AccessBootstrapRequest))]
[JsonSerializable(typeof(AccessSignInRequest))]
[JsonSerializable(typeof(AccessCreateUserRequest))]
[JsonSerializable(typeof(AccessCreateRoleRequest))]
[JsonSerializable(typeof(AccessUserSummary))]
[JsonSerializable(typeof(AccessSessionResponse))]
[JsonSerializable(typeof(AccessPermissionView))]
[JsonSerializable(typeof(AccessMemberView))]
[JsonSerializable(typeof(AccessRoleView))]
[JsonSerializable(typeof(AccessRolesResponse))]
[JsonSerializable(typeof(AccessCatalogResponse))]
[JsonSerializable(typeof(AccessUsersResponse))]
[JsonSerializable(typeof(AccessRevokeResponse))]
[JsonSerializable(typeof(AccessEmailRequest))]
[JsonSerializable(typeof(AccessEmailVerifyRequest))]
[JsonSerializable(typeof(AccessEmailStateResponse))]
[JsonSerializable(typeof(AccessPasswordForgotRequest))]
[JsonSerializable(typeof(AccessPasswordForgotResponse))]
[JsonSerializable(typeof(AccessPasswordResetRequest))]
[JsonSerializable(typeof(AccessPasswordResetResponse))]
[JsonSerializable(typeof(AccessMailMessage))]
[JsonSerializable(typeof(AccessEmailDelivery))]
[JsonSerializable(typeof(AccessPasswordForgotDelivery))]
[JsonSerializable(typeof(MailSinkResponse))]
[JsonSerializable(typeof(List<AccessMailMessage>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(List<AccessPermissionView>))]
[JsonSerializable(typeof(List<AccessMemberView>))]
[JsonSerializable(typeof(List<AccessRoleView>))]
[JsonSerializable(typeof(List<AccessUserSummary>))]
public partial class AccessJsonContext : JsonSerializerContext;
