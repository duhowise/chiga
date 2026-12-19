using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class AccessStoreTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private const string OwnerLogin = "owner@nsuosika.local";
    private const string OwnerPassword = "correct-horse-battery";

    [Fact]
    public void Catalog_And_Default_Bundles_Match_The_Roles_Frame_Counts()
    {
        Assert.Equal(75, AccessCatalog.All.Count);
        Assert.Equal(75, AccessCatalog.All.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(75, AccessCatalog.Catalog.Count);

        var owners = AccessCatalog.DefaultRoles.Single(role => role.Name == "owner");
        var supervisor = AccessCatalog.DefaultRoles.Single(role => role.Name == "supervisor");
        var qa = AccessCatalog.DefaultRoles.Single(role => role.Name == "qa");
        var accountant = AccessCatalog.DefaultRoles.Single(role => role.Name == "accountant");
        var rider = AccessCatalog.DefaultRoles.Single(role => role.Name == "rider");

        Assert.Equal(53, owners.Grants.Length);
        Assert.Equal(12, supervisor.Grants.Length);
        Assert.Equal(3, qa.Grants.Length);
        Assert.Equal(12, accountant.Grants.Length);
        Assert.Equal(3, rider.Grants.Length);
        Assert.Equal(53, owners.Grants.Distinct(StringComparer.Ordinal).Count());

        foreach (var role in AccessCatalog.DefaultRoles)
        {
            foreach (var permission in role.Grants)
            {
                Assert.True(AccessCatalog.IsKnown(permission), $"{permission} missing from catalog");
            }
        }

        Assert.Contains("Production.Runs.Read", owners.Grants);
        Assert.Contains("Production.Batches.Read", owners.Grants);
        Assert.DoesNotContain("Production.Releases.Manage", owners.Grants);
        Assert.DoesNotContain("Reporting.Ledger.Read", owners.Grants);
        Assert.Contains("Production.Releases.Manage", qa.Grants);
        Assert.Contains("Reporting.TaxReturn.File", accountant.Grants);
        Assert.Contains("Rider.Today.Read", rider.Grants);

        Assert.Equal(
            "Production · Runs · read",
            AccessCatalog.Describe("Production.Runs.Read").Label);
        Assert.Equal(
            "Production · Batches · read",
            AccessCatalog.Describe("Production.Batches.Read").Label);
        Assert.Equal(
            "Production · Releases · manage",
            AccessCatalog.Describe("Production.Releases.Manage").Label);
        Assert.Equal(
            "Identity · Roles · read",
            AccessCatalog.Describe(AccessCatalog.RolesRead).Label);
    }

    [Fact]
    public void Bootstrap_Seeds_Defaults_And_Stores_A_Password_Hash_Not_The_Password()
    {
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => FixedNow);

        var owner = store.BootstrapOwner("Auntie Akos", "Owner@NsuoSika.Local", OwnerPassword);
        Assert.Equal("Auntie Akos", owner.Name);
        Assert.Equal(OwnerLogin, owner.Login);
        Assert.True(owner.Active);
        Assert.Equal(new[] { "owner" }, owner.Roles);

        var refused = Assert.Throws<AccessRefusalException>(
            () => store.BootstrapOwner("Second", "second@nsuosika.local", "another-pass"));
        Assert.Equal(409, refused.Status);
        Assert.Equal("Access · already set up", refused.State);

        var row = db.Exec("SELECT login, password_hash FROM access_users").Rows.Single();
        Assert.Equal(OwnerLogin, row.GetString("login"));
        var stored = row.GetString("password_hash");
        Assert.StartsWith("pbkdf2-sha256$100000$", stored);
        Assert.DoesNotContain(OwnerPassword, stored);
        Assert.True(AccessCrypto.VerifyPassword(OwnerPassword, stored));
        Assert.False(AccessCrypto.VerifyPassword("wrong-password", stored));
        Assert.False(AccessCrypto.VerifyPassword(OwnerPassword, "not-a-valid-hash"));

        var workerHash = AccessCrypto.HashPassword(OwnerPassword, AccessCrypto.WorkerIterations);
        Assert.StartsWith($"pbkdf2-sha256${AccessCrypto.WorkerIterations}$", workerHash);
        Assert.True(AccessCrypto.VerifyPassword(OwnerPassword, workerHash));

        var roles = store.ListRoles();
        Assert.Equal(5, roles.DefaultCount);
        Assert.Equal(0, roles.CustomCount);
        Assert.Equal(75, roles.Catalog.Count);
        Assert.Equal(5, roles.Roles.Count);
        Assert.Equal(
            new[] { "owner", "supervisor", "qa", "accountant", "rider" },
            roles.Roles.Select(role => role.Name));
        Assert.Equal(53, roles.Roles[0].GrantCount);
        Assert.Equal(1, roles.Roles[0].MemberCount);
        Assert.Equal(12, roles.Roles[1].GrantCount);
        Assert.Equal(3, roles.Roles[2].GrantCount);
        Assert.Equal(12, roles.Roles[3].GrantCount);
        Assert.Equal(3, roles.Roles[4].GrantCount);
        Assert.All(roles.Roles, role => Assert.True(role.System));
    }

    [Fact]
    public void SignIn_Issues_A_Hashed_Session_With_Csrf_Expiry_And_Logout()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);

        Assert.Null(store.SignIn(OwnerLogin, "wrong-password", "browser"));
        Assert.Null(store.SignIn("nobody@nsuosika.local", OwnerPassword, "browser"));
        Assert.Null(store.SignIn("", OwnerPassword, "browser"));

        var result = store.SignIn(OwnerLogin, OwnerPassword, "Chiga test");
        Assert.NotNull(result);
        Assert.Equal("Auntie Akos", result!.User.Name);
        Assert.Equal(53, result.Permissions.Count);
        Assert.Equal(64, result.SessionToken.Length);
        Assert.Equal(64, result.CsrfToken.Length);
        Assert.Equal(SessionExpiry(FixedNow), result.ExpiresAt);

        var sessionRow = db.Exec(
            "SELECT token_hash, csrf_token, device, expires_at FROM access_sessions").Rows.Single();
        Assert.Equal(AccessCrypto.HashToken(result.SessionToken), sessionRow.GetString("token_hash"));
        Assert.NotEqual(result.SessionToken, sessionRow.GetString("token_hash"));
        Assert.Equal(result.CsrfToken, sessionRow.GetString("csrf_token"));
        Assert.Equal("Chiga test", sessionRow.GetString("device"));
        Assert.Equal(SessionExpiry(FixedNow), sessionRow.GetString("expires_at"));

        var lookup = store.LookupSession(result.SessionToken);
        Assert.Equal(AccessSessionState.Valid, lookup.State);
        Assert.NotNull(lookup.Session);
        Assert.Equal(result.CsrfToken, lookup.Session!.CsrfToken);
        Assert.Equal(53, lookup.Session.Permissions.Count);
        Assert.Equal(AccessSessionState.SignedOut, store.LookupSession(null).State);
        Assert.Equal(AccessSessionState.SignedOut, store.LookupSession("unknown-token").State);

        Assert.Equal(1, store.RevokeSession(lookup.Session.SessionId));
        Assert.Equal(0, store.RevokeSession(lookup.Session.SessionId));
        Assert.Equal(AccessSessionState.Expired, store.LookupSession(result.SessionToken).State);

        var second = store.SignIn(OwnerLogin, OwnerPassword, "Chiga test");
        Assert.NotNull(second);
        now = FixedNow.AddHours(11).AddMinutes(59);
        Assert.Equal(AccessSessionState.Valid, store.LookupSession(second!.SessionToken).State);
        now = FixedNow.AddHours(12);
        Assert.Equal(AccessSessionState.Expired, store.LookupSession(second.SessionToken).State);
    }

    [Fact]
    public void Sessions_And_Users_Never_Cross_The_Tenant_Boundary()
    {
        using var dbA = new SqliteTenantDatabase();
        using var dbB = new SqliteTenantDatabase();
        var ashaiman = new AccessStore(dbA, "ashaiman", () => FixedNow);
        var tema = new AccessStore(dbB, "tema", () => FixedNow);

        ashaiman.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);
        tema.BootstrapOwner("Tema Owner", OwnerLogin, OwnerPassword);
        var ashaimanSession = ashaiman.SignIn(OwnerLogin, OwnerPassword, "ashaiman-device");
        var temaSession = tema.SignIn(OwnerLogin, OwnerPassword, "tema-device");

        Assert.NotNull(ashaimanSession);
        Assert.NotNull(temaSession);
        Assert.Equal(AccessSessionState.SignedOut, tema.LookupSession(ashaimanSession!.SessionToken).State);
        Assert.Equal(AccessSessionState.SignedOut, ashaiman.LookupSession(temaSession!.SessionToken).State);
        Assert.Equal("Auntie Akos", ashaiman.LookupSession(ashaimanSession.SessionToken).Session!.User.Name);
        Assert.Equal("Tema Owner", tema.LookupSession(temaSession.SessionToken).Session!.User.Name);
        Assert.Single(ashaiman.ListUsers());
        Assert.Single(tema.ListUsers());
    }

    [Fact]
    public void Custom_Roles_Assignments_And_Revocation_Take_Effect_Immediately()
    {
        var now = FixedNow;
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => now);
        var owner = store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);
        var readerUser = store.CreateUser("Yaw Mensah", "yaw@nsuosika.local", "yaw-password");

        var refusedRole = Assert.Throws<AccessRefusalException>(
            () => store.CreateRole("bad role!", "not valid"));
        Assert.Equal(400, refusedRole.Status);
        Assert.Equal("Role · refused", refusedRole.State);

        var custom = store.CreateRole("batch-reader", "Reads batches only");
        Assert.Equal("batch-reader", custom.Name);
        Assert.False(custom.System);
        Assert.Empty(custom.Grants);
        Assert.Equal(0, custom.GrantCount);

        var duplicate = Assert.Throws<AccessRefusalException>(
            () => store.CreateRole("Batch-Reader", "duplicate"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Role · exists", duplicate.State);

        var granted = store.SetGrant("batch-reader", "Production.Batches.Read", true);
        Assert.Equal(1, granted.GrantCount);
        Assert.Equal(new[] { "Production.Batches.Read" }, granted.Grants);

        var unknownPermission = Assert.Throws<AccessRefusalException>(
            () => store.SetGrant("batch-reader", "Production.NotARealPermission", true));
        Assert.Equal(400, unknownPermission.Status);

        var missingRole = Assert.Throws<AccessRefusalException>(
            () => store.SetGrant("missing-role", "Production.Batches.Read", true));
        Assert.Equal(404, missingRole.Status);

        var assigned = store.SetMember("batch-reader", readerUser.Id, true);
        Assert.Equal(1, assigned.MemberCount);
        Assert.Equal(readerUser.Id, assigned.Members[0].Id);
        Assert.Empty(readerUser.Roles);

        var signedIn = store.SignIn("yaw@nsuosika.local", "yaw-password", "reader-device");
        Assert.NotNull(signedIn);
        Assert.Equal(new[] { "batch-reader" }, signedIn!.User.Roles);
        Assert.Equal(new[] { "Production.Batches.Read" }, signedIn.Permissions);

        Assert.Equal(1, store.RevokeUserSessions(readerUser.Id));
        Assert.Equal(0, store.RevokeUserSessions(readerUser.Id));
        Assert.Equal(AccessSessionState.Expired, store.LookupSession(signedIn.SessionToken).State);
        var missingUser = Assert.Throws<AccessRefusalException>(
            () => store.RevokeUserSessions(99999));
        Assert.Equal(404, missingUser.Status);

        // Narrowing a seeded default must survive the next request's seed check.
        store.SetGrant("supervisor", "Production.Runs.Write", false);
        var nextStore = new AccessStore(db, "ashaiman", () => now);
        var supervisor = nextStore.ListRoles().Roles.Single(role => role.Name == "supervisor");
        Assert.Equal(11, supervisor.GrantCount);
        Assert.DoesNotContain("Production.Runs.Write", supervisor.Grants);

        Assert.Equal(5, nextStore.ListRoles().DefaultCount);
        Assert.Equal(1, nextStore.ListRoles().CustomCount);
        Assert.Equal(owner.Id, nextStore.ListRoles().Roles[0].Members[0].Id);
    }

    [Fact]
    public void Access_Response_Dtos_Serialize_As_CamelCase_With_Source_Generated_Context()
    {
        var response = new AccessRolesResponse(
            5,
            1,
            new List<AccessPermissionView>
            {
                new("Production.Runs.Read", "Production · Runs · read", "Production"),
            },
            new List<AccessRoleView>
            {
                new("batch-reader", "Reads batches only", false,
                    new List<string> { "Production.Batches.Read" },
                    new List<AccessMemberView>(),
                    1,
                    0),
            });

        var json = JsonSerializer.Serialize(response, AccessJsonContext.Default.AccessRolesResponse);
        Assert.Contains("\"defaultCount\":5", json);
        Assert.Contains("\"customCount\":1", json);
        Assert.Contains("\"grantCount\":1", json);

        var copy = JsonSerializer.Deserialize(json, AccessJsonContext.Default.AccessRolesResponse);
        Assert.NotNull(copy);
        Assert.Equal(5, copy!.DefaultCount);
        Assert.Equal("Production · Runs · read", copy.Catalog.Single().Label);
        Assert.Equal("batch-reader", copy.Roles.Single().Name);
        Assert.Equal(1, copy.Roles.Single().GrantCount);

        var errorJson = JsonSerializer.Serialize(
            new ApiError("Access · not permitted"),
            AccessJsonContext.Default.ApiError);
        var error = JsonSerializer.Deserialize(errorJson, AccessJsonContext.Default.ApiError);
        Assert.NotNull(error);
        Assert.Equal("Access · not permitted", error!.Error);
    }

    private static string SessionExpiry(DateTimeOffset from)
        => (from + AccessStore.SessionLifetime).ToString("O");
}
