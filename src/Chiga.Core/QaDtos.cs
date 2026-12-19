namespace Chiga.Core;

// QC specs ---------------------------------------------------------------

public sealed class QcSpecTestRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Method { get; set; }
    public string? Limit { get; set; }
    public string? Block { get; set; }
    public int? IncubationHours { get; set; }
}

public sealed class QcSpecCreateRequest
{
    public string? ProductSku { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public List<QcSpecTestRequest>? Tests { get; set; }
}

public sealed class QcSpecCorrectionRequest
{
    public List<QcSpecTestRequest>? Tests { get; set; }
    public string? Note { get; set; }
}

public sealed record QcSpecTestResponse(
    int Sequence,
    string Code,
    string Name,
    string Method,
    string Limit,
    string Block,
    int? IncubationHours);

public sealed record QcSpecResponse(
    long Id,
    string ProductSku,
    string ProductName,
    string Code,
    string Name,
    List<QcSpecTestResponse> Tests,
    string? CorrectionNote,
    string? CorrectedAt,
    string CreatedBy,
    string CreatedAt);

public sealed record QcSpecListResponse(List<QcSpecResponse> Items, int Total);

// QA release / hold / reject decisions -----------------------------------

public sealed class QaCheckRequest
{
    public string? Code { get; set; }
    public string? Block { get; set; }
    public string? Outcome { get; set; }
    public string? Result { get; set; }
}

public sealed class QaDecisionRequest
{
    public string? SampleRef { get; set; }
    public string? SampleTakenAt { get; set; }
    public string? QcSpecCode { get; set; }
    public string? ReasonCode { get; set; }
    public string? Note { get; set; }
    public List<QaCheckRequest>? Checks { get; set; }
}

public sealed record QaCheckResponse(
    int Sequence,
    string Code,
    string Name,
    string Method,
    string Limit,
    string Block,
    string Outcome,
    string? Result,
    string? DueAt);

public sealed record QaDecisionResponse(
    long Id,
    string RunNo,
    string Result,
    string Status,
    string SampleRef,
    string SampleTakenAt,
    string QcSpecCode,
    string QcSpecName,
    string? ReasonCode,
    string? ReasonLabel,
    string? Note,
    string ExpiryDate,
    string? MicroDueAt,
    bool MicroPending,
    string DecidedAt,
    string DecidedBy,
    List<QaCheckResponse> Checks);

public sealed record QaReasonResponse(string Code, string Label);

public sealed record QaReasonListResponse(List<QaReasonResponse> Items, int Total);
