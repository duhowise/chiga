using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class CorporateTaxFilingRequest
{
    public string? Year { get; set; }
    public int? TaxRateBps { get; set; }
    public string? Note { get; set; }
}

public sealed record PayrollTaxReturnResponse(
    string PeriodKey,
    string PeriodStart,
    string PeriodEnd,
    long GrossMinor,
    long TaxWithheldMinor,
    long DeductionMinor,
    long EmployerCostMinor,
    int RunCount,
    bool Filed,
    string? FilingNo,
    string? FiledBy,
    string? FiledAt);

public sealed record CorporateTaxReturnResponse(
    string Year,
    string PeriodStart,
    string PeriodEnd,
    long RevenueMinor,
    long ExpensesMinor,
    long TaxableProfitMinor,
    int TaxRateBps,
    long TaxMinor,
    string RateLabel,
    bool Filed,
    string? FilingNo,
    string? FiledBy,
    string? FiledAt,
    string? Note);

public sealed record PayrollTaxFilingResponse(
    string FilingNo,
    string PeriodKey,
    long GrossMinor,
    long TaxWithheldMinor,
    string FiledBy,
    string FiledAt);

public sealed record CorporateTaxFilingResponse(
    string FilingNo,
    string Year,
    long RevenueMinor,
    long ExpensesMinor,
    long TaxableProfitMinor,
    int TaxRateBps,
    long TaxMinor,
    string FiledBy,
    string FiledAt,
    string? Note);

public sealed record TaxBreadthFilingListResponse(
    List<PayrollTaxFilingResponse> PayeFilings,
    List<CorporateTaxFilingResponse> CorporateFilings);

public sealed class PayrollTaxFilingRecord
{
    public string FilingNo { get; set; } = string.Empty;
    public string PeriodKey { get; set; } = string.Empty;
    public long GrossMinor { get; set; }
    public long TaxWithheldMinor { get; set; }
    public long DeductionMinor { get; set; }
    public long EmployerCostMinor { get; set; }
    public int RunCount { get; set; }
    public string FiledBy { get; set; } = string.Empty;
    public string FiledAt { get; set; } = string.Empty;
}

public sealed class CorporateTaxFilingRecord
{
    public string FilingNo { get; set; } = string.Empty;
    public string Year { get; set; } = string.Empty;
    public long RevenueMinor { get; set; }
    public long ExpensesMinor { get; set; }
    public long TaxableProfitMinor { get; set; }
    public int TaxRateBps { get; set; }
    public long TaxMinor { get; set; }
    public string? Note { get; set; }
    public string FiledBy { get; set; } = string.Empty;
    public string FiledAt { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CorporateTaxFilingRequest))]
[JsonSerializable(typeof(PayrollTaxReturnResponse))]
[JsonSerializable(typeof(CorporateTaxReturnResponse))]
[JsonSerializable(typeof(PayrollTaxFilingResponse))]
[JsonSerializable(typeof(CorporateTaxFilingResponse))]
[JsonSerializable(typeof(TaxBreadthFilingListResponse))]
[JsonSerializable(typeof(PayrollTaxFilingRecord))]
[JsonSerializable(typeof(List<PayrollTaxFilingRecord>))]
[JsonSerializable(typeof(CorporateTaxFilingRecord))]
[JsonSerializable(typeof(List<CorporateTaxFilingRecord>))]
public partial class TaxBreadthJsonContext : JsonSerializerContext
{
}
