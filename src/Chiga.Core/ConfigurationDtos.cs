using System.Text.Json.Serialization;

namespace Chiga.Core;

// Effective-dated settings ---------------------------------------------------

public sealed record SettingResponse(
    string Key,
    string Value,
    string EffectiveFrom,
    string Authority);

public sealed class SettingPutRequest
{
    public string? Value { get; set; }
    public string? EffectiveFrom { get; set; }
}

public sealed record SettingsListResponse(List<SettingResponse> Items);

// Retention register --------------------------------------------------------

public sealed record RetentionClassResponse(
    string RecordClass,
    string RecordClassLabel,
    int? PeriodMonths,
    string? EffectiveFrom,
    string? Authority,
    string? Note,
    string State);

public sealed record RetentionRegisterResponse(
    bool ImportBlocked,
    string? BlockCode,
    int ClassesUnconfigured,
    List<RetentionClassResponse> Classes);

public sealed class RetentionSetRequest
{
    public string? RecordClass { get; set; }
    public int? PeriodMonths { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? Authority { get; set; }
    public string? Note { get; set; }
}

// Product lines and products ------------------------------------------------

public sealed record ProductLineResponse(
    string Code,
    string Label,
    string AtomicUnit,
    int UnitsPerSellable,
    int UnitVolumeMl,
    int SellableVolumeMl,
    string CapacityUnit,
    bool Returnable,
    string? TaxRateCode,
    string State);

public sealed record ProductLineListResponse(
    List<ProductLineResponse> Items,
    int Total,
    int InUse);

public sealed class ProductLineCreateRequest
{
    public string? Code { get; set; }
    public string? AtomicUnit { get; set; }
    public int UnitsPerSellable { get; set; }
    public int UnitVolumeMl { get; set; }
    public bool Returnable { get; set; }
}

public sealed class ProductLineUpdateRequest
{
    public string? AtomicUnit { get; set; }
    public int UnitsPerSellable { get; set; }
    public int UnitVolumeMl { get; set; }
    public bool Returnable { get; set; }
}

public sealed record ProductResponse(
    string Sku,
    string LineCode,
    string LineLabel,
    string Name,
    int VolumeMl,
    int ShelfLifeDays,
    string? TaxRateCode);

public sealed record ProductListResponse(List<ProductResponse> Items);

public sealed class ProductCreateRequest
{
    public string? LineCode { get; set; }
    public string? Sku { get; set; }
    public string? Name { get; set; }
    public int VolumeMl { get; set; }
    public int ShelfLifeDays { get; set; }
    public string? TaxRateCode { get; set; }
}

public sealed class ProductUpdateRequest
{
    public string? Name { get; set; }
    public int VolumeMl { get; set; }
    public int ShelfLifeDays { get; set; }
    public string? TaxRateCode { get; set; }
}

// Price lists ---------------------------------------------------------------

public sealed record PriceListItemResponse(
    string Sku,
    string UnitLabel,
    string CustomerTier,
    string Scope,
    long PriceMinor,
    string Currency,
    string EffectiveFrom,
    string? EffectiveTo,
    string? CreatedBy,
    string CreatedAt,
    string UsedBy,
    string Status);

public sealed record PriceListResponse(
    List<PriceListItemResponse> Items,
    int Total,
    int Current,
    int Scheduled,
    int Superseded);

public sealed class PriceListCreateRequest
{
    public string? Sku { get; set; }
    public string? CustomerTier { get; set; }
    public string? Scope { get; set; }
    public long? PriceMinor { get; set; }
    public string? Currency { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
}

// Tax rates ------------------------------------------------------------------

public sealed record TaxRatePartResponse(
    int Seq,
    string Name,
    decimal Percent,
    string AmountType,
    string Direction,
    bool Inclusive,
    string PostingKey,
    string Base,
    long? FixedAmountMinor,
    string? FixedAmountCurrency);

public sealed record TaxRateResponse(
    long Id,
    string Code,
    string Name,
    string LineCode,
    string Base,
    string EffectiveFrom,
    string? EffectiveTo,
    decimal TotalPercent,
    List<TaxRatePartResponse> Parts,
    string CreatedBy,
    string CreatedAt,
    string State);

public sealed record TaxRateListResponse(
    List<TaxRateResponse> Items,
    int Total,
    int Parts,
    int InForce);

public sealed class TaxRatePartRequest
{
    public int Seq { get; set; }
    public string? Name { get; set; }
    public decimal Percent { get; set; }
    public string? AmountType { get; set; }
    public string? Direction { get; set; }
    public bool Inclusive { get; set; }
    public string? PostingKey { get; set; }
    public string? Base { get; set; }
    public long? FixedAmountMinor { get; set; }
    public string? FixedAmountCurrency { get; set; }
}

public sealed class TaxRateCreateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? LineCode { get; set; }
    public string? Base { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public List<TaxRatePartRequest>? Parts { get; set; }
}

public sealed class TaxRateCloseRequest
{
    public string? EffectiveTo { get; set; }
}

// Credit terms ---------------------------------------------------------------

public sealed record CreditTermsResponse(
    long Id,
    string Customer,
    long LimitMinor,
    string Currency,
    int Days,
    string ApprovedBy,
    string EffectiveFrom,
    string? Note,
    string CreatedBy,
    string CreatedAt);

public sealed record CreditTermsListResponse(List<CreditTermsResponse> Items, int Total);

public sealed class CreditTermsCreateRequest
{
    public string? Customer { get; set; }
    public long? LimitMinor { get; set; }
    public string? Currency { get; set; }
    public int? Days { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? Note { get; set; }
}

// New-shop onboarding -------------------------------------------------------

public sealed class OnboardingRequest
{
    public string? InviteCode { get; set; }
    public string? ShopName { get; set; }
    public string? ShopCode { get; set; }
    public string? ManifestName { get; set; }
    public string? PaymentInstruction { get; set; }
    public string? OwnerFirstName { get; set; }
    public string? OwnerLastName { get; set; }
    public string? OwnerLogin { get; set; }
    public string? OwnerEmail { get; set; }
    public string? EmailCode { get; set; }
    public string? OwnerPassword { get; set; }
    public string? OwnerPrehash { get; set; }
    public int UnitsPerBag { get; set; }
    public int SachetVolumeMl { get; set; }
    public int ShelfLifeDays { get; set; }
    public string? ProductSku { get; set; }
    public string? ProductName { get; set; }
    public long BagPriceMinor { get; set; }
    public string? Currency { get; set; }
    public string? CashAccountName { get; set; }
    public string? MomoWalletName { get; set; }
    public string? MomoMsisdn { get; set; }
    public long MomoFloatTargetMinor { get; set; }
}

public sealed record OnboardingResponse(
    string TenantId,
    string ShopCode,
    string ShopName,
    string OwnerLogin,
    string ProductSku,
    string PriceList,
    string CashAccountCode,
    string? MomoAccountCode);

// Sign-up email confirmation (CHIGA-D-140): the Setup wizard asks for a code
// before the shop opens. The pending code lives in the OPS KV namespace keyed
// by the hash of the normalized email; only the code hash is stored.
public sealed class OnboardingEmailRequest
{
    public string? Email { get; set; }
    public string? ShopName { get; set; }
}

public sealed record OnboardingEmailResponse(
    string Email,
    string Masked,
    int ExpiresInMinutes);

public sealed class OnboardingEmailRecord
{
    public string Email { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public string ExpiresAt { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public string WindowStart { get; set; } = string.Empty;
    public int SentCount { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SettingResponse))]
[JsonSerializable(typeof(SettingPutRequest))]
[JsonSerializable(typeof(SettingsListResponse))]
[JsonSerializable(typeof(RetentionClassResponse))]
[JsonSerializable(typeof(RetentionRegisterResponse))]
[JsonSerializable(typeof(RetentionSetRequest))]
[JsonSerializable(typeof(ProductLineResponse))]
[JsonSerializable(typeof(ProductUnitResponse))]
[JsonSerializable(typeof(ProductLineListResponse))]
[JsonSerializable(typeof(ProductLineCreateRequest))]
[JsonSerializable(typeof(ProductLineUpdateRequest))]
[JsonSerializable(typeof(ProductResponse))]
[JsonSerializable(typeof(ProductListResponse))]
[JsonSerializable(typeof(ProductCreateRequest))]
[JsonSerializable(typeof(ProductUpdateRequest))]
[JsonSerializable(typeof(PriceListItemResponse))]
[JsonSerializable(typeof(PriceListResponse))]
[JsonSerializable(typeof(PriceListCreateRequest))]
[JsonSerializable(typeof(TaxRatePartResponse))]
[JsonSerializable(typeof(TaxRateResponse))]
[JsonSerializable(typeof(TaxRateListResponse))]
[JsonSerializable(typeof(TaxRatePartRequest))]
[JsonSerializable(typeof(TaxRateCreateRequest))]
[JsonSerializable(typeof(TaxRateCloseRequest))]
[JsonSerializable(typeof(CreditTermsResponse))]
[JsonSerializable(typeof(CreditTermsListResponse))]
[JsonSerializable(typeof(CreditTermsCreateRequest))]
[JsonSerializable(typeof(OnboardingRequest))]
[JsonSerializable(typeof(OnboardingResponse))]
[JsonSerializable(typeof(OnboardingEmailRequest))]
[JsonSerializable(typeof(OnboardingEmailResponse))]
public partial class ConfigurationJsonContext : JsonSerializerContext;

public sealed record ProductUnitResponse(
    string Sku,
    string ProductName,
    string LineCode,
    string LineLabel,
    string AtomicUnit,
    int UnitsPerSellable,
    int UnitVolumeMl,
    int SellableVolumeMl,
    string CapacityUnit,
    bool Returnable);
