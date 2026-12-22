using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class SecurityTests
{
    [Fact]
    public void Login_Locks_After_Five_Failures_For_Known_And_Unknown_Logins_With_Same_Response()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        var access = new AccessStore(db, "shop", () => now, passwordIterations: 1000);
        access.BootstrapOwner("Auntie Akos", "owner", "CorrectHorse1!123");

        for (var attempt = 1; attempt <= AccessStore.MaxFailedAttempts; attempt++)
        {
            Assert.Null(access.SignIn("ghost", "wrong-password", "test"));
            Assert.Null(access.SignIn("owner", "wrong-password", "test"));
        }
        var ghostLocked = Assert.Throws<AccessRefusalException>(() =>
            access.SignIn("ghost", "wrong-password", "test"));
        var ownerLocked = Assert.Throws<AccessRefusalException>(() =>
            access.SignIn("owner", "CorrectHorse1!123", "test"));
        Assert.Equal(429, ghostLocked.Status);
        Assert.Equal("Credentials · locked", ghostLocked.State);
        Assert.Equal(ghostLocked.Status, ownerLocked.Status);
        Assert.Equal(ghostLocked.State, ownerLocked.State);

        now = now.Add(AccessStore.LockoutLifetime).Add(TimeSpan.FromMinutes(1));
        var signedIn = access.SignIn("owner", "CorrectHorse1!123", "test");
        Assert.NotNull(signedIn);
        Assert.Equal("owner", signedIn!.User.Login);
        Assert.Null(access.SignIn("owner", "wrong-password", "test"));
        var afterReset = access.SignIn("owner", "CorrectHorse1!123", "test");
        Assert.NotNull(afterReset);
    }

    [Fact]
    public void Tenant_Admin_Edits_And_Suspends_Without_Deleting_Data()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        new AccessStore(db, "shop", () => now, passwordIterations: 1000)
            .BootstrapOwner("Auntie Akos", "owner", "CorrectHorse1!123");
        var store = new TenantStore(db, "shop", () => now);
        var updated = store.UpdateAdmin(new TenantAdminUpdateRequest
        {
            Name = "Adom Nsuo Pure Water",
            Plan = "pro",
        }, "platform-operator");
        Assert.Equal("Adom Nsuo Pure Water", updated.Name);
        Assert.Equal("pro", updated.Plan);
        Assert.False(updated.Suspended);

        var suspended = store.UpdateAdmin(new TenantAdminUpdateRequest
        {
            Suspended = true,
            Reason = "non-payment",
        }, "platform-operator");
        Assert.True(suspended.Suspended);
        Assert.Equal("non-payment", suspended.SuspendedReason);
        Assert.Equal("platform-operator", suspended.SuspendedBy);
        Assert.True(store.IsSuspended());
        Assert.Equal(1, db.Exec("SELECT COUNT(*) AS n FROM access_users").Rows[0].GetInt64("n"));
        Assert.Equal("Adom Nsuo Pure Water", store.GetAdmin().Name);

        var resumed = store.UpdateAdmin(new TenantAdminUpdateRequest
        {
            Suspended = false,
            Name = "Adom Nsuo Ltd",
        }, "platform-operator");
        Assert.False(resumed.Suspended);
        Assert.Equal("Adom Nsuo Ltd", resumed.Name);
        var invalid = Assert.Throws<ConfigurationRefusalException>(() =>
            store.UpdateAdmin(new TenantAdminUpdateRequest { Name = " " }, "platform-operator"));
        Assert.Equal(422, invalid.Status);
        Assert.Equal("Tenant · name invalid", invalid.State);
        var noActor = Assert.Throws<ConfigurationRefusalException>(() =>
            store.UpdateAdmin(new TenantAdminUpdateRequest { Name = "X" }, " "));
        Assert.Equal(422, noActor.Status);
        Assert.Equal("Tenant · actor required", noActor.State);

        // Every platform edit lands in the shop's own audit trail.
        var trail = new AuditTrailStore(db, () => now).List();
        Assert.Equal(3, trail.Rows.Count);
        Assert.All(trail.Rows, row =>
        {
            Assert.Equal("platform-operator", row.Actor);
            Assert.Equal("Platform admin", row.Object);
            Assert.Equal("platform_admin", row.Kind);
        });
        Assert.Contains(trail.Rows, row => row.Action == "Edited"
            && row.Reason == "Name → Adom Nsuo Pure Water · Plan → pro");
        Assert.Contains(trail.Rows, row => row.Action == "Suspended"
            && row.Reason == "Suspended · non-payment");
        Assert.Contains(trail.Rows, row => row.Action == "Resumed"
            && row.Reason == "Name → Adom Nsuo Ltd · Resumed");
    }
}
