using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record ApiError(string Error);

public sealed record TenantBrandingResponse(string Tenant, string Name);

public sealed record AccessBootstrapRequest(string Name, string Login, string? Password, string? Prehash);

public sealed record AccessSignInRequest(string? Login, string? Password, string? Prehash);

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
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(List<AccessPermissionView>))]
[JsonSerializable(typeof(List<AccessMemberView>))]
[JsonSerializable(typeof(List<AccessRoleView>))]
[JsonSerializable(typeof(List<AccessUserSummary>))]
public partial class AccessJsonContext : JsonSerializerContext;
