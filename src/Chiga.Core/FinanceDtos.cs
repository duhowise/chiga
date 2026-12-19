using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class RecurringTemplateCreateRequest
{
    public string? Name { get; set; }
    public string? Category { get; set; }
    public string? SupplierCode { get; set; }
    public string? AccountRef { get; set; }
    public long? ExpectedMinor { get; set; }
    public string? Frequency { get; set; }
    public string? NextDue { get; set; }
    public string? Evidence { get; set; }
}

public sealed class RecurringOccurrenceRequest
{
    public string? BusinessDate { get; set; }
    public long? ActualMinor { get; set; }
    public string? Evidence { get; set; }
}

public sealed record RecurringTemplateResponse(
    string TemplateNo,
    string Name,
    string Category,
    string SupplierCode,
    string? AccountRef,
    long ExpectedMinor,
    string Frequency,
    string NextDue,
    string State,
    string? LastPostedDate,
    string? LastBillDocNo,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record RecurringTemplateListResponse(
    List<RecurringTemplateResponse> Items,
    int Total,
    int Active);

public sealed record RecurringOccurrenceResponse(
    RecurringTemplateResponse Template,
    string BillDocNo,
    long AmountMinor,
    string BusinessDate);

public sealed class FixedAssetCreateRequest
{
    public string? AcquisitionDate { get; set; }
    public string? Name { get; set; }
    public string? Category { get; set; }
    public long? CostMinor { get; set; }
    public long? ResidualMinor { get; set; }
    public int? UsefulLifeMonths { get; set; }
    public string? AccountCode { get; set; }
    public string? Evidence { get; set; }
}

public sealed class DepreciationPostRequest
{
    public string? PeriodKey { get; set; }
    public string? BusinessDate { get; set; }
    public string? Evidence { get; set; }
}

public sealed record DepreciationRowResponse(
    string AssetNo,
    string AssetName,
    string PeriodKey,
    string BusinessDate,
    long AmountMinor);

public sealed record DepreciationPostResponse(
    string PeriodKey,
    List<DepreciationRowResponse> Rows,
    long TotalMinor,
    string Evidence);

public sealed record FixedAssetResponse(
    string AssetNo,
    string Name,
    string Category,
    string AcquisitionDate,
    long CostMinor,
    long ResidualMinor,
    int UsefulLifeMonths,
    long MonthlyDepreciationMinor,
    long AccumulatedDepreciationMinor,
    long NetBookValueMinor,
    string Status,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record FixedAssetListResponse(
    List<FixedAssetResponse> Items,
    int Total,
    long CostMinor,
    long NetBookValueMinor);

public sealed class LoanCreateRequest
{
    public string? LenderName { get; set; }
    public long? PrincipalMinor { get; set; }
    public int? AnnualRateBps { get; set; }
    public int? TermMonths { get; set; }
    public string? StartDate { get; set; }
    public string? AccountCode { get; set; }
    public string? Evidence { get; set; }
}

public sealed class LoanPaymentRequest
{
    public int? InstallmentNo { get; set; }
    public string? BusinessDate { get; set; }
    public string? AccountCode { get; set; }
    public string? Evidence { get; set; }
}

public sealed record LoanInstallmentResponse(
    int InstallmentNo,
    string DueDate,
    long PrincipalMinor,
    long InterestMinor,
    long TotalMinor,
    string State);

public sealed record LoanResponse(
    string LoanNo,
    string LenderName,
    long PrincipalMinor,
    int AnnualRateBps,
    int TermMonths,
    string StartDate,
    string AccountCode,
    long PaidPrincipalMinor,
    long PaidInterestMinor,
    long OutstandingPrincipalMinor,
    string Status,
    string Evidence,
    string CreatedBy,
    string CreatedAt,
    List<LoanInstallmentResponse> Schedule);

public sealed record LoanListResponse(
    List<LoanResponse> Items,
    int Total,
    long OutstandingPrincipalMinor);

public sealed record LoanPaymentResponse(
    LoanResponse Loan,
    LoanInstallmentResponse Installment,
    string MovementNo);

public sealed class RecurringTemplateRecord
{
    public string TemplateNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string SupplierCode { get; set; } = string.Empty;
    public string? AccountRef { get; set; }
    public long ExpectedMinor { get; set; }
    public string Frequency { get; set; } = "monthly";
    public string NextDue { get; set; } = string.Empty;
    public string State { get; set; } = "active";
    public string? LastPostedDate { get; set; }
    public string? LastBillDocNo { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class FixedAssetRecord
{
    public string AssetNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string AcquisitionDate { get; set; } = string.Empty;
    public long CostMinor { get; set; }
    public long ResidualMinor { get; set; }
    public int UsefulLifeMonths { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class DepreciationRecord
{
    public string AssetNo { get; set; } = string.Empty;
    public string PeriodKey { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public long AmountMinor { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class LoanRecord
{
    public string LoanNo { get; set; } = string.Empty;
    public string LenderName { get; set; } = string.Empty;
    public long PrincipalMinor { get; set; }
    public int AnnualRateBps { get; set; }
    public int TermMonths { get; set; }
    public string StartDate { get; set; } = string.Empty;
    public string AccountCode { get; set; } = string.Empty;
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<LoanInstallmentRecord> Schedule { get; set; } = new();
}

public sealed class LoanInstallmentRecord
{
    public int InstallmentNo { get; set; }
    public string DueDate { get; set; } = string.Empty;
    public long PrincipalMinor { get; set; }
    public long InterestMinor { get; set; }
    public string? PaidDate { get; set; }
    public string? MovementNo { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RecurringTemplateCreateRequest))]
[JsonSerializable(typeof(RecurringOccurrenceRequest))]
[JsonSerializable(typeof(RecurringTemplateResponse))]
[JsonSerializable(typeof(RecurringTemplateListResponse))]
[JsonSerializable(typeof(RecurringOccurrenceResponse))]
[JsonSerializable(typeof(FixedAssetCreateRequest))]
[JsonSerializable(typeof(DepreciationPostRequest))]
[JsonSerializable(typeof(DepreciationRowResponse))]
[JsonSerializable(typeof(DepreciationPostResponse))]
[JsonSerializable(typeof(FixedAssetResponse))]
[JsonSerializable(typeof(FixedAssetListResponse))]
[JsonSerializable(typeof(LoanCreateRequest))]
[JsonSerializable(typeof(LoanPaymentRequest))]
[JsonSerializable(typeof(LoanInstallmentResponse))]
[JsonSerializable(typeof(LoanResponse))]
[JsonSerializable(typeof(LoanListResponse))]
[JsonSerializable(typeof(LoanPaymentResponse))]
[JsonSerializable(typeof(RecurringTemplateRecord))]
[JsonSerializable(typeof(List<RecurringTemplateRecord>))]
[JsonSerializable(typeof(FixedAssetRecord))]
[JsonSerializable(typeof(List<FixedAssetRecord>))]
[JsonSerializable(typeof(DepreciationRecord))]
[JsonSerializable(typeof(List<DepreciationRecord>))]
[JsonSerializable(typeof(LoanRecord))]
[JsonSerializable(typeof(List<LoanRecord>))]
[JsonSerializable(typeof(LoanInstallmentRecord))]
[JsonSerializable(typeof(RecurringOccurrenceRecord))]
[JsonSerializable(typeof(List<RecurringOccurrenceRecord>))]
[JsonSerializable(typeof(List<LoanInstallmentRecord>))]
public partial class FinanceJsonContext : JsonSerializerContext
{
}
