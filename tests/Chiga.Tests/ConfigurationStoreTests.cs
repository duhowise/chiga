using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ConfigurationStoreTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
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
    public void Setup_Onboards_A_Valid_Shop_And_Persists_All_Setup_Surfaces()
    {
        using var db = new SqliteTenantDatabase();
        var setup = new SetupStore(db, "adom-nsuo", () => FixedNow);

        var response = setup.Onboard(ValidRequest());

        Assert.Equal("adom-nsuo", response.TenantId);
        Assert.Equal("adom-nsuo", response.ShopCode);
        Assert.Equal("Adom Nsuo Pure Water", response.ShopName);
        Assert.Equal(OwnerLogin, response.OwnerLogin);
        Assert.Equal("SACHET-BAG", response.ProductSku);
        Assert.Equal("Opening price list", response.PriceList);
        Assert.Equal("cash", response.CashAccountCode);
        Assert.Equal("momo", response.MomoAccountCode);

        var access = new AccessStore(db, "adom-nsuo", () => FixedNow);
        var session = access.SignIn(OwnerLogin, OwnerPassword, "setup-test");
        Assert.NotNull(session);
        Assert.Equal("Ama Mensah", session!.User.Name);
        Assert.Equal(new[] { "owner" }, session.User.Roles);
        Assert.Equal(53, session.Permissions.Count);
        Assert.Contains("Configuration.Settings.Read", session.Permissions);
        Assert.Contains("Configuration.Settings.Write", session.Permissions);
        var confirmed = access.GetEmailState(session.User.Id);
        Assert.Equal(OwnerLogin, confirmed.Email);
        Assert.True(confirmed.Verified);
        Assert.Contains("Configuration.Retention.Read", session.Permissions);
        Assert.Contains("Configuration.Retention.Write", session.Permissions);

        var settings = new SettingsStore(db, () => FixedNow);
        var name = settings.Get("shop.name", "2026-12-17");
        Assert.NotNull(name);
        Assert.Equal("Adom Nsuo Pure Water", name!.Value);
        Assert.Equal("2026-12-17", name.EffectiveFrom);
        Assert.Equal("Owner", name.Authority);
        Assert.Equal("Adom Nsuo", settings.Get("shop.manifest_name", "2026-12-17")!.Value);
        Assert.Equal("Pay MTN MoMo · 024 400 0001",
            settings.Get("shop.payment_instruction", "2026-12-17")!.Value);
        Assert.Null(settings.Get("shop.name", "2026-12-16"));

        var store = new TenantStore(db, "adom-nsuo", () => FixedNow);
        var health = store.Health();
        Assert.Equal("Adom Nsuo Pure Water", health.Name);
        Assert.Equal(29, health.Schema.Applied);
        Assert.Equal(0, health.Schema.Pending);
        Assert.Equal("0029 · ops request errors", health.Schema.Latest);
        Assert.Equal(97, health.Storage.Tables);
        Assert.Contains(store.ListAuditEvents(), row =>
            row.Kind == "setup" && row.Payload == "adom-nsuo");

        var line = db.Exec(
            "SELECT code, atomic_unit, units_per_sellable, unit_volume_ml, returnable " +
            "FROM configuration_product_lines").Rows.Single();
        Assert.Equal("sachet", line.GetString("code"));
        Assert.Equal("bag", line.GetString("atomic_unit"));
        Assert.Equal(30, line.GetInt64("units_per_sellable"));
        Assert.Equal(500, line.GetInt64("unit_volume_ml"));
        Assert.False(line.GetBool("returnable"));

        var product = db.Exec(
            "SELECT sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code " +
            "FROM configuration_products").Rows.Single();
        Assert.Equal("SACHET-BAG", product.GetString("sku"));
        Assert.Equal("sachet", product.GetString("line_code"));
        Assert.Equal("Sachet water · bag", product.GetString("name"));
        Assert.Equal(15000, product.GetInt64("volume_ml"));
        Assert.Equal(90, product.GetInt64("shelf_life_days"));
        Assert.Null(product.GetNullableString("tax_rate_code"));

        var price = db.Exec(
            "SELECT sku, customer_tier, scope, effective_from, effective_to, price_minor, currency " +
            "FROM configuration_price_items").Rows.Single();
        Assert.Equal("SACHET-BAG", price.GetString("sku"));
        Assert.Equal("retail", price.GetString("customer_tier"));
        Assert.Equal("Opening", price.GetString("scope"));
        Assert.Equal("2026-12-17", price.GetString("effective_from"));
        Assert.Null(price.GetNullableString("effective_to"));
        Assert.Equal(1200, price.GetInt64("price_minor"));
        Assert.Equal("GHS", price.GetString("currency"));

        var accounts = db.Exec(
            "SELECT code, name, kind, msisdn, float_target_minor, currency " +
            "FROM money_accounts ORDER BY code").Rows;
        Assert.Equal(2, accounts.Count);
        Assert.Equal("cash", accounts[0].GetString("code"));
        Assert.Equal("Cash box", accounts[0].GetString("name"));
        Assert.Equal("cash", accounts[0].GetString("kind"));
        Assert.Null(accounts[0].GetNullableString("msisdn"));
        Assert.Equal(0, accounts[0].GetInt64("float_target_minor"));
        Assert.Equal("GHS", accounts[0].GetString("currency"));
        Assert.Equal("momo", accounts[1].GetString("code"));
        Assert.Equal("MTN MoMo", accounts[1].GetString("name"));
        Assert.Equal("momo", accounts[1].GetString("kind"));
        Assert.Equal("024 400 0001", accounts[1].GetString("msisdn"));
        Assert.Equal(50000, accounts[1].GetInt64("float_target_minor"));

        var duplicate = Assert.Throws<ConfigurationRefusalException>(
            () => setup.Onboard(ValidRequest()));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Setup · shop code exists", duplicate.State);
        Assert.Equal(1, Count(db, "access_users"));
        Assert.Equal(1, Count(db, "configuration_product_lines"));
    }

    [Fact]
    public void Setup_Without_A_Wallet_Creates_Only_The_Cash_Account()
    {
        using var db = new SqliteTenantDatabase();
        var setup = new SetupStore(db, "adom-nsuo", () => FixedNow);
        var request = ValidRequest();
        request.MomoWalletName = null;
        request.MomoMsisdn = null;
        request.MomoFloatTargetMinor = 0;

        var response = setup.Onboard(request);

        Assert.Null(response.MomoAccountCode);
        Assert.Equal(1, Count(db, "money_accounts"));
        var cash = db.Exec("SELECT code, kind FROM money_accounts").Rows.Single();
        Assert.Equal("cash", cash.GetString("code"));
        Assert.Equal("cash", cash.GetString("kind"));
    }

    [Fact]
    public void Setup_Refuses_Invalid_Requests_Before_Any_Write()
    {
        AssertSetupRefused(nullRequest: true, status: 400, state: "Setup · unreadable");
        AssertSetupRefused(request => request.ShopName = " ",
            state: "Setup · trading name required");
        AssertSetupRefused(request => request.ShopCode = "Adom Nsuo!",
            state: "Setup · shop code invalid");
        AssertSetupRefused(request => request.OwnerFirstName = " ",
            state: "Setup · first name required");
        AssertSetupRefused(request => request.OwnerLogin = " ",
            state: "Setup · phone or email required");
        AssertSetupRefused(request => request.OwnerPassword = "",
            state: "Setup · password required");
        AssertSetupRefused(request => request.Currency = "cedis",
            state: "Setup · currency invalid");
        AssertSetupRefused(request => request.BagPriceMinor = 0,
            state: "Setup · bag price invalid");
        AssertSetupRefused(request => request.OwnerEmail = " ",
            state: "Setup · email required");
        AssertSetupRefused(request => request.OwnerEmail = "not-an-email",
            state: "Setup · email invalid");
        AssertSetupRefused(request =>
        {
            request.MomoWalletName = "MTN MoMo";
            request.MomoMsisdn = null;
        }, state: "Setup · wallet number required");
        AssertSetupRefused(request =>
        {
            request.MomoWalletName = null;
            request.MomoMsisdn = "024 400 0001";
        }, state: "Setup · wallet name required");
        AssertSetupRefused(request => request.UnitsPerBag = 0,
            state: "Setup · units per bag invalid");
        AssertSetupRefused(request => request.SachetVolumeMl = 0,
            state: "Setup · ml per sachet invalid");
        AssertSetupRefused(request => request.ShelfLifeDays = 0,
            state: "Setup · shelf life invalid");
        AssertSetupRefused(request => request.ProductSku = " ",
            state: "Setup · SKU required");
        AssertSetupRefused(request => request.ProductName = "",
            state: "Setup · product name required");
        AssertSetupRefused(request => request.CashAccountName = " ",
            state: "Setup · cash box required");
        AssertSetupRefused(request => request.MomoFloatTargetMinor = -1,
            state: "Setup · float target invalid");
    }

    [Fact]
    public void Settings_Are_Effective_Dated_And_A_Blank_Value_Is_Valid()
    {
        using var db = new SqliteTenantDatabase();
        var store = new SettingsStore(db, () => FixedNow);
        Assert.Empty(store.List().Items);
        Assert.Null(store.Get("shop.name", "2026-12-17"));

        var first = store.Put("shop.name", new SettingPutRequest
        {
            Value = "Adom",
            EffectiveFrom = "2026-12-01",
        });
        Assert.Equal(new SettingResponse("shop.name", "Adom", "2026-12-01", "Owner"), first);
        Assert.Null(store.Get("shop.name", "2026-11-30"));
        Assert.Equal("Adom", store.Get("shop.name", "2026-12-01")!.Value);
        Assert.Equal("Adom", store.Get("shop.name", "2026-12-17")!.Value);

        store.Put("shop.name", new SettingPutRequest
        {
            Value = "Adom Nsuo",
            EffectiveFrom = "2027-01-01",
        });
        Assert.Equal("Adom", store.Get("shop.name", "2026-12-31")!.Value);
        Assert.Equal("Adom Nsuo", store.Get("shop.name", "2027-01-01")!.Value);

        // Same key + same effective date updates that row in place.
        store.Put("shop.name", new SettingPutRequest
        {
            Value = "Adom Nsuo Pure Water",
            EffectiveFrom = "2026-12-01",
        });
        Assert.Equal("Adom Nsuo Pure Water", store.Get("shop.name", "2026-12-01")!.Value);
        Assert.Equal("Adom Nsuo", store.Get("shop.name", "2027-01-01")!.Value);
        Assert.Equal(2, Count(db, "configuration_settings"));

        var blank = store.Put("shop.manifest_name", new SettingPutRequest
        {
            Value = string.Empty,
            EffectiveFrom = "2027-06-01",
        });
        Assert.Equal(string.Empty, blank.Value);
        Assert.Equal(string.Empty, store.Get("shop.manifest_name", "2027-06-01")!.Value);
        Assert.Equal(3, store.List().Items.Count);
        Assert.Equal(
            new[] { "shop.manifest_name", "shop.name", "shop.name" },
            store.List().Items.Select(row => row.Key));

        AssertRefused(() => store.Put(" ", new SettingPutRequest { Value = "x", EffectiveFrom = "2026-12-17" }),
            "Settings · key required");
        AssertRefused(() => store.Put(new string('k', 201),
            new SettingPutRequest { Value = "x", EffectiveFrom = "2026-12-17" }),
            "Settings · key too long");
        AssertRefused(() => store.Put("shop.name",
            new SettingPutRequest { Value = new string('x', 4001), EffectiveFrom = "2026-12-17" }),
            "Settings · value too long");
        AssertRefused(() => store.Put("shop.name",
            new SettingPutRequest { Value = null, EffectiveFrom = "2026-12-17" }),
            "Settings · value required");
        AssertRefused(() => store.Put("shop.name",
            new SettingPutRequest { Value = "x", EffectiveFrom = "17/12/2026" }),
            "Settings · effective from invalid");
        AssertRefused(() => store.Put("shop.name", null), "Settings · unreadable", 400);
        AssertRefused(() => store.Get("shop.name", "not-a-date"), "Settings · date invalid");
    }

    [Fact]
    public void Retention_Ships_Blank_Blocked_And_Refuses_Invalid_Policies()
    {
        using var db = new SqliteTenantDatabase();
        var store = new RetentionStore(db, () => FixedNow);

        var register = store.GetRegister();
        Assert.Equal(RetentionStore.RecordClasses, register.Classes.Select(row => row.RecordClass));
        Assert.Equal(new[] { "Production", "Quality", "Stock", "Sales", "Money", "Identity" },
            register.Classes.Select(row => row.RecordClassLabel));
        Assert.Equal(6, register.ClassesUnconfigured);
        Assert.True(register.ImportBlocked);
        Assert.Equal("retention_unconfigured", register.BlockCode);
        Assert.All(register.Classes, row =>
        {
            Assert.Null(row.PeriodMonths);
            Assert.Null(row.EffectiveFrom);
            Assert.Null(row.Authority);
            Assert.Null(row.Note);
            Assert.Equal("unconfigured", row.State);
        });

        var import = Assert.Throws<ConfigurationRefusalException>(() => store.RequireImportAllowed());
        Assert.Equal(409, import.Status);
        Assert.Equal("Retention · not configured", import.State);

        AssertRefused(() => store.Set(new RetentionSetRequest
        {
            RecordClass = "production",
            PeriodMonths = 0,
            EffectiveFrom = "2026-12-17",
        }, "owner"), "Retention · period invalid", 422);
        AssertRefused(() => store.Set(new RetentionSetRequest
        {
            RecordClass = "production",
            PeriodMonths = 36,
            EffectiveFrom = "2026-12-17",
        }, "owner"), "Retention · below statutory floor", 422);
        AssertRefused(() => store.Set(new RetentionSetRequest
        {
            RecordClass = "everything",
            PeriodMonths = 84,
            EffectiveFrom = "2026-12-17",
        }, "owner"), "Retention · record class unknown", 422);
        AssertRefused(() => store.Set(new RetentionSetRequest
        {
            RecordClass = "production",
            PeriodMonths = 72,
            EffectiveFrom = "17/12/2026",
        }, "owner"), "Retention · effective from invalid", 422);
        AssertRefused(() => store.Set(null, "owner"), "Retention · unreadable", 400);

        // A blank row is a real record: somebody looked and had no answer yet.
        var blank = store.Set(new RetentionSetRequest
        {
            RecordClass = "production",
            PeriodMonths = null,
            EffectiveFrom = "2026-12-17",
            Authority = "counsel",
            Note = "counsel has not answered",
        }, "owner");
        Assert.Equal(6, blank.ClassesUnconfigured);
        Assert.True(blank.ImportBlocked);
        var production = blank.Classes.Single(row => row.RecordClass == "production");
        Assert.Null(production.PeriodMonths);
        Assert.Equal("2026-12-17", production.EffectiveFrom);
        Assert.Equal("counsel", production.Authority);
        Assert.Equal("counsel has not answered", production.Note);
        Assert.Equal("unconfigured", production.State);
        Assert.Equal(1, Count(db, "configuration_retention_policies"));

        foreach (var recordClass in RetentionStore.RecordClasses)
        {
            store.Set(new RetentionSetRequest
            {
                RecordClass = recordClass,
                PeriodMonths = 72,
                EffectiveFrom = "2026-12-17",
                Authority = "counsel",
            }, "owner");
        }
        var complete = store.GetRegister();
        Assert.False(complete.ImportBlocked);
        Assert.Null(complete.BlockCode);
        Assert.Equal(0, complete.ClassesUnconfigured);
        Assert.All(complete.Classes, row => Assert.Equal("set", row.State));
        store.RequireImportAllowed();

        // Shortening is a correction and says why; the earlier row stays.
        store.Set(new RetentionSetRequest
        {
            RecordClass = "sales",
            PeriodMonths = 96,
            EffectiveFrom = "2027-01-01",
        }, "owner");
        var shorten = Assert.Throws<ConfigurationRefusalException>(() => store.Set(
            new RetentionSetRequest
            {
                RecordClass = "sales",
                PeriodMonths = 84,
                EffectiveFrom = "2027-02-01",
            },
            "owner"));
        Assert.Equal(422, shorten.Status);
        Assert.Equal("Retention · reason required", shorten.State);

        store.Set(new RetentionSetRequest
        {
            RecordClass = "sales",
            PeriodMonths = 84,
            EffectiveFrom = "2027-02-01",
            Authority = "counsel",
            Note = "the authority revised the period down",
        }, "owner");
        Assert.Equal(9, Count(db, "configuration_retention_policies"));
        var salesRows = db.Exec(
            "SELECT period_months, note FROM configuration_retention_policies " +
            "WHERE record_class = 'sales' ORDER BY id").Rows;
        Assert.Equal(3, salesRows.Count);
        Assert.Equal(72, salesRows[0].GetInt64("period_months"));
        Assert.Equal(96, salesRows[1].GetInt64("period_months"));
        Assert.Equal(84, salesRows[2].GetInt64("period_months"));
        Assert.Equal("the authority revised the period down", salesRows[2].GetString("note"));
    }

    [Fact]
    public void Configuration_Dtos_Serialize_As_CamelCase_With_Source_Generated_Context()
    {
        using var db = new SqliteTenantDatabase();
        var store = new RetentionStore(db, () => FixedNow);
        var register = store.GetRegister();
        var json = JsonSerializer.Serialize(
            register,
            ConfigurationJsonContext.Default.RetentionRegisterResponse);
        Assert.Contains("\"importBlocked\":true", json);
        Assert.Contains("\"blockCode\":\"retention_unconfigured\"", json);
        Assert.Contains("\"classesUnconfigured\":6", json);
        Assert.Contains("\"recordClass\":\"production\"", json);
        Assert.Contains("\"recordClassLabel\":\"Production\"", json);
        Assert.Contains("\"periodMonths\":null", json);
        Assert.Contains("\"state\":\"unconfigured\"", json);

        var response = new OnboardingResponse(
            "adom-nsuo",
            "adom-nsuo",
            "Adom Nsuo Pure Water",
            OwnerLogin,
            "SACHET-BAG",
            "Opening price list",
            "cash",
            null);
        var onboardingJson = JsonSerializer.Serialize(
            response,
            ConfigurationJsonContext.Default.OnboardingResponse);
        Assert.Contains("\"tenantId\":\"adom-nsuo\"", onboardingJson);
        Assert.Contains("\"cashAccountCode\":\"cash\"", onboardingJson);
        Assert.Contains("\"momoAccountCode\":null", onboardingJson);

        var settingsJson = JsonSerializer.Serialize(
            new SettingsListResponse(new List<SettingResponse>
            {
                new("shop.name", "Adom Nsuo Pure Water", "2026-12-17", "Owner"),
            }),
            ConfigurationJsonContext.Default.SettingsListResponse);
        Assert.Contains("\"items\":[", settingsJson);
        Assert.Contains("\"effectiveFrom\":\"2026-12-17\"", settingsJson);
        Assert.Contains("\"authority\":\"Owner\"", settingsJson);
    }

    private static void AssertSetupRefused(
        Action<OnboardingRequest>? mutate = null,
        int status = 422,
        string? state = null,
        bool nullRequest = false)
    {
        using var db = new SqliteTenantDatabase();
        var store = new SetupStore(db, "adom-nsuo", () => FixedNow);
        OnboardingRequest? request = nullRequest ? null : ValidRequest();
        if (request is not null && mutate is not null)
        {
            mutate(request);
        }

        var refused = Assert.Throws<ConfigurationRefusalException>(
            () => store.Onboard(request));
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
        // Validation happens before ApplyPending, so a refused setup writes
        // nothing at all, not even schema rows.
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'")
            .Rows[0].GetInt64("n"));
    }

    private static void AssertRefused(Action action, string state, int status = 422)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    private static long Count(SqliteTenantDatabase db, string table)
        => db.Exec($"SELECT COUNT(*) AS n FROM {table}").Rows[0].GetInt64("n");
}
