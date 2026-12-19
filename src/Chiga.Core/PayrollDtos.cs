using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class PayrollEmployeeCreateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? PayBasis { get; set; }
    public long? RateMinor { get; set; }
    public bool? Active { get; set; }
}

public sealed class PayrollAdvanceRequest
{
    public string? EmployeeCode { get; set; }
    public string? BusinessDate { get; set; }
    public long? AmountMinor { get; set; }
    public string? PayAccountCode { get; set; }
    public string? Evidence { get; set; }
}

public sealed class PayrollDeductionRequest
{
    public string? Code { get; set; }
    public string? Label { get; set; }
    public long? AmountMinor { get; set; }
}

public sealed class PayrollRunLineRequest
{
    public string? EmployeeCode { get; set; }
    public int? DaysWorked { get; set; }
    public long? GrossMinor { get; set; }
    public long? AdvanceRepaymentMinor { get; set; }
    public List<PayrollDeductionRequest>? Deductions { get; set; }
    public List<PayrollDeductionRequest>? EmployerContributions { get; set; }
}

public sealed class PayrollRunPostRequest
{
    public string? RunNo { get; set; }
    public string? PeriodKey { get; set; }
    public string? BusinessDate { get; set; }
    public string? PayAccountCode { get; set; }
    public string? Note { get; set; }
    public List<PayrollRunLineRequest>? Lines { get; set; }
}

public sealed record PayrollEmployeeResponse(
    string Code,
    string Name,
    string PayBasis,
    long RateMinor,
    bool Active,
    long AdvanceBalanceMinor,
    string CreatedBy,
    string CreatedAt);

public sealed record PayrollAdvanceResponse(
    string AdvanceNo,
    string EmployeeCode,
    string EmployeeName,
    string BusinessDate,
    long AmountMinor,
    long OutstandingMinor,
    string PayAccountCode,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record PayrollDeductionResponse(
    string Code,
    string Label,
    long AmountMinor);

public sealed record PayrollRunLineResponse(
    string EmployeeCode,
    string EmployeeName,
    string PayBasis,
    int DaysWorked,
    long GrossMinor,
    List<PayrollDeductionResponse> Deductions,
    long DeductionTotalMinor,
    long AdvanceRepaymentMinor,
    long NetMinor,
    List<PayrollDeductionResponse> EmployerContributions,
    long EmployerCostMinor);

public sealed record PayrollRunResponse(
    string RunNo,
    string PeriodKey,
    string BusinessDate,
    string PayAccountCode,
    string Status,
    long GrossMinor,
    long DeductionMinor,
    long AdvanceRepaymentMinor,
    long NetMinor,
    long EmployerCostMinor,
    long TaxWithheldMinor,
    List<PayrollRunLineResponse> Lines,
    string Note,
    string PostedBy,
    string PostedAt);

public sealed record PayrollEmployeeListResponse(
    List<PayrollEmployeeResponse> Items,
    int Count);

public sealed record PayrollAdvanceListResponse(
    List<PayrollAdvanceResponse> Items,
    int Count,
    long OutstandingMinor);

public sealed record PayrollRunListResponse(
    List<PayrollRunResponse> Items,
    int Count,
    long GrossMinor,
    long NetMinor);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PayrollEmployeeCreateRequest))]
[JsonSerializable(typeof(PayrollAdvanceRequest))]
[JsonSerializable(typeof(PayrollDeductionRequest))]
[JsonSerializable(typeof(PayrollRunLineRequest))]
[JsonSerializable(typeof(PayrollRunPostRequest))]
[JsonSerializable(typeof(PayrollEmployeeResponse))]
[JsonSerializable(typeof(PayrollAdvanceResponse))]
[JsonSerializable(typeof(PayrollRunResponse))]
[JsonSerializable(typeof(PayrollEmployeeListResponse))]
[JsonSerializable(typeof(PayrollAdvanceListResponse))]
[JsonSerializable(typeof(PayrollRunListResponse))]
[JsonSerializable(typeof(List<PayrollEmployeeResponse>))]
[JsonSerializable(typeof(List<PayrollAdvanceResponse>))]
[JsonSerializable(typeof(List<PayrollRunResponse>))]
[JsonSerializable(typeof(List<PayrollDeductionResponse>))]
public partial class PayrollJsonContext : JsonSerializerContext;
