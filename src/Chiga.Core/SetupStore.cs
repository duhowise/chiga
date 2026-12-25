using System.Globalization;

namespace Chiga.Core;

public sealed record OnboardingPlan(
    string ShopName,
    string ShopCode,
    string ManifestName,
    string PaymentInstruction,
    string OwnerFirstName,
    string OwnerLastName,
    string OwnerLogin,
    string OwnerEmail,
    string? OwnerPassword,
    string? OwnerPrehash,
    int UnitsPerBag,
    int SachetVolumeMl,
    int ShelfLifeDays,
    int SellableVolumeMl,
    string ProductSku,
    string ProductName,
    long BagPriceMinor,
    string Currency,
    string CashAccountName,
    string? MomoWalletName,
    string? MomoMsisdn,
    long MomoFloatTargetMinor);

/// <summary>
/// Opens a new shop inside its own tenant Durable Object: the owner account
/// and default bundles, effective-dated shop settings, the first sachet
/// product line/product/opening price, and the cash box plus optional MoMo
/// wallet. All validation runs before the first write, so an invalid request
/// never leaves a partial shop behind.
/// </summary>
public sealed class SetupStore
{
    private const int ShopNameMaxLength = 256;
    private const int ManifestNameMaxLength = 256;
    private const int PaymentInstructionMaxLength = 500;
    private const int OwnerNameMaxLength = 256;
    private const int OwnerLoginMaxLength = 256;
    private const int OwnerPasswordMaxLength = 256;
    private const int SkuMaxLength = 64;
    private const int ProductNameMaxLength = 200;
    private const int CashAccountNameMaxLength = 200;
    private const int WalletNameMaxLength = 100;
    private const int WalletMsisdnMaxLength = 32;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;
    private readonly int _passwordIterations;

    public string TenantId { get; }

    public SetupStore(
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

    public static OnboardingPlan Validate(OnboardingRequest? request)
    {
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Setup · unreadable");
        }

        var shopName = RequireText(request.ShopName, ShopNameMaxLength, "Setup · trading name required");
        var shopCode = NormalizeShopCode(request.ShopCode);
        var manifestName = OptionalText(request.ManifestName, ManifestNameMaxLength) ?? shopName;
        var paymentInstruction = OptionalText(request.PaymentInstruction, PaymentInstructionMaxLength)
            ?? string.Empty;
        var ownerFirstName = RequireText(request.OwnerFirstName, OwnerNameMaxLength, "Setup · first name required");
        var ownerLastName = OptionalText(request.OwnerLastName, OwnerNameMaxLength) ?? string.Empty;
        var ownerLogin = RequireText(request.OwnerLogin, OwnerLoginMaxLength, "Setup · phone or email required");
        var ownerPrehash = string.IsNullOrWhiteSpace(request.OwnerPrehash)
            ? null
            : request.OwnerPrehash.Trim();
        if (ownerPrehash is not null && !AccessCrypto.IsPrehashShaped(ownerPrehash))
        {
            throw new ConfigurationRefusalException(422, "Setup · password required");
        }
        var ownerPassword = ownerPrehash is null
            ? RequireText(request.OwnerPassword, OwnerPasswordMaxLength, "Setup · password required")
            : null;
        var currency = NormalizeCurrency(request.Currency);
        var sku = RequireText(request.ProductSku, SkuMaxLength, "Setup · SKU required");
        var productName = RequireText(request.ProductName, ProductNameMaxLength, "Setup · product name required");
        var cashAccountName = RequireText(
            request.CashAccountName,
            CashAccountNameMaxLength,
            "Setup · cash box required");
        var walletName = OptionalText(request.MomoWalletName, WalletNameMaxLength);
        var walletMsisdn = OptionalText(request.MomoMsisdn, WalletMsisdnMaxLength);

        if (walletName is not null && walletMsisdn is null)
        {
            throw new ConfigurationRefusalException(422, "Setup · wallet number required");
        }
        if (walletMsisdn is not null && walletName is null)
        {
            throw new ConfigurationRefusalException(422, "Setup · wallet name required");
        }

        if (request.UnitsPerBag <= 0)
        {
            throw new ConfigurationRefusalException(422, "Setup · units per bag invalid");
        }
        if (request.SachetVolumeMl <= 0)
        {
            throw new ConfigurationRefusalException(422, "Setup · ml per sachet invalid");
        }
        if (request.UnitsPerBag > int.MaxValue / request.SachetVolumeMl)
        {
            throw new ConfigurationRefusalException(422, "Setup · units per bag invalid");
        }
        if (request.ShelfLifeDays <= 0)
        {
            throw new ConfigurationRefusalException(422, "Setup · shelf life invalid");
        }
        if (request.BagPriceMinor <= 0)
        {
            throw new ConfigurationRefusalException(422, "Setup · bag price invalid");
        }
        if (request.MomoFloatTargetMinor < 0)
        {
            throw new ConfigurationRefusalException(422, "Setup · float target invalid");
        }

        // The sign-up email is confirmed with a code before the shop opens
        // (CHIGA-D-140); it is checked last so field refusals show first.
        var emailText = (request.OwnerEmail ?? string.Empty).Trim();
        var ownerEmail = AccessStore.NormalizeEmail(emailText)
            ?? throw new ConfigurationRefusalException(
                422,
                emailText.Length == 0 ? "Setup · email required" : "Setup · email invalid");

        return new OnboardingPlan(
            shopName,
            shopCode,
            manifestName,
            paymentInstruction,
            ownerFirstName,
            ownerLastName,
            ownerLogin,
            ownerEmail,
            ownerPassword,
            ownerPrehash,
            request.UnitsPerBag,
            request.SachetVolumeMl,
            request.ShelfLifeDays,
            checked(request.UnitsPerBag * request.SachetVolumeMl),
            sku,
            productName,
            request.BagPriceMinor,
            currency,
            cashAccountName,
            walletName,
            walletMsisdn,
            request.MomoFloatTargetMinor);
    }

    public OnboardingResponse Onboard(OnboardingRequest? request)
    {
        var plan = Validate(request);
        TenantMigrations.ApplyPending(_db, _clock);

        var existingUsers = _db.Exec("SELECT COUNT(*) AS n FROM access_users").Rows[0].GetInt64("n");
        if (existingUsers > 0)
        {
            throw new ConfigurationRefusalException(409, "Setup · shop code exists");
        }

        var now = Now();
        var today = DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var access = new AccessStore(_db, TenantId, _clock, _passwordIterations);
        var ownerName = string.Join(
            " ",
            new[] { plan.OwnerFirstName, plan.OwnerLastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
        var owner = access.BootstrapOwner(ownerName, plan.OwnerLogin, plan.OwnerPassword, plan.OwnerPrehash);
        access.ConfirmEmail(owner.Id, plan.OwnerEmail);

        var settings = new SettingsStore(_db, _clock);
        settings.Put("shop.name", new SettingPutRequest { Value = plan.ShopName, EffectiveFrom = today });
        settings.Put("shop.manifest_name", new SettingPutRequest
        {
            Value = plan.ManifestName,
            EffectiveFrom = today,
        });
        if (plan.PaymentInstruction.Length > 0)
        {
            settings.Put("shop.payment_instruction", new SettingPutRequest
            {
                Value = plan.PaymentInstruction,
                EffectiveFrom = today,
            });
        }

        var tenant = new TenantStore(_db, TenantId, _clock);
        tenant.PutMeta("name", plan.ShopName);
        // CHIGA-D-156 (BO-02): the register reads the opened date and the
        // owner from the registry; the tenant meta is their source of truth.
        tenant.PutMeta("tenant.created_at", now);
        tenant.PutMeta("tenant.owner.user_id", owner.Id.ToString(CultureInfo.InvariantCulture));
        tenant.PutMeta("tenant.owner.name", ownerName);
        tenant.PutMeta("tenant.owner.email", plan.OwnerEmail);
        tenant.PutMeta("tenant.lifecycle", TenantLifecycle.Active);
        tenant.PutMeta("tenant.lifecycle.since", now);

        _db.Exec(
            "INSERT INTO configuration_product_lines(" +
            "code, atomic_unit, units_per_sellable, unit_volume_ml, returnable, created_at) " +
            "VALUES (?, ?, ?, ?, 0, ?)",
            "sachet",
            "bag",
            plan.UnitsPerBag,
            plan.SachetVolumeMl,
            now);
        _db.Exec(
            "INSERT INTO configuration_products(" +
            "sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code, created_at) " +
            "VALUES (?, ?, ?, ?, ?, NULL, ?)",
            plan.ProductSku,
            "sachet",
            plan.ProductName,
            plan.SellableVolumeMl,
            plan.ShelfLifeDays,
            now);
        _db.Exec(
            "INSERT INTO configuration_price_items(" +
            "sku, customer_tier, scope, effective_from, effective_to, price_minor, currency, created_at) " +
            "VALUES (?, 'retail', 'Opening', ?, NULL, ?, ?, ?)",
            plan.ProductSku,
            today,
            plan.BagPriceMinor,
            plan.Currency,
            now);
        _db.Exec(
            "INSERT OR REPLACE INTO configuration_price_actors(" +
            "sku, customer_tier, scope, effective_from, created_by) " +
            "VALUES (?, 'retail', 'Opening', ?, ?)",
            plan.ProductSku,
            today,
            ownerName);
        _db.Exec(
            "INSERT INTO money_accounts(" +
            "code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES (?, ?, 'cash', NULL, 0, ?, ?)",
            "cash",
            plan.CashAccountName,
            plan.Currency,
            now);

        string? momoAccountCode = null;
        if (plan.MomoWalletName is not null && plan.MomoMsisdn is not null)
        {
            momoAccountCode = "momo";
            _db.Exec(
                "INSERT INTO money_accounts(" +
                "code, name, kind, msisdn, float_target_minor, currency, created_at) " +
                "VALUES (?, ?, 'momo', ?, ?, ?, ?)",
                "momo",
                plan.MomoWalletName,
                plan.MomoMsisdn,
                plan.MomoFloatTargetMinor,
                plan.Currency,
                now);
        }

        tenant.AppendAuditEvent("setup", plan.ShopCode);

        return new OnboardingResponse(
            TenantId,
            plan.ShopCode,
            plan.ShopName,
            plan.OwnerLogin,
            plan.ProductSku,
            "Opening price list",
            "cash",
            momoAccountCode);
    }

    private string Now() => _clock().ToString("O");

    private static string RequireText(string? value, int maxLength, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, "Setup · field too long");
        }
        return trimmed;
    }

    private static string? OptionalText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, "Setup · field too long");
        }
        return trimmed;
    }

    private static string NormalizeShopCode(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 64
            || normalized[0] == '-'
            || normalized[^1] == '-'
            || normalized.Contains("--", StringComparison.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Setup · shop code invalid");
        }

        foreach (var ch in normalized)
        {
            var valid = ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-';
            if (!valid)
            {
                throw new ConfigurationRefusalException(422, "Setup · shop code invalid");
            }
        }
        return normalized;
    }

    private static string NormalizeCurrency(string? value)
    {
        var currency = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, "Setup · currency invalid");
        }
        return currency;
    }
}
