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
    public const int EmailCodeLength = 6;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    public const int MaxCodesPerWindow = 3;
    public const int MaxCodeAttempts = 5;
    private static readonly TimeSpan CodeWindow = TimeSpan.FromHours(1);
    private const string LoginAttemptPrefix = "access.login_attempt.";
    private const string EmailMetaPrefix = "access.email.";
    private const string ResetMetaPrefix = "access.reset.";
    private const string ResetWindowPrefix = "access.reset_window.";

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
        string? prehash = null,
        string? legacyPrehash = null)
    {
        EnsureReady();
        var suppliedPrehash = AccessCrypto.IsPrehashShaped(prehash) ? prehash : null;
        var legacy = AccessCrypto.IsPrehashShaped(legacyPrehash) ? legacyPrehash : null;
        if (string.IsNullOrWhiteSpace(login)
            || (string.IsNullOrEmpty(password) && suppliedPrehash is null && legacy is null))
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
        var migratePrehash = false;
        if (user is not null && user.Active)
        {
            if (AccessCrypto.IsPrehash(user.PasswordHash))
            {
                verified = suppliedPrehash is not null
                    && AccessCrypto.VerifyPrehash(suppliedPrehash, user.PasswordHash);
                if (!verified
                    && suppliedPrehash is not null
                    && legacy is not null
                    && AccessCrypto.VerifyPrehash(legacy, user.PasswordHash))
                {
                    // The row was derived with the retired browser salt: the
                    // sign-in carried that prehash beside the current one, so
                    // verify it and move the row to the current salt.
                    verified = true;
                    migratePrehash = true;
                }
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

        if (upgrade || migratePrehash)
        {
            // Rehash on sign-in: the browser stretched the password, so the row
            // moves off server-side PBKDF2 or the retired prehash salt and the
            // next sign-in runs no KDF here.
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

    // ----------------------------------------------- email and password reset

    public AccessEmailSnapshot GetEmailState(long userId)
    {
        EnsureReady();
        return ToEmailSnapshot(ReadEmailRecord(userId));
    }

    public AccessEmailCodeIssued? RequestEmailCode(long userId, string? email)
    {
        EnsureReady();
        var normalized = NormalizeEmail(email)
            ?? throw new AccessRefusalException(400, "Email · invalid");
        var now = _clock();
        var record = ReadEmailRecord(userId);
        if (record.VerifiedAt is not null
            && string.Equals(record.Email, normalized, StringComparison.Ordinal))
        {
            return null;
        }

        var windowStart = ParseTimeOrNull(record.WindowStart);
        var sentCount = record.SentCount;
        if (windowStart is null || now - windowStart.Value >= CodeWindow)
        {
            windowStart = now;
            sentCount = 0;
        }
        if (sentCount >= MaxCodesPerWindow)
        {
            throw new AccessRefusalException(429, "Email · too many codes");
        }
        sentCount++;

        var code = AccessCrypto.NewNumericCode(EmailCodeLength);
        var updated = record with
        {
            Email = normalized,
            VerifiedAt = null,
            PendingHash = HashEmailCode(userId, code),
            PendingExpiresAt = (now + CodeLifetime).ToString("O"),
            Attempts = 0,
            WindowStart = windowStart.Value.ToString("O"),
            SentCount = sentCount,
        };
        WriteEmailRecord(userId, updated);
        return new AccessEmailCodeIssued(ToEmailSnapshot(updated), normalized, code);
    }

    public AccessEmailSnapshot VerifyEmailCode(long userId, string? code)
    {
        EnsureReady();
        var now = _clock();
        var record = ReadEmailRecord(userId);
        if (record.Email is null || record.PendingHash is null)
        {
            throw new AccessRefusalException(422, "Email code · invalid");
        }
        var expires = ParseTimeOrNull(record.PendingExpiresAt);
        if (expires is null || now >= expires.Value)
        {
            WriteEmailRecord(userId, record with
            {
                PendingHash = null,
                PendingExpiresAt = null,
                Attempts = 0,
            });
            throw new AccessRefusalException(422, "Email code · expired");
        }
        var candidate = (code ?? string.Empty).Trim();
        if (!AccessCrypto.FixedTimeEquals(HashEmailCode(userId, candidate), record.PendingHash))
        {
            var attempts = record.Attempts + 1;
            WriteEmailRecord(userId, attempts >= MaxCodeAttempts
                ? record with { PendingHash = null, PendingExpiresAt = null, Attempts = 0 }
                : record with { Attempts = attempts });
            throw new AccessRefusalException(422, "Email code · invalid");
        }

        var verified = record with
        {
            VerifiedAt = now.ToString("O"),
            PendingHash = null,
            PendingExpiresAt = null,
            Attempts = 0,
        };
        WriteEmailRecord(userId, verified);
        var user = FindUserById(userId);
        new AuditTrailStore(_db, _clock).Append(
            user?.Name ?? "User",
            "Access",
            "Email verified",
            verified.Email ?? string.Empty,
            null,
            "access_email");
        return ToEmailSnapshot(verified);
    }

    // Records an address confirmed during sign-up (CHIGA-D-140) as the user's
    // verified email, so password reset works without a second code.
    public AccessEmailSnapshot ConfirmEmail(long userId, string? email)
    {
        EnsureReady();
        var normalizedEmail = NormalizeEmail(email)
            ?? throw new AccessRefusalException(400, "Email · invalid");
        var record = ReadEmailRecord(userId);
        var verified = record with
        {
            Email = normalizedEmail,
            VerifiedAt = _clock().ToString("O"),
            PendingHash = null,
            PendingExpiresAt = null,
            Attempts = 0,
        };
        WriteEmailRecord(userId, verified);
        var user = FindUserById(userId);
        new AuditTrailStore(_db, _clock).Append(
            user?.Name ?? "User",
            "Access",
            "Email verified",
            verified.Email ?? string.Empty,
            null,
            "access_email");
        return ToEmailSnapshot(verified);
    }

    public AccessResetIssued? RequestPasswordReset(string? login)
    {
        EnsureReady();
        var normalized = NormalizeLogin(login ?? string.Empty);
        if (normalized.Length == 0)
        {
            return null;
        }
        var now = _clock();
        var windowKey = ResetWindowKey(normalized);
        var windowStart = ReadResetWindow(windowKey, now, out var sentCount);
        if (sentCount >= MaxCodesPerWindow)
        {
            throw new AccessRefusalException(429, "Reset · too many codes");
        }
        // Every request spends one slot of the hourly window, whether or not
        // the login resolves to a verified address: the 429 never tells a
        // missing login from a real one (CHIGA-D-150).
        WriteResetWindow(windowKey, windowStart, sentCount + 1);
        var user = FindUserByLogin(normalized);
        if (user is null || !user.Active)
        {
            return null;
        }
        var email = ReadEmailRecord(user.Id);
        if (email.Email is null || email.VerifiedAt is null)
        {
            return null;
        }
        var code = AccessCrypto.NewNumericCode(EmailCodeLength);
        WriteResetRecord(ResetKey(normalized), new ResetRecord(
            user.Id,
            HashResetCode(user.Id, code),
            (now + CodeLifetime).ToString("O"),
            0,
            windowStart.ToString("O"),
            sentCount + 1));
        return new AccessResetIssued(email.Email, user.Login, code);
    }

    public void ResetPassword(string? login, string? code, string? password, string? prehash)
    {
        EnsureReady();
        var hasPrehash = prehash is not null && AccessCrypto.IsPrehashShaped(prehash);
        if ((prehash is not null && !hasPrehash) || (!hasPrehash && string.IsNullOrEmpty(password)))
        {
            throw new AccessRefusalException(400, "Access · refused");
        }
        var normalized = NormalizeLogin(login ?? string.Empty);
        var key = ResetKey(normalized);
        var record = normalized.Length == 0 ? null : ReadResetRecord(key);
        var now = _clock();
        if (record is null)
        {
            throw new AccessRefusalException(422, "Reset code · invalid");
        }
        var expires = ParseTimeOrNull(record.ExpiresAt);
        if (expires is null || now >= expires.Value)
        {
            DeleteResetRecord(key);
            throw new AccessRefusalException(422, "Reset code · expired");
        }
        var candidate = (code ?? string.Empty).Trim();
        if (!AccessCrypto.FixedTimeEquals(HashResetCode(record.UserId, candidate), record.CodeHash))
        {
            var attempts = record.Attempts + 1;
            if (attempts >= MaxCodeAttempts)
            {
                DeleteResetRecord(key);
            }
            else
            {
                WriteResetRecord(key, record with { Attempts = attempts });
            }
            throw new AccessRefusalException(422, "Reset code · invalid");
        }
        var user = FindUserById(record.UserId);
        if (user is null || !user.Active)
        {
            DeleteResetRecord(key);
            throw new AccessRefusalException(422, "Reset code · invalid");
        }
        _db.Exec(
            "UPDATE access_users SET password_hash = ? WHERE id = ?",
            CredentialHash(password, prehash),
            user.Id);
        _db.Exec(
            "UPDATE access_sessions SET revoked_at = ? WHERE user_id = ? AND revoked_at IS NULL",
            Now(),
            user.Id);
        DeleteResetRecord(key);
        ClearAttempts(normalized);
        new AuditTrailStore(_db, _clock).Append(
            user.Name,
            "Access",
            "Password reset",
            "Email code · sessions signed out",
            ToEmailSnapshot(ReadEmailRecord(user.Id)).Masked ?? string.Empty,
            "access_reset");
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

    // ------------------------------------------- email and reset storage

    private static string EmailKey(long userId)
        => EmailMetaPrefix + userId.ToString(CultureInfo.InvariantCulture);

    private static string ResetKey(string normalizedLogin)
        => ResetMetaPrefix + AccessCrypto.HashToken(normalizedLogin);

    private static string ResetWindowKey(string normalizedLogin)
        => ResetWindowPrefix + AccessCrypto.HashToken(normalizedLogin);

    private DateTimeOffset ReadResetWindow(string key, DateTimeOffset now, out int sentCount)
    {
        sentCount = 0;
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return now;
        }
        var parts = (rows[0].GetNullableString("value") ?? string.Empty).Split('|');
        if (parts.Length != 2)
        {
            return now;
        }
        var start = ParseTimeOrNull(parts[0]);
        var count = ParseCount(parts[1]);
        if (start is null || count <= 0 || now - start.Value >= CodeWindow)
        {
            return now;
        }
        sentCount = count;
        return start.Value;
    }

    private void WriteResetWindow(string key, DateTimeOffset windowStart, int sentCount)
        => WriteMeta(
            key,
            windowStart.ToString("O") + "|" + sentCount.ToString(CultureInfo.InvariantCulture));

    private static string HashEmailCode(long userId, string code)
        => AccessCrypto.HashToken(
            "email:" + userId.ToString(CultureInfo.InvariantCulture) + ":" + code);

    private static string HashResetCode(long userId, string code)
        => AccessCrypto.HashToken(
            "reset:" + userId.ToString(CultureInfo.InvariantCulture) + ":" + code);

    private EmailRecord ReadEmailRecord(long userId)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", EmailKey(userId)).Rows;
        if (rows.Count == 0)
        {
            return new EmailRecord(null, null, null, null, 0, null, 0);
        }
        var parts = (rows[0].GetNullableString("value") ?? string.Empty).Split('|');
        if (parts.Length != 7)
        {
            return new EmailRecord(null, null, null, null, 0, null, 0);
        }
        return new EmailRecord(
            BlankToNull(parts[0]),
            BlankToNull(parts[1]),
            BlankToNull(parts[2]),
            BlankToNull(parts[3]),
            ParseCount(parts[4]),
            BlankToNull(parts[5]),
            ParseCount(parts[6]));
    }

    private void WriteEmailRecord(long userId, EmailRecord record)
        => WriteMeta(
            EmailKey(userId),
            string.Join(
                "|",
                record.Email ?? string.Empty,
                record.VerifiedAt ?? string.Empty,
                record.PendingHash ?? string.Empty,
                record.PendingExpiresAt ?? string.Empty,
                record.Attempts.ToString(CultureInfo.InvariantCulture),
                record.WindowStart ?? string.Empty,
                record.SentCount.ToString(CultureInfo.InvariantCulture)));

    private ResetRecord? ReadResetRecord(string key)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var parts = (rows[0].GetNullableString("value") ?? string.Empty).Split('|');
        if (parts.Length != 6
            || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId)
            || parts[1].Length == 0
            || parts[2].Length == 0)
        {
            return null;
        }
        // WindowStart and SentCount stay in the record shape for rows written
        // before CHIGA-D-150 moved the counter to its own key.
        return new ResetRecord(
            userId,
            parts[1],
            parts[2],
            ParseCount(parts[3]),
            BlankToNull(parts[4]),
            ParseCount(parts[5]));
    }

    private void WriteResetRecord(string key, ResetRecord record)
        => WriteMeta(
            key,
            string.Join(
                "|",
                record.UserId.ToString(CultureInfo.InvariantCulture),
                record.CodeHash,
                record.ExpiresAt,
                record.Attempts.ToString(CultureInfo.InvariantCulture),
                record.WindowStart ?? string.Empty,
                record.SentCount.ToString(CultureInfo.InvariantCulture)));

    private void DeleteResetRecord(string key)
        => _db.Exec("DELETE FROM tenant_meta WHERE key = ?", key);

    private void WriteMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key,
            value,
            Now());

    private AccessEmailSnapshot ToEmailSnapshot(EmailRecord record)
    {
        var pending = record.PendingHash is not null
            && ParseTimeOrNull(record.PendingExpiresAt) is { } expires
            && _clock() < expires;
        return new AccessEmailSnapshot(
            record.Email,
            record.Email is null ? null : MaskEmail(record.Email),
            record.VerifiedAt is not null,
            record.VerifiedAt,
            pending);
    }

    private static int ParseCount(string? text)
        => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;

    private static string? BlankToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static DateTimeOffset? ParseTimeOrNull(string? text)
        => text is not null && TryParseTime(text, out var value) ? value : null;

    public static string? NormalizeEmail(string? email)
    {
        var value = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (value.Length < 6 || value.Length > 254)
        {
            return null;
        }
        var at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || at == value.Length - 1)
        {
            return null;
        }
        var local = value[..at];
        var domain = value[(at + 1)..];
        if (local.Length > 64 || domain.Length > 253 || domain.IndexOf('.') < 0)
        {
            return null;
        }
        foreach (var c in local)
        {
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '%' or '+' or '-'))
            {
                return null;
            }
        }
        foreach (var c in domain)
        {
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-'))
            {
                return null;
            }
        }
        if (local[0] == '.' || local[^1] == '.' || domain[0] == '.' || domain[^1] == '.'
            || domain[0] == '-' || domain[^1] == '-'
            || local.Contains("..") || domain.Contains(".."))
        {
            return null;
        }
        var tld = domain[(domain.LastIndexOf('.') + 1)..];
        if (tld.Length < 2)
        {
            return null;
        }
        foreach (var c in tld)
        {
            if (!(c is >= 'a' and <= 'z'))
            {
                return null;
            }
        }
        return value;
    }

    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at <= 0 ? "***" : email[..1] + "***" + email[at..];
    }

    private sealed record EmailRecord(
        string? Email,
        string? VerifiedAt,
        string? PendingHash,
        string? PendingExpiresAt,
        int Attempts,
        string? WindowStart,
        int SentCount);

    private sealed record ResetRecord(
        long UserId,
        string CodeHash,
        string ExpiresAt,
        int Attempts,
        string? WindowStart,
        int SentCount);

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
