using System.Globalization;

namespace Chiga.Core;

public enum AccessSessionState
{
    Valid,
    SignedOut,
    Expired,
}

public sealed record AccessSessionInfo(
    long SessionId,
    AccessUserSummary User,
    List<string> Permissions,
    string CsrfToken,
    string ExpiresAt);

public sealed record AccessSessionLookup(AccessSessionState State, AccessSessionInfo? Session);

public sealed record AccessSessionResult(
    AccessUserSummary User,
    List<string> Permissions,
    string CsrfToken,
    string ExpiresAt,
    string SessionToken);

/// <summary>
/// A refusal carries the operator-facing state word and the status code the
/// transport should use. Copy stays state words, never sentences.
/// </summary>
public sealed class AccessRefusalException : Exception
{
    public int Status { get; }
    public string State { get; }

    public AccessRefusalException(int status, string state) : base(state)
    {
        Status = status;
        State = state;
    }
}

/// <summary>
/// The tenant's access store: users, roles, grants, memberships and cookie
/// sessions. Every row lives in the tenant's own SQLite database; sessions from
/// one tenant never authenticate another tenant.
/// </summary>
public sealed class AccessStore
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockoutLifetime = TimeSpan.FromMinutes(15);
    private const string LoginAttemptPrefix = "access.login_attempt.";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;
    private readonly int _passwordIterations;

    public string TenantId { get; }

    public AccessStore(
        ITenantSqlDatabase db,
        string tenantId,
        Func<DateTimeOffset>? clock = null,
        int passwordIterations = AccessCrypto.Iterations)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }
        if (passwordIterations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(passwordIterations));
        }
        TenantId = tenantId;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _passwordIterations = passwordIterations;
    }

    public AccessUserSummary BootstrapOwner(
        string? name,
        string? login,
        string? password,
        string? prehash = null)
    {
        EnsureReady();
        var users = _db.Exec("SELECT COUNT(*) AS n FROM access_users").Rows[0].GetInt64("n");
        if (users > 0)
        {
            throw new AccessRefusalException(409, "Access · already set up");
        }

        ValidateUserInput(name, login, password, prehash, "Access · refused");
        var id = InsertUser(name!, login!, password, prehash);
        AssignRoleInternal(id, "owner");
        return GetUserSummary(id);
    }

    public AccessUserSummary CreateUser(
        string? name,
        string? login,
        string? password,
        string? prehash = null)
    {
        EnsureReady();
        ValidateUserInput(name, login, password, prehash, "User · refused");
        var normalized = NormalizeLogin(login!);
        if (FindUserByLogin(normalized) is not null)
        {
            throw new AccessRefusalException(409, "User · exists");
        }

        var id = InsertUser(name!, normalized, password, prehash);
        return GetUserSummary(id);
    }

    public List<AccessUserSummary> ListUsers()
    {
        EnsureReady();
        var users = new List<AccessUserSummary>();
        foreach (var row in _db.Exec(
                     "SELECT id, name, login, active, created_at FROM access_users ORDER BY id").Rows)
        {
            users.Add(ToUserSummary(row));
        }
        return users;
    }

    public AccessSessionResult? SignIn(
        string? login,
        string? password,
        string? device,
        string? prehash = null)
    {
        EnsureReady();
        var suppliedPrehash = AccessCrypto.IsPrehashShaped(prehash) ? prehash : null;
        if (string.IsNullOrWhiteSpace(login)
            || (string.IsNullOrEmpty(password) && suppliedPrehash is null))
        {
            return null;
        }

        var normalized = NormalizeLogin(login);
        var now = _clock();
        var attempt = ReadAttempts(normalized);
        if (attempt.LockedUntil is not null && now < attempt.LockedUntil.Value)
        {
            throw new AccessRefusalException(429, "Credentials · locked");
        }

        var user = FindUserByLogin(login);
        var verified = false;
        var upgrade = false;
        if (user is not null && user.Active)
        {
            if (AccessCrypto.IsPrehash(user.PasswordHash))
            {
                verified = suppliedPrehash is not null
                    && AccessCrypto.VerifyPrehash(suppliedPrehash, user.PasswordHash);
            }
            else if (!string.IsNullOrEmpty(password))
            {
                verified = AccessCrypto.VerifyPassword(password, user.PasswordHash);
                upgrade = verified && suppliedPrehash is not null;
            }
        }

        if (!verified || user is null)
        {
            RecordFailure(normalized, attempt, now);
            return null;
        }

        if (upgrade)
        {
            // Rehash on sign-in: the browser stretched the password, so the row
            // moves off server-side PBKDF2 and the next sign-in runs no KDF here.
            _db.Exec(
                "UPDATE access_users SET password_hash = ? WHERE id = ?",
                AccessCrypto.HashPrehash(suppliedPrehash!),
                user.Id);
        }

        ClearAttempts(normalized);
        var token = AccessCrypto.NewToken();
        var csrf = AccessCrypto.NewToken();
        var expires = now + SessionLifetime;
        _db.Exec(
            "INSERT INTO access_sessions(user_id, token_hash, csrf_token, device, created_at, expires_at, revoked_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, NULL)",
            user.Id,
            AccessCrypto.HashToken(token),
            csrf,
            NormalizeDevice(device),
            now.ToString("O"),
            expires.ToString("O"));

        return new AccessSessionResult(
            GetUserSummary(user.Id),
            ReadPermissions(user.Id),
            csrf,
            expires.ToString("O"),
            token);
    }

    public AccessSessionLookup LookupSession(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return new AccessSessionLookup(AccessSessionState.SignedOut, null);
        }

        EnsureReady();
        var rows = _db.Exec(
            "SELECT id, user_id, csrf_token, expires_at, revoked_at " +
            "FROM access_sessions WHERE token_hash = ? LIMIT 1",
            AccessCrypto.HashToken(rawToken)).Rows;
        if (rows.Count == 0)
        {
            return new AccessSessionLookup(AccessSessionState.SignedOut, null);
        }

        var row = rows[0];
        if (!string.IsNullOrEmpty(row.GetNullableString("revoked_at")))
        {
            return new AccessSessionLookup(AccessSessionState.Expired, null);
        }

        var expiresText = row.GetString("expires_at");
        if (!TryParseTime(expiresText, out var expires) || _clock() >= expires)
        {
            return new AccessSessionLookup(AccessSessionState.Expired, null);
        }

        var userId = row.GetInt64("user_id");
        var user = FindUserById(userId);
        if (user is null || !user.Active)
        {
            return new AccessSessionLookup(AccessSessionState.Expired, null);
        }

        var info = new AccessSessionInfo(
            row.GetInt64("id"),
            GetUserSummary(userId),
            ReadPermissions(userId),
            row.GetString("csrf_token"),
            expiresText);
        return new AccessSessionLookup(AccessSessionState.Valid, info);
    }

    public int RevokeSession(long sessionId)
    {
        EnsureReady();
        var result = _db.Exec(
            "UPDATE access_sessions SET revoked_at = ? WHERE id = ? AND revoked_at IS NULL",
            Now(),
            sessionId);
        return (int)result.RowsWritten;
    }

    public int RevokeUserSessions(long userId)
    {
        EnsureReady();
        if (FindUserById(userId) is null)
        {
            throw new AccessRefusalException(404, "User · not found");
        }

        var result = _db.Exec(
            "UPDATE access_sessions SET revoked_at = ? WHERE user_id = ? AND revoked_at IS NULL",
            Now(),
            userId);
        return (int)result.RowsWritten;
    }

    public AccessRolesResponse ListRoles()
    {
        EnsureReady();
        var roles = ReadRoleViews();
        var defaults = roles.Count(role => role.System);
        return new AccessRolesResponse(
            defaults,
            roles.Count - defaults,
            CatalogViews(),
            roles);
    }

    public AccessCatalogResponse Catalog()
    {
        EnsureReady();
        return new AccessCatalogResponse(TenantId, CatalogViews());
    }

    public AccessRoleView CreateRole(string? name, string? description)
    {
        EnsureReady();
        var normalized = NormalizeRoleName(name ?? string.Empty);
        if (!IsValidRoleName(normalized))
        {
            throw new AccessRefusalException(400, "Role · refused");
        }

        if (TryResolveRoleName(normalized) is not null)
        {
            throw new AccessRefusalException(409, "Role · exists");
        }

        _db.Exec(
            "INSERT INTO access_roles(name, description, is_system, sort_order, created_at) " +
            "VALUES (?, ?, 0, 100, ?)",
            normalized,
            (description ?? string.Empty).Trim(),
            Now());
        return ReadRoleView(normalized);
    }

    public AccessRoleView SetGrant(string role, string permission, bool granted)
    {
        EnsureReady();
        var roleName = RequireRole(role);
        if (!AccessCatalog.IsKnown(permission))
        {
            throw new AccessRefusalException(400, "Permission · not found");
        }

        if (granted)
        {
            _db.Exec(
                "INSERT INTO access_role_grants(role_name, permission, granted_at) VALUES (?, ?, ?) " +
                "ON CONFLICT(role_name, permission) DO NOTHING",
                roleName,
                permission,
                Now());
        }
        else
        {
            _db.Exec(
                "DELETE FROM access_role_grants WHERE role_name = ? AND permission = ?",
                roleName,
                permission);
        }

        return ReadRoleView(roleName);
    }

    public AccessRoleView SetMember(string role, long userId, bool assigned)
    {
        EnsureReady();
        var roleName = RequireRole(role);
        if (FindUserById(userId) is null)
        {
            throw new AccessRefusalException(404, "User · not found");
        }

        if (assigned)
        {
            _db.Exec(
                "INSERT INTO access_user_roles(user_id, role_name, assigned_at) VALUES (?, ?, ?) " +
                "ON CONFLICT(user_id, role_name) DO NOTHING",
                userId,
                roleName,
                Now());
        }
        else
        {
            _db.Exec(
                "DELETE FROM access_user_roles WHERE user_id = ? AND role_name = ?",
                userId,
                roleName);
        }

        return ReadRoleView(roleName);
    }

    private (int Failures, DateTimeOffset? FirstFailed, DateTimeOffset? LockedUntil) ReadAttempts(
        string normalizedLogin)
    {
        var key = AttemptKey(normalizedLogin);
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return (0, null, null);
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (0, null, null);
        }
        var parts = raw.Split('|');
        if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var failures))
        {
            return (0, null, null);
        }
        DateTimeOffset? first = long.TryParse(parts[1], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var firstUnix)
            ? DateTimeOffset.FromUnixTimeSeconds(firstUnix)
            : null;
        DateTimeOffset? locked = long.TryParse(parts[2], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var lockedUnix)
            ? DateTimeOffset.FromUnixTimeSeconds(lockedUnix)
            : null;
        return (failures, first, locked);
    }

    private void RecordFailure(
        string normalizedLogin,
        (int Failures, DateTimeOffset? FirstFailed, DateTimeOffset? LockedUntil) attempt,
        DateTimeOffset now)
    {
        var failures = attempt.Failures;
        var first = attempt.FirstFailed;
        if (first is null || now - first.Value > AttemptWindow)
        {
            failures = 0;
            first = now;
        }
        failures++;
        DateTimeOffset? lockedUntil = null;
        if (failures >= MaxFailedAttempts)
        {
            lockedUntil = now + LockoutLifetime;
        }
        PutAttempts(normalizedLogin, failures, first, lockedUntil);
    }

    private void ClearAttempts(string normalizedLogin)
        => _db.Exec("DELETE FROM tenant_meta WHERE key = ?", AttemptKey(normalizedLogin));

    private void PutAttempts(
        string normalizedLogin,
        int failures,
        DateTimeOffset? first,
        DateTimeOffset? lockedUntil)
    {
        var value = string.Concat(
            failures.ToString(CultureInfo.InvariantCulture),
            "|",
            first is null
                ? string.Empty
                : first.Value.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            "|",
            lockedUntil is null
                ? string.Empty
                : lockedUntil.Value.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            AttemptKey(normalizedLogin),
            value,
            _clock().ToString("O", CultureInfo.InvariantCulture));
    }

    private static string AttemptKey(string normalizedLogin)
        => LoginAttemptPrefix + AccessCrypto.HashToken(normalizedLogin);

    private void EnsureReady()
    {
        TenantMigrations.ApplyPending(_db, _clock);
        SeedDefaultRoles();
    }

    private void SeedDefaultRoles()
    {
        foreach (var seed in AccessCatalog.DefaultRoles)
        {
            var exists = _db.Exec(
                "SELECT name FROM access_roles WHERE name = ? COLLATE NOCASE LIMIT 1",
                seed.Name).Rows.Count > 0;
            if (exists)
            {
                // A default bundle's grants are data: once seeded, an owner may
                // narrow or widen them and the next request must not undo that.
                continue;
            }

            var createdAt = Now();
            _db.Exec(
                "INSERT INTO access_roles(name, description, is_system, sort_order, created_at) " +
                "VALUES (?, ?, 1, ?, ?)",
                seed.Name,
                seed.Description,
                seed.SortOrder,
                createdAt);
            foreach (var permission in seed.Grants)
            {
                _db.Exec(
                    "INSERT INTO access_role_grants(role_name, permission, granted_at) VALUES (?, ?, ?)",
                    seed.Name,
                    permission,
                    createdAt);
            }
        }
    }

    private long InsertUser(string name, string login, string? password, string? prehash)
    {
        var normalized = NormalizeLogin(login);
        _db.Exec(
            "INSERT INTO access_users(name, login, password_hash, active, created_at) VALUES (?, ?, ?, 1, ?)",
            name.Trim(),
            normalized,
            CredentialHash(password, prehash),
            Now());
        return _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
    }

    private string CredentialHash(string? password, string? prehash)
        => AccessCrypto.IsPrehashShaped(prehash)
            ? AccessCrypto.HashPrehash(prehash!)
            : AccessCrypto.HashPassword(password!, _passwordIterations);

    private void AssignRoleInternal(long userId, string roleName)
    {
        _db.Exec(
            "INSERT INTO access_user_roles(user_id, role_name, assigned_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(user_id, role_name) DO NOTHING",
            userId,
            roleName,
            Now());
    }

    private UserRow? FindUserByLogin(string login)
    {
        var rows = _db.Exec(
            "SELECT id, name, login, password_hash, active, created_at FROM access_users " +
            "WHERE login = ? COLLATE NOCASE LIMIT 1",
            NormalizeLogin(login)).Rows;
        return rows.Count == 0 ? null : ToUserRow(rows[0]);
    }

    private UserRow? FindUserById(long id)
    {
        var rows = _db.Exec(
            "SELECT id, name, login, password_hash, active, created_at FROM access_users " +
            "WHERE id = ? LIMIT 1",
            id).Rows;
        return rows.Count == 0 ? null : ToUserRow(rows[0]);
    }

    private AccessUserSummary GetUserSummary(long userId)
    {
        var user = FindUserById(userId)
            ?? throw new AccessRefusalException(404, "User · not found");
        return ToUserSummary(user.Id, user.Name, user.Login, user.Active, user.CreatedAt, ReadUserRoles(userId));
    }

    private AccessUserSummary ToUserSummary(TenantSqlRow row)
    {
        var id = row.GetInt64("id");
        return ToUserSummary(
            id,
            row.GetString("name"),
            row.GetString("login"),
            row.GetBool("active"),
            row.GetString("created_at"),
            ReadUserRoles(id));
    }

    private static AccessUserSummary ToUserSummary(
        long id,
        string name,
        string login,
        bool active,
        string createdAt,
        List<string> roles)
        => new(id, name, login, active, roles, createdAt);

    private static UserRow ToUserRow(TenantSqlRow row)
        => new(
            row.GetInt64("id"),
            row.GetString("name"),
            row.GetString("login"),
            row.GetString("password_hash"),
            row.GetBool("active"),
            row.GetString("created_at"));

    private List<string> ReadUserRoles(long userId)
    {
        var roles = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT ur.role_name AS role_name FROM access_user_roles ur " +
                     "LEFT JOIN access_roles r ON r.name = ur.role_name " +
                     "WHERE ur.user_id = ? " +
                     "ORDER BY COALESCE(r.sort_order, 100), ur.role_name",
                     userId).Rows)
        {
            roles.Add(row.GetString("role_name"));
        }
        return roles;
    }

    private List<string> ReadPermissions(long userId)
    {
        var permissions = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT DISTINCT g.permission AS permission FROM access_role_grants g " +
                     "JOIN access_user_roles ur ON ur.role_name = g.role_name " +
                     "WHERE ur.user_id = ? ORDER BY g.permission",
                     userId).Rows)
        {
            permissions.Add(row.GetString("permission"));
        }
        return permissions;
    }

    private string RequireRole(string role)
        => TryResolveRoleName(role)
            ?? throw new AccessRefusalException(404, "Role · not found");

    private string? TryResolveRoleName(string role)
    {
        var normalized = NormalizeRoleName(role);
        var rows = _db.Exec(
            "SELECT name FROM access_roles WHERE name = ? COLLATE NOCASE LIMIT 1",
            normalized).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("name");
    }

    private AccessRoleView ReadRoleView(string roleName)
    {
        var rows = _db.Exec(
            "SELECT name, description, is_system FROM access_roles " +
            "WHERE name = ? COLLATE NOCASE LIMIT 1",
            roleName).Rows;
        if (rows.Count == 0)
        {
            throw new AccessRefusalException(404, "Role · not found");
        }
        return ToRoleView(rows[0]);
    }

    private List<AccessRoleView> ReadRoleViews()
    {
        var roles = new List<AccessRoleView>();
        foreach (var row in _db.Exec(
                     "SELECT name, description, is_system FROM access_roles " +
                     "ORDER BY sort_order, name").Rows)
        {
            roles.Add(ToRoleView(row));
        }
        return roles;
    }

    private AccessRoleView ToRoleView(TenantSqlRow row)
    {
        var name = row.GetString("name");
        var grants = new List<string>();
        foreach (var grant in _db.Exec(
                     "SELECT permission FROM access_role_grants WHERE role_name = ? COLLATE NOCASE " +
                     "ORDER BY permission",
                     name).Rows)
        {
            grants.Add(grant.GetString("permission"));
        }

        var members = new List<AccessMemberView>();
        foreach (var member in _db.Exec(
                     "SELECT u.id AS id, u.name AS name, u.login AS login " +
                     "FROM access_user_roles ur JOIN access_users u ON u.id = ur.user_id " +
                     "WHERE ur.role_name = ? COLLATE NOCASE ORDER BY u.name COLLATE NOCASE, u.id",
                     name).Rows)
        {
            members.Add(new AccessMemberView(
                member.GetInt64("id"),
                member.GetString("name"),
                member.GetString("login")));
        }

        return new AccessRoleView(
            name,
            row.GetString("description"),
            row.GetBool("is_system"),
            grants,
            members,
            grants.Count,
            members.Count);
    }

    private static List<AccessPermissionView> CatalogViews()
        => AccessCatalog.Catalog
            .Select(item => new AccessPermissionView(item.Name, item.Label, item.Group))
            .ToList();

    private static void ValidateUserInput(
        string? name,
        string? login,
        string? password,
        string? prehash,
        string refusal)
    {
        var hasPrehash = prehash is not null && AccessCrypto.IsPrehashShaped(prehash);
        if (string.IsNullOrWhiteSpace(name)
            || string.IsNullOrWhiteSpace(login)
            || (prehash is not null && !hasPrehash)
            || (!hasPrehash && string.IsNullOrEmpty(password)))
        {
            throw new AccessRefusalException(400, refusal);
        }
    }

    private static string NormalizeLogin(string login)
        => login.Trim().ToLowerInvariant();

    private static string NormalizeRoleName(string name)
        => name.Trim().ToLowerInvariant();

    private static string NormalizeDevice(string? device)
    {
        var value = string.IsNullOrWhiteSpace(device) ? "browser" : device.Trim();
        return value.Length <= 120 ? value : value[..120];
    }

    private static bool IsValidRoleName(string name)
    {
        if (name.Length == 0 || name.Length > 48)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
            {
                return false;
            }
        }
        return true;
    }

    private static bool TryParseTime(string text, out DateTimeOffset value)
        => DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out value);

    private string Now() => _clock().ToString("O");

    private sealed record UserRow(
        long Id,
        string Name,
        string Login,
        string PasswordHash,
        bool Active,
        string CreatedAt);
}
