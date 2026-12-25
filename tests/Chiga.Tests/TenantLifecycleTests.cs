using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class TenantLifecycleTests
{
    private const string OwnerLogin = "owner@adomnsuo.gh";
    private const string OwnerPassword = "Str0ng!Pass2026";

    private static OnboardingRequest ValidRequest() => new()
    {
        ShopName = "Adom Nsuo Pure Water",
        ShopCode = "adom-nsuo",
        ManifestName = "Adom Nsuo",
        PaymentInstruction = "Pay MTN MoMo · 024 400 0001",
        OwnerFirstName = "Ama",
        OwnerLastName = "Mensah",
        OwnerLogin = OwnerLogin,
        OwnerEmail = OwnerLogin,
        OwnerPassword = OwnerPassword,
        UnitsPerBag = 30,
        SachetVolumeMl = 500,
        ShelfLifeDays = 90,
        ProductSku = "SACHET-BAG",
        ProductName = "Sachet water · bag",
        BagPriceMinor = 1200,
        Currency = "GHS",
        CashAccountName = "Cash box",
        MomoWalletName = "MTN MoMo",
        MomoMsisdn = "024 400 0001",
        MomoFloatTargetMinor = 50000,
    };

    [Fact]
    public void Lifecycle_Transition_Table_Matches_The_Design()
    {
        string[] states =
        {
            TenantLifecycle.Active,
            TenantLifecycle.Grace,
            TenantLifecycle.Restricted,
            TenantLifecycle.Suspended,
            TenantLifecycle.Canceled,
            TenantLifecycle.Closed,
        };
        var allowed = new HashSet<(string, string)>
        {
            (TenantLifecycle.Active, TenantLifecycle.Grace),
            (TenantLifecycle.Active, TenantLifecycle.Suspended),
            (TenantLifecycle.Active, TenantLifecycle.Canceled),
            (TenantLifecycle.Grace, TenantLifecycle.Active),
            (TenantLifecycle.Grace, TenantLifecycle.Restricted),
            (TenantLifecycle.Grace, TenantLifecycle.Suspended),
            (TenantLifecycle.Grace, TenantLifecycle.Canceled),
            (TenantLifecycle.Restricted, TenantLifecycle.Active),
            (TenantLifecycle.Restricted, TenantLifecycle.Suspended),
            (TenantLifecycle.Restricted, TenantLifecycle.Canceled),
            (TenantLifecycle.Suspended, TenantLifecycle.Active),
            (TenantLifecycle.Suspended, TenantLifecycle.Canceled),
            (TenantLifecycle.Canceled, TenantLifecycle.Active),
            (TenantLifecycle.Canceled, TenantLifecycle.Closed),
        };
        foreach (var from in states)
        {
            foreach (var to in states)
            {
                Assert.Equal(allowed.Contains((from, to)), TenantLifecycle.CanTransition(from, to));
            }
        }
        Assert.False(TenantLifecycle.CanTransition(TenantLifecycle.Closed, TenantLifecycle.Active));
    }

    [Fact]
    public void Lifecycle_Labels_And_Access_Rules()
    {
        Assert.Equal("Active", TenantLifecycle.Label(TenantLifecycle.Active));
        Assert.Equal("Grace period", TenantLifecycle.Label(TenantLifecycle.Grace));
        Assert.Equal("Restricted · read only", TenantLifecycle.Label(TenantLifecycle.Restricted));
        Assert.Equal("Suspended", TenantLifecycle.Label(TenantLifecycle.Suspended));
        Assert.Equal("Canceled", TenantLifecycle.Label(TenantLifecycle.Canceled));
        Assert.Equal("Closed", TenantLifecycle.Label(TenantLifecycle.Closed));

        Assert.Equal("Grace period · ends 2027-01-12",
            TenantLifecycle.StatusLabel(TenantLifecycle.Grace, "2027-01-12", string.Empty));
        Assert.Equal("Canceled · closes 2027-01-24",
            TenantLifecycle.StatusLabel(TenantLifecycle.Canceled, string.Empty, "2027-01-24"));
        Assert.Equal("Restricted · read only",
            TenantLifecycle.StatusLabel(TenantLifecycle.Restricted, string.Empty, string.Empty));

        Assert.False(TenantLifecycle.RefusesWrites(TenantLifecycle.Active));
        Assert.False(TenantLifecycle.RefusesWrites(TenantLifecycle.Grace));
        foreach (var state in new[]
                 {
                     TenantLifecycle.Restricted, TenantLifecycle.Suspended,
                     TenantLifecycle.Canceled, TenantLifecycle.Closed,
                 })
        {
            Assert.True(TenantLifecycle.RefusesWrites(state));
            Assert.NotNull(TenantLifecycle.WriteRefusal(state));
        }
        Assert.Equal("Shop · restricted", TenantLifecycle.WriteRefusal(TenantLifecycle.Restricted));
        Assert.Equal("Shop · suspended", TenantLifecycle.WriteRefusal(TenantLifecycle.Suspended));
        Assert.Equal("Shop · canceled", TenantLifecycle.WriteRefusal(TenantLifecycle.Canceled));
        Assert.Equal("Shop · closed", TenantLifecycle.WriteRefusal(TenantLifecycle.Closed));
        Assert.True(TenantLifecycle.RefusesAll(TenantLifecycle.Closed));
        Assert.False(TenantLifecycle.RefusesAll(TenantLifecycle.Suspended));

        Assert.True(TenantLifecycle.RequiresReasonCode(TenantLifecycle.Restricted));
        Assert.True(TenantLifecycle.RequiresReasonCode(TenantLifecycle.Suspended));
        Assert.True(TenantLifecycle.RequiresReasonCode(TenantLifecycle.Canceled));
        Assert.False(TenantLifecycle.RequiresReasonCode(TenantLifecycle.Grace));
        Assert.False(TenantLifecycle.RequiresReasonCode(TenantLifecycle.Active));
        Assert.True(TenantLifecycle.IsReasonCode("invoice_overdue"));
        Assert.True(TenantLifecycle.IsReasonCode("owner_request"));
        Assert.False(TenantLifecycle.IsReasonCode("because"));
        Assert.Equal("tenant.suspend", TenantLifecycle.ApprovalAction(TenantLifecycle.Suspended));
        Assert.Equal("tenant.cancel", TenantLifecycle.ApprovalAction(TenantLifecycle.Canceled));
        Assert.Null(TenantLifecycle.ApprovalAction(TenantLifecycle.Restricted));
    }

    [Fact]
    public void Shop_Onboarding_Writes_Created_At_Owner_And_Active_Lifecycle()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
        new SetupStore(db, "adom-nsuo", () => now).Onboard(ValidRequest());

        var store = new TenantStore(db, "adom-nsuo", () => now);
        var admin = store.GetAdmin();
        Assert.Equal(TenantLifecycle.Active, admin.Lifecycle);
        Assert.Equal("Active", admin.LifecycleLabel);
        Assert.Equal(now.ToString("O"), admin.CreatedAt);
        Assert.Equal(now.ToString("O"), admin.LifecycleSince);
        Assert.Equal("Ama Mensah", admin.OwnerName);
        Assert.Equal(OwnerLogin, admin.OwnerEmail);
        Assert.False(admin.Suspended);
        Assert.False(store.IsSuspended());
    }

    [Fact]
    public void Tenant_Store_SetLifecycle_Walks_Active_Grace_Restricted_Suspended_Active()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        new AccessStore(db, "shop", () => now, passwordIterations: 1000)
            .BootstrapOwner("Auntie Akos", "owner", "CorrectHorse1!123");
        var store = new TenantStore(db, "shop", () => now);
        const string actor = "owner@chiga.local";

        var grace = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Grace,
            InvoiceNo = "SB-0001",
            GraceEndsOn = "2027-01-12",
        }, actor);
        Assert.Equal(TenantLifecycle.Grace, grace.Lifecycle);
        Assert.Equal("Grace period", grace.LifecycleLabel);
        Assert.Equal("SB-0001", grace.LifecycleInvoice);
        Assert.Equal("2027-01-12", grace.GraceEndsOn);
        Assert.False(grace.Suspended);
        Assert.Equal(now.ToString("O"), grace.LifecycleSince);

        now = now.AddDays(7);
        var restricted = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Restricted,
            ReasonCode = "invoice_overdue",
            InvoiceNo = "SB-0001",
        }, actor);
        Assert.Equal(TenantLifecycle.Restricted, restricted.Lifecycle);
        Assert.Equal("Restricted · read only", restricted.LifecycleLabel);
        Assert.Equal("invoice_overdue", restricted.LifecycleReason);
        Assert.False(store.IsSuspended());

        now = now.AddDays(2);
        var suspended = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Suspended,
            ReasonCode = "invoice_overdue",
            InvoiceNo = "SB-0001",
            Note = "payment overdue",
        }, actor);
        Assert.Equal(TenantLifecycle.Suspended, suspended.Lifecycle);
        Assert.True(suspended.Suspended);
        Assert.Equal("invoice_overdue", suspended.SuspendedReason);
        Assert.Equal(actor, suspended.SuspendedBy);
        Assert.Equal(now.ToString("O"), suspended.SuspendedAt);
        Assert.True(store.IsSuspended());
        Assert.Equal("1", store.GetMeta("tenant.suspended"));
        Assert.Equal("invoice_overdue", store.GetMeta("tenant.lifecycle.reason"));

        now = now.AddDays(1);
        var resumed = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Active,
        }, actor);
        Assert.Equal(TenantLifecycle.Active, resumed.Lifecycle);
        Assert.False(resumed.Suspended);
        Assert.Equal(string.Empty, resumed.SuspendedReason ?? string.Empty);
        Assert.Equal("0", store.GetMeta("tenant.suspended"));
        Assert.Equal(string.Empty, store.GetMeta("tenant.lifecycle.reason") ?? string.Empty);
        Assert.Equal(string.Empty, store.GetMeta("tenant.lifecycle.invoice") ?? string.Empty);

        // No ledger or access row is touched by a state move.
        Assert.Equal(1, db.Exec("SELECT COUNT(*) AS n FROM access_users").Rows[0].GetInt64("n"));

        var trail = new AuditTrailStore(db, () => now).List();
        Assert.Equal(4, trail.Rows.Count);
        Assert.All(trail.Rows, row =>
        {
            Assert.Equal(actor, row.Actor);
            Assert.Equal("Platform admin", row.Object);
            Assert.Equal("Shop state", row.Action);
            Assert.Equal("platform_admin", row.Kind);
        });
        Assert.Contains(trail.Rows, row => row.Reason == "Grace period · bill SB-0001");
        Assert.Contains(trail.Rows, row => row.Reason == "Restricted · read only · invoice_overdue · bill SB-0001");
        Assert.Contains(trail.Rows, row => row.Reason == "Suspended · invoice_overdue · bill SB-0001 · payment overdue");
        Assert.Contains(trail.Rows, row => row.Reason == "Resumed");
    }

    [Fact]
    public void Tenant_Store_SetLifecycle_Cancel_Close_And_Refusals()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        var store = new TenantStore(db, "shop", () => now);
        const string actor = "owner@chiga.local";

        var noActor = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest { Lifecycle = TenantLifecycle.Grace }, " "));
        Assert.Equal(422, noActor.Status);
        Assert.Equal("Shop state · actor required", noActor.State);

        var invalidState = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest { Lifecycle = "paused" }, actor));
        Assert.Equal(422, invalidState.Status);
        Assert.Equal("Shop state · transition refused", invalidState.State);

        var already = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest { Lifecycle = TenantLifecycle.Active }, actor));
        Assert.Equal(422, already.Status);
        Assert.Equal("Shop state · already in state", already.State);

        var activeToRestricted = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest
            {
                Lifecycle = TenantLifecycle.Restricted,
                ReasonCode = "invoice_overdue",
            }, actor));
        Assert.Equal(422, activeToRestricted.Status);
        Assert.Equal("Shop state · transition refused", activeToRestricted.State);

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest
            {
                Lifecycle = TenantLifecycle.Suspended,
                ReasonCode = "because",
            }, actor));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Shop state · reason required", noReason.State);

        var noCloseOn = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest
            {
                Lifecycle = TenantLifecycle.Canceled,
                ReasonCode = "owner_request",
            }, actor));
        Assert.Equal(422, noCloseOn.Status);
        Assert.Equal("Shop state · transition refused", noCloseOn.State);

        var canceled = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Canceled,
            ReasonCode = "owner_request",
            CloseOn = "2027-01-24",
        }, actor);
        Assert.Equal(TenantLifecycle.Canceled, canceled.Lifecycle);
        Assert.Equal("2027-01-24", canceled.CloseOn);
        Assert.Equal("Canceled · closes 2027-01-24",
            TenantLifecycle.StatusLabel(canceled.Lifecycle, canceled.GraceEndsOn, canceled.CloseOn));

        var closed = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Closed,
            CloseOn = "2027-01-24",
        }, actor);
        Assert.Equal(TenantLifecycle.Closed, closed.Lifecycle);
        Assert.Equal("Closed", closed.LifecycleLabel);

        var reopenClosed = Assert.Throws<ConfigurationRefusalException>(() =>
            store.SetLifecycle(new TenantLifecycleRequest { Lifecycle = TenantLifecycle.Active }, actor));
        Assert.Equal(422, reopenClosed.Status);
        Assert.Equal("Shop state · transition refused", reopenClosed.State);

        // Canceled can be reactivated before closeOn.
        using var second = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(second, () => now);
        var other = new TenantStore(second, "shop", () => now);
        other.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Canceled,
            ReasonCode = "owner_request",
            CloseOn = "2027-01-24",
        }, actor);
        var reactivated = other.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Active,
        }, actor);
        Assert.Equal(TenantLifecycle.Active, reactivated.Lifecycle);
        Assert.Equal(string.Empty, reactivated.CloseOn);
    }

    [Fact]
    public void Legacy_Suspension_Flag_Reads_As_Suspended_Without_A_Lifecycle_Row()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        var store = new TenantStore(db, "shop", () => now);
        store.PutMeta("tenant.suspended", "1");
        store.PutMeta("tenant.suspended.reason", "non-payment");

        Assert.Equal(TenantLifecycle.Suspended, store.GetLifecycleState());
        Assert.True(store.IsSuspended());
        var admin = store.GetAdmin();
        Assert.True(admin.Suspended);
        Assert.Equal("Suspended", admin.LifecycleLabel);
        Assert.Equal("non-payment", admin.SuspendedReason);

        // A row that only ever carried the flag can still be resumed through
        // the lifecycle table.
        var resumed = store.SetLifecycle(new TenantLifecycleRequest
        {
            Lifecycle = TenantLifecycle.Active,
        }, "owner@chiga.local");
        Assert.Equal(TenantLifecycle.Active, resumed.Lifecycle);
        Assert.False(resumed.Suspended);
    }

    [Fact]
    public void Platform_Roles_Map_To_The_Design_Capability_Matrix()
    {
        Assert.Equal(
            new[] { "owner", "billing", "engineer", "support" },
            PlatformRoles.All);
        Assert.True(PlatformRoles.IsRole("owner"));
        Assert.False(PlatformRoles.IsRole("admin"));
        Assert.Equal("owner", PlatformRoles.Normalize(null));
        Assert.Equal("owner", PlatformRoles.Normalize(""));
        Assert.Equal("billing", PlatformRoles.Normalize(" BILLING "));

        // Owner holds everything.
        Assert.True(PlatformRoles.IsCapable("owner", PlatformCapabilities.SettingsWrite));
        Assert.True(PlatformRoles.IsCapable("owner", PlatformCapabilities.Operators));
        Assert.True(PlatformRoles.IsCapable("owner", PlatformCapabilities.LifecycleOwner));

        // Support: reads, onboarding write, never settings write, backup or
        // the shop state.
        Assert.True(PlatformRoles.IsCapable("support", PlatformCapabilities.TenantsRead));
        Assert.True(PlatformRoles.IsCapable("support", PlatformCapabilities.HealthRead));
        Assert.True(PlatformRoles.IsCapable("support", PlatformCapabilities.OnboardingWrite));
        Assert.False(PlatformRoles.IsCapable("support", PlatformCapabilities.SettingsWrite));
        Assert.False(PlatformRoles.IsCapable("support", PlatformCapabilities.Backup));
        Assert.False(PlatformRoles.IsCapable("support", PlatformCapabilities.TenantsWrite));
        Assert.False(PlatformRoles.IsCapable("support", PlatformCapabilities.LifecycleOwner));

        // Billing: plan edit and restrict (tenants write), never backup or
        // suspend.
        Assert.True(PlatformRoles.IsCapable("billing", PlatformCapabilities.TenantsWrite));
        Assert.True(PlatformRoles.IsCapable("billing", PlatformCapabilities.TenantsRead));
        Assert.False(PlatformRoles.IsCapable("billing", PlatformCapabilities.Backup));
        Assert.False(PlatformRoles.IsCapable("billing", PlatformCapabilities.HealthRead));
        Assert.False(PlatformRoles.IsCapable("billing", PlatformCapabilities.LifecycleOwner));

        // Engineer: health and backup, never operators or settings write.
        Assert.True(PlatformRoles.IsCapable("engineer", PlatformCapabilities.HealthRead));
        Assert.True(PlatformRoles.IsCapable("engineer", PlatformCapabilities.Backup));
        Assert.False(PlatformRoles.IsCapable("engineer", PlatformCapabilities.Operators));
        Assert.False(PlatformRoles.IsCapable("engineer", PlatformCapabilities.SettingsWrite));
        Assert.False(PlatformRoles.IsCapable("engineer", PlatformCapabilities.LifecycleOwner));

        // Unknown capability is never granted to a non-owner.
        Assert.False(PlatformRoles.IsCapable("support", "unknown:capability"));
        Assert.False(PlatformRoles.IsCapable("billing", PlatformCapabilities.ApprovalsDecide));
    }
}
