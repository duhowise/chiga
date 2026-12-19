using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class TaxFilingRequest
{
    public string? Period { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Note { get; set; }
}

public sealed record TaxPartAmountResponse(
    int Seq,
    string Name,
    string PostingKey,
    decimal Percent,
    string PercentLabel,
    string AmountType,
    long BaseMinor,
    long Quantity,
    long TaxMinor);

public sealed record TaxReturnLineResponse(
    int Seq,
    string Line,
    string ProductLine,
    string RateCode,
    string Designation,
    long ValueMinor,
    long TaxableBaseMinor,
    long Quantity,
    List<TaxPartAmountResponse> Parts,
    long TotalTaxMinor);

public sealed record TaxReturnInputResponse(
    long ChargedMinor,
    long ClaimableMinor,
    long NotClaimableMinor,
    int BillCount,
    string CheckLabel,
    bool Holds);

public sealed record TaxRegimePartResponse(
    int Seq,
    string Name,
    string PostingKey,
    decimal Percent,
    string PercentLabel,
    string AmountType);

public sealed record TaxRegimeResponse(
    string Label,
    List<TaxRegimePartResponse> Parts,
    decimal SumPercent,
    string SumLabel,
    string RateInForceCode,
    string RateInForceLabel,
    string RateInForceDesignation);

public sealed record TaxReturnPositionResponse(
    long OutputTaxMinor,
    long ClaimableInputMinor,
    long NetPayableMinor,
    long WithholdingMinor,
    string FiledLabel);

public sealed record TaxReturnCheckResponse(string Label, string Value, bool Holds);

public sealed record TaxReturnResponse(
    string Period,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string Basis,
    string Currency,
    string Status,
    string StatusLabel,
    string StatusLine,
    string Subtitle,
    List<TaxReturnLineResponse> Lines,
    int LineCount,
    long ValueMinor,
    long TaxableBaseMinor,
    long OutputTaxMinor,
    TaxReturnInputResponse Input,
    TaxRegimeResponse Regime,
    TaxReturnPositionResponse Position,
    List<TaxReturnCheckResponse> Checks,
    bool Filed,
    TaxFilingResponse? Filing);

public sealed record TaxRegisterFamilyResponse(
    string Family,
    string Range,
    string Designation,
    int Count,
    int Bags,
    long ValueMinor,
    long TaxableBaseMinor,
    List<TaxPartAmountResponse> Parts,
    long TotalTaxMinor);

public sealed record TaxRegisterResponse(
    string Period,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string Basis,
    string StatusLabel,
    string Currency,
    List<TaxRegisterFamilyResponse> Families,
    int FamilyCount,
    int DocumentCount,
    int Bags,
    long ValueMinor,
    long TaxableBaseMinor,
    List<TaxPartAmountResponse> PartTotals,
    long OutputTaxMinor,
    long ReturnOutputTaxMinor,
    bool TiesToReturn,
    List<TaxReturnCheckResponse> Checks,
    bool Filed);

public sealed record TaxFilingResponse(
    string FilingNo,
    string Status,
    string StatusLabel,
    string Period,
    string PeriodKey,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string Basis,
    string Currency,
    long ValueMinor,
    long TaxableBaseMinor,
    long OutputTaxMinor,
    long InputTaxMinor,
    long ClaimableInputMinor,
    long NotClaimableInputMinor,
    long WithholdingMinor,
    long NetPayableMinor,
    int LineCount,
    string? Note,
    string FiledBy,
    string FiledAt);

public sealed record TaxFilingListResponse(List<TaxFilingResponse> Items, int Count);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TaxFilingRequest))]
[JsonSerializable(typeof(TaxPartAmountResponse))]
[JsonSerializable(typeof(TaxReturnLineResponse))]
[JsonSerializable(typeof(TaxReturnInputResponse))]
[JsonSerializable(typeof(TaxRegimePartResponse))]
[JsonSerializable(typeof(TaxRegimeResponse))]
[JsonSerializable(typeof(TaxReturnPositionResponse))]
[JsonSerializable(typeof(TaxReturnCheckResponse))]
[JsonSerializable(typeof(TaxReturnResponse))]
[JsonSerializable(typeof(TaxRegisterFamilyResponse))]
[JsonSerializable(typeof(TaxRegisterResponse))]
[JsonSerializable(typeof(TaxFilingResponse))]
[JsonSerializable(typeof(TaxFilingListResponse))]
public partial class TaxReturnJsonContext : JsonSerializerContext
{
}
