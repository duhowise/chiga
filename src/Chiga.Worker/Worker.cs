using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chiga.Core;
using SharpFlare;
using SharpFlare.Bindings;

namespace Chiga.Worker;

public sealed record WorkerHealth(string Status, string Service);

public sealed record TenantEventRequest(string Kind, string Payload);

public sealed record CronHeartbeat(string Cron, string ScheduledAt, string RanAt);

public sealed class PlatformSignInRequest
{
    public string? Login { get; set; }
    public string? Password { get; set; }
}

public sealed record PlatformSessionResponse(
    string Login,
    string Name,
    string CsrfToken,
    string ExpiresAt);

public sealed record PlatformSessionRecord(
    string Login,
    string Name,
    string CsrfToken,
    string ExpiresAt);

public sealed record PlatformTenantRow(
    string Tenant,
    string Name,
    string Plan,
    bool Suspended,
    string? SuspendedReason,
    string? SuspendedAt,
    string? SuspendedBy,
    string UpdatedAt);

public sealed record PlatformTenantListResponse(
    int Count,
    List<PlatformTenantRow> Tenants);

public sealed class ClientErrorRequest
{
    public string? Tenant { get; set; }
    public string? Surface { get; set; }
    public string? Kind { get; set; }
}

public sealed record ResendMailRequest(
    string From,
    List<string> To,
    string Subject,
    string Text);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WorkerHealth))]
[JsonSerializable(typeof(TenantEventRequest))]
[JsonSerializable(typeof(CronHeartbeat))]
[JsonSerializable(typeof(PlatformSignInRequest))]
[JsonSerializable(typeof(PlatformSessionResponse))]
[JsonSerializable(typeof(PlatformSessionRecord))]
[JsonSerializable(typeof(PlatformTenantRow))]
[JsonSerializable(typeof(PlatformTenantListResponse))]
[JsonSerializable(typeof(ClientErrorRequest))]
[JsonSerializable(typeof(ResendMailRequest))]
[JsonSerializable(typeof(MailSettingsRequest))]
[JsonSerializable(typeof(MailSettingsRecord))]
[JsonSerializable(typeof(MailSettingsResponse))]
[JsonSerializable(typeof(MailTestRequest))]
[JsonSerializable(typeof(MailTestResponse))]
[JsonSerializable(typeof(ApiError))]
internal partial class WorkerJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private const string TenantBinding = "TENANTS";
    private const string BackupBinding = "BACKUPS";
    private const string EventQueue = "EVENTS";
    private const string AssetBinding = "ASSETS";
    private const string PassportBinding = "PASSPORTS";
    private const string OpsBinding = "OPS";
    private const string OpsTenantPrefix = "ops:tenant:";
    private const string OpsVerificationPrefix = "ops:verification:";
    private const string OpsReminderKind = "ops.reminder.sweep";
    private const string TelemetryKind = "production.telemetry";
    private const string PlatformCookieName = "__Host-chiga_platform_session";
    private const string PlatformSessionPrefix = "platform:session:";
    private const string PlatformLoginVar = "PLATFORM_OPERATOR_LOGIN";
    private const string PlatformPasswordVar = "PLATFORM_OPERATOR_PASSWORD";
    private const string PlatformNameVar = "PLATFORM_OPERATOR_NAME";
    private const string CsrfHeaderName = "x-csrf-token";
    private const string RequestIdHeader = "x-request-id";
    private const int ClientErrorRateLimit = 60;

    // The request id is minted once per fetch so an error counter row, the
    // response header and the Workers log line can carry the same reference.
    private static readonly AsyncLocal<string?> RequestIdSlot = new();

    private static readonly CfRouter Router = new CfRouter()
        .Get("/health", _ => CfResponse.Json(
            new WorkerHealth("ok", "chiga-worker"),
            WorkerJsonContext.Default.WorkerHealth))
        .Get("/api/v1/tenants/:tenant/health", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/backup", ctx => GuardedOpsAsync(ctx, () => ForwardToTenantAsync(ctx), requireCsrf: true))
        .Get("/api/v1/tenants/:tenant/backup/export", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/retention/purge", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/restore", ctx => GuardedOpsAsync(ctx, () => ForwardToTenantAsync(ctx), requireCsrf: true))
        .Get("/api/v1/tenants/:tenant/opening", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/opening/customer-debt", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/opening/supplier-balance", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/opening/cash", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/opening/finished-goods", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/opening/lock", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payroll", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payroll/employees", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payroll/employees", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payroll/advances", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payroll/advances", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payroll/runs", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payroll/runs", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payroll/runs/:runNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/replenishment", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/replenishment/settings", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/replenishment/settings", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/replenishment/orders", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/replenishment/orders", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/replenishment/orders/:poNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/replenishment/orders/:poNo/send", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/replenishment/orders/:poNo/receive", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/statement-imports", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/statement-imports", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/statement-imports/:batchNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/statement-imports/:batchNo/lines/:lineNo/accept", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/statement-imports/:batchNo/lines/:lineNo/reject", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/returnables", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/returnables/deposits", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/returnables/returns", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/consignments", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/consignments/aging", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/consignments", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/consignments/:consignmentNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/consignments/:consignmentNo/settle", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/consignments/:consignmentNo/return", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/recurring", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/recurring", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/recurring/:templateNo/post", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/fixed-assets", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/fixed-assets", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/fixed-assets/depreciation", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/loans", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/loans", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/loans/:loanNo/payments", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax-breadth/paye", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/tax-breadth/paye", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax-breadth/corporate", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/tax-breadth/corporate", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax-breadth/filings", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/pricing/guardrails", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/pricing/guardrails", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/pricing/overrides", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/pricing/overrides", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/pricing/overrides/:overrideNo/decide", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/meta/:key", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/meta/:key", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/events", ctx => EnqueueTenantEventAsync(ctx))
        .Get("/api/v1/tenants/:tenant/events", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/connect", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/telemetry/connect", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/telemetry", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/telemetry/events", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/branding", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/public/onboarding", ctx => CreateShopAsync(ctx))
        .Post("/api/v1/public/client-errors", ctx => ServeClientErrorAsync(ctx))
        .Get("/api/v1/public/mail-sink", ctx => ServeMailSinkAsync(ctx))
        .Get("/api/v1/public/tenants/:tenant/batches/:batchCode/passport",
            ctx => ServePassportAsync(ctx, html: false))
        .Get("/passport/:tenant/:batchCode", ctx => ServePassportAsync(ctx, html: true))
        .Post("/api/v1/ops/sessions", ctx => PlatformSignInAsync(ctx))
        .Get("/api/v1/ops/session", ctx => PlatformSessionAsync(ctx))
        .Post("/api/v1/ops/sign-out", ctx => PlatformSignOutAsync(ctx))
        .Get("/api/v1/ops/health", ctx => GuardedOpsAsync(ctx, () => ServeOpsHealthAsync(ctx)))
        .Get("/api/v1/ops/alerts", ctx => GuardedOpsAsync(ctx, () => ServeOpsAlertsAsync(ctx)))
        .Get("/api/v1/ops/errors", ctx => GuardedOpsAsync(ctx, () => ServeOpsErrorsAsync(ctx)))
        .Get("/api/v1/ops/telemetry", ctx => GuardedOpsAsync(ctx, () => ServeOpsTelemetryAsync(ctx)))
        .Get("/api/v1/ops/backup", ctx => GuardedOpsAsync(ctx, () => ServeOpsBackupAsync(ctx)))
        .Get("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => ServeOpsMailAsync(ctx)))
        .Put("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => SaveOpsMailAsync(ctx), requireCsrf: true))
        .Delete("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => ClearOpsMailAsync(ctx), requireCsrf: true))
        .Post("/api/v1/ops/mail/test", ctx => GuardedOpsAsync(ctx, () => ServeOpsMailTestAsync(ctx), requireCsrf: true))
        .Get("/api/v1/ops/tenants", ctx => GuardedOpsAsync(ctx, () => PlatformTenantListAsync(ctx)))
        .Get("/api/v1/ops/tenants/:tenant", ctx => GuardedOpsAsync(ctx, () => PlatformTenantGetAsync(ctx)))
        .Get("/api/v1/ops/tenants/:tenant/verification", ctx => GuardedOpsAsync(ctx, () => ServeOpsVerificationAsync(ctx)))
        .Post("/api/v1/ops/tenants/:tenant/suspend", ctx => GuardedOpsAsync(ctx, () => PlatformTenantUpdateAsync(ctx, "suspend"), requireCsrf: true))
        .Post("/api/v1/ops/tenants/:tenant/resume", ctx => GuardedOpsAsync(ctx, () => PlatformTenantUpdateAsync(ctx, "resume"), requireCsrf: true))
        .Put("/api/v1/ops/tenants/:tenant", ctx => GuardedOpsAsync(ctx, () => PlatformTenantUpdateAsync(ctx, "edit"), requireCsrf: true))
        .Post("/api/v1/ops/backup/:tenant/import", ctx => GuardedOpsAsync(ctx, () => ImportTenantAsync(ctx), requireCsrf: true))
        .Get("/api/v1/tenants/:tenant/ops/alerts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/settings", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/settings/:key", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/configuration/settings/:key", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/retention", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/retention", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/product-lines", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/product-lines", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/product-lines/:code", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/configuration/product-lines/:code", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/products", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/products", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/products/:sku", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/configuration/products/:sku", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/price-lists", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/price-lists", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/tax-rates", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/tax-rates", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/tax-rates/:id", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/tax-rates/:id/close", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/credit-terms", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/credit-terms", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/configuration/rate-cards", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/configuration/rate-cards", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/customers", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/customers", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/customers/:code", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/vehicles", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/vehicles", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/vehicles/:plate", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/riders", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/riders", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/riders/:code", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/dispatch/riders/:code", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/dispatch/riders/:code/account", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/riders/:code/active", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/routes", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/routes", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/routes/:name/versions", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/routes/:name", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/load-outs", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/load-outs", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/load-outs/:tripNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/load-outs/:tripNo/confirm", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/daily", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/delivery-list/:batchCode", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/rider/today", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/rider/sync", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/rider/devices", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/rider/devices/:deviceId/wiped", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/rider/stops/:stopId", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/devices", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/dispatch/devices/:deviceId/revoke", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/fixture/load", ctx => FixtureOnlyAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/day-close", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/day-close/:date", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/day-close/:date/proof", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/day-close/:date/close", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/day-close/:date/reopen", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/day-close/:date/signatures", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/day-close/:date/signatures/prepare", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/day-close/:date/signatures/approve", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/day/:date", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/periods", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/period", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/period/close", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/period/reopen", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/signatures", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/signatures/prepare", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/close/signatures/approve", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/period-close", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/reporting/period-close/close", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/reporting/period-close/reopen", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/audit", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/audit/trail", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/audit/export", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/dispatch/summary", ctx => FixtureOnlyAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/film-norm", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/batches", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/batches/:batchCode", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/batches/:batchCode/allocations", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/batches/:batchCode/recalls", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/recalls/:recallNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/recalls/:recallNo/close", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/recalls/:recallNo/credit", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/recalls/:recallNo/notices", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/recalls/:recallNo/notices", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/position", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/materials", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/goods-received", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/stock/goods-received", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/goods-received/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/material-issues", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/material-issues/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/counts", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/stock/counts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/counts/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/stock/transfers", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/stock/transfers", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/suppliers", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payables/suppliers", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/bills", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payables/bills", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/bills/outstanding", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/bills/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/register", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/payouts", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payables/payouts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payables/payouts/:voucherNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax/return", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax/register", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax/filings", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/tax/filings", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/tax/filings/:filingNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/tax/return/file", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/utilities", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/utilities/schedules", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/utilities/schedules", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/utilities/accruals", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/utilities/accruals", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/qa-reasons", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/qc-specs", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/qc-specs", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/qc-specs/:id", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/qc-specs/:id/corrections", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/runs", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/runs/:runNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/release", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/runs/:runNo/release", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/hold", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/reject", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/issues", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/cost-lines", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/cost-lines/from-issues", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/production/reject-reasons", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/production/reject-reasons/:code", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/treated", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/filled", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/sealed", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/packed", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/production/runs/:runNo/submit", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/settlement/trips", ctx => FixtureOnlyAsync(ctx))
        .Get("/api/v1/tenants/:tenant/settlement/trips/:tripNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/settlement/trips/:tripNo/post", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/sales/documents", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/sales/documents", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/sales/documents/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/credit-notes/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/credit-notes", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/payments/:paymentNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/payments", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/receivables/debtors", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/receivables/customers/:code/statement", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/receivables/write-offs", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/receivables/write-offs", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/receivables/write-offs/:docNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/cashbook", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/accounts", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/accounts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/accounts/:code", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/movements", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/movements", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/movements/:movementNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/transfers", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/transfers", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/transfers/:transferNo", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/reconciliations", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/reconciliations", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/reconciliations/open", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/money/reconciliations/:reconciliationNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/reconciliations/:reconciliationNo/lock", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/money/reconciliations/:reconciliationNo/accept", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/approvals", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/approvals/decisions/:decisionNo", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/approvals/credit/:requestNo/decision", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/approvals/variance/:tripNo/resolve", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/owner/money-view", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/close/overview", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/overview", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/overview", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/customer-statement", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/customer-statement/:customer", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/customer-statement", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/customer-statement/:customer", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/day-close-pack", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/day-close-pack/:date", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/day-close-pack", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/day-close-pack/:date", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/trial-balance", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/trial-balance", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/documents/:kind", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/reports/documents/:kind", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/cost-trend", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/route-margin", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reports/open-variances", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/ledger", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/ledger/accounts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/ledger/accounts/:code", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/ledger", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/ledger/accounts", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/ledger/accounts/:code", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/trial-balance", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/trial-balance", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/statements", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/reporting/statements", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/bootstrap", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/sessions", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/access/session", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/sign-out", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/access/catalog", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/access/roles", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/roles", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/access/roles/:role/grants/:permission", ctx => ForwardToTenantAsync(ctx))
        .Delete("/api/v1/tenants/:tenant/access/roles/:role/grants/:permission", ctx => ForwardToTenantAsync(ctx))
        .Put("/api/v1/tenants/:tenant/access/roles/:role/members/:user", ctx => ForwardToTenantAsync(ctx))
        .Delete("/api/v1/tenants/:tenant/access/roles/:role/members/:user", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/access/users", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/users", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/users/:user/revoke", ctx => ForwardToTenantAsync(ctx))
        .Get("/api/v1/tenants/:tenant/access/email", ctx => ServeAccessEmailAsync(ctx, "get"))
        .Post("/api/v1/tenants/:tenant/access/email", ctx => ServeAccessEmailAsync(ctx, "request"))
        .Post("/api/v1/tenants/:tenant/access/email/verify", ctx => ServeAccessEmailAsync(ctx, "verify"))
        .Post("/api/v1/tenants/:tenant/access/password/forgot", ctx => ServeAccessPasswordForgotAsync(ctx))
        .Post("/api/v1/tenants/:tenant/access/password/reset", ctx => ForwardToTenantAsync(ctx));

    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var requestId = request.Headers.Get(RequestIdHeader);
        if (string.IsNullOrWhiteSpace(requestId))
        {
            requestId = NewRequestId();
        }
        RequestIdSlot.Value = requestId;
        try
        {
            CfResponse response;
            if (IsShellRequest(request))
            {
                response = await ServeShellAsync(request, env);
            }
            else
            {
                response = await Router.RunAsync(request, env, ctx);
            }

            return WithOriginHeaders(response, request, requestId);
        }
        finally
        {
            RequestIdSlot.Value = null;
        }
    }

    private static string NewRequestId()
        => $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():x}{Random.Shared.Next(0x100000, 0x7fffffff):x}";

    private static bool IsShellRequest(CfRequest request)
    {
        var method = request.Method;
        var isRead = string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase);
        return isRead && !ShellPolicy.IsBypassPath(request.Path);
    }

    private static async Task<CfResponse> ServeShellAsync(CfRequest request, CfEnv env)
    {
        var path = request.Path;
        var method = string.Equals(request.Method, "HEAD", StringComparison.OrdinalIgnoreCase)
            ? "HEAD"
            : "GET";
        using var assets = env.GetAssets(AssetBinding);

        if (ShellPolicy.ServesShellDocument(path)
            || string.Equals(path, ShellPolicy.ShellDocumentPath, StringComparison.OrdinalIgnoreCase))
        {
            // Asset hosting canonicalizes /index.html to / with a redirect;
            // fetch / so the shell document is a direct 200 and can be cached
            // for an offline navigation without a redirected response.
            using var indexRequest = CfRequest.Create(
                "https://assets.local/",
                method,
                new CfHeaders(),
                null,
                null,
                null);
            var index = await assets.FetchAsync(indexRequest);
            if (!index.Ok)
            {
                index.Dispose();
                return CfResponse.Error("Shell · unavailable", 503);
            }
            return index;
        }

        if (!ShellPolicy.IsStaticAssetPath(path))
        {
            return CfResponse.NotFound();
        }

        var response = await assets.FetchAsync(request);
        if (response.Status == 404)
        {
            response.Dispose();
            return CfResponse.NotFound();
        }

        return response;
    }

    private static CfResponse WithOriginHeaders(CfResponse response, CfRequest request, string requestId)
    {
        // A WebSocket upgrade response has its own protocol headers.
        if (response.Status == 101)
        {
            return response;
        }

        // Responses returned by a Durable Object stub or the Static Assets
        // binding carry immutable Fetch headers; copy them into a mutable
        // collection so the origin policy can be added without touching the
        // original and without dropping Set-Cookie.
        var path = request.Path;
        var immutable = ShellPolicy.CacheControlFor(path)
            .Contains("immutable", StringComparison.OrdinalIgnoreCase);
        var headers = new CfHeaders();
        foreach (var pair in response.Headers.GetAll())
        {
            if (string.Equals(pair.Key, "set-cookie", StringComparison.OrdinalIgnoreCase)
                || IsHopByHopHeader(pair.Key))
            {
                continue;
            }
            if (!immutable && (string.Equals(pair.Key, "etag", StringComparison.OrdinalIgnoreCase)
                || string.Equals(pair.Key, "last-modified", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            headers.Set(pair.Key, pair.Value);
        }
        foreach (var cookie in response.Headers.GetSetCookie())
        {
            headers.Append("set-cookie", cookie);
        }
        if (ShellPolicy.ServesShellDocument(path)
            || string.Equals(path, ShellPolicy.ShellDocumentPath, StringComparison.OrdinalIgnoreCase))
        {
            headers.Set("content-type", "text/html; charset=utf-8");
        }
        else if (string.Equals(path, "/manifest.webmanifest", StringComparison.OrdinalIgnoreCase))
        {
            headers.Set("content-type", "application/manifest+json; charset=utf-8");
        }
        else if (string.Equals(path, "/sw.js", StringComparison.OrdinalIgnoreCase))
        {
            headers.Set("content-type", "text/javascript; charset=utf-8");
        }

        var isHttps = request.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        foreach (var header in ShellPolicy.SecurityHeaders(isHttps))
        {
            headers.Set(header.Key, header.Value);
        }
        headers.Set(RequestIdHeader, requestId);
        headers.Set("Cache-Control", ShellPolicy.CacheControlFor(path));

        var stream = response.BodyStream;
        if (stream is null)
        {
            return CfResponse.Empty(response.Status, headers);
        }

        return CfResponse.Stream(
            stream,
            response.Status,
            headers.Get("content-type") ?? "application/octet-stream",
            headers);
    }

    private static bool IsHopByHopHeader(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower is "connection" or "keep-alive" or "proxy-authenticate"
            or "proxy-authorization" or "te" or "trailer" or "transfer-encoding"
            or "upgrade";
    }

    private static async Task<CfResponse> ForwardToTenantAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant");
        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
        var response = await stub.FetchAsync(ctx.Request);
        // Refusals and failures are counted per tenant, by route class and
        // status only — never the body, the person or an amount (CHIGA-D-130).
        // 401/403 are the normal signed-out and not-permitted flows.
        if (response.Status >= 400
            && response.Status != 401
            && response.Status != 403)
        {
            try
            {
                var payload = JsonSerializer.Serialize(
                    new OpsErrorRecordRequest
                    {
                        Route = ErrorRoute(ctx.Request.Path, tenant),
                        Status = response.Status,
                        Ref = RequestIdSlot.Value ?? string.Empty,
                    },
                    OpsJsonContext.Default.OpsErrorRecordRequest);
                var headers = new CfHeaders();
                headers.Set("content-type", "application/json");
                using var errorRequest = CfRequest.Create(
                    "https://tenant.internal/internal/ops/errors",
                    "POST",
                    headers,
                    payload,
                    null,
                    null);
                using var errorResponse = await stub.FetchAsync(errorRequest);
            }
            catch
            {
                // Counting a failure must never turn into a second failure.
            }
        }
        return response;
    }

    private static string ErrorRoute(string path, string tenant)
    {
        var prefix = "/api/v1/tenants/" + tenant + "/";
        var rest = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? path[prefix.Length..]
            : path.TrimStart('/');
        var slash = rest.IndexOf('/');
        var segment = slash < 0 ? rest : rest[..slash];
        return OpsErrorStore.NormalizeRoute(segment);
    }

    /// <summary>
    /// The demo fixture routes (load, dispatch summary, settlement trips) write
    /// or read fixture rows. They are available only when the deployment sets
    /// CHIGA_FIXTURE_LOAD=true (local dev/test); production leaves it unset.
    /// </summary>
    private static async Task<CfResponse> FixtureOnlyAsync(CfRouteContext ctx)
    {
        var flag = ctx.Env.TryGetVar("CHIGA_FIXTURE_LOAD");
        if (!string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase))
        {
            return CfResponse.Json(
                new ApiError("Fixture · not available"),
                WorkerJsonContext.Default.ApiError,
                404);
        }
        return await ForwardToTenantAsync(ctx);
    }

    /// <summary>
    /// The public batch passport. KV serves the cached projection when it
    /// exists; a miss asks the tenant DO and stores the same JSON. QA release
    /// and recall raise delete the key, so a recall shows on the next read.
    /// The cached value is the passport record only — no customer, rider,
    /// price or ledger field is ever part of it.
    /// </summary>
    private static async Task<CfResponse> ServePassportAsync(CfRouteContext ctx, bool html)
    {
        var tenant = ctx.GetRequiredParam("tenant");
        var batchCode = ctx.GetRequiredParam("batchCode");
        var key = PassportCache.Key(tenant, batchCode);
        using var kv = ctx.Env.GetKv(PassportBinding);
        var raw = await kv.GetTextAsync(key, PassportCache.TtlSeconds);
        var hit = !string.IsNullOrWhiteSpace(raw);
        if (!hit)
        {
            using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
            using var internalRequest = CfRequest.Create(
                $"https://tenant.internal/api/v1/tenants/" +
                $"{Uri.EscapeDataString(tenant)}/public/passport/" +
                $"{Uri.EscapeDataString(batchCode)}",
                "GET",
                new CfHeaders(),
                null,
                null,
                null);
            using var response = await stub.FetchAsync(internalRequest);
            raw = await response.TextAsync();
            if (response.Status != 200 || string.IsNullOrWhiteSpace(raw))
            {
                return CfResponse.Json(raw ?? string.Empty, response.Status);
            }
            await kv.PutAsync(
                key,
                raw,
                new CfKvPutOptions { ExpirationTtl = PassportCache.TtlSeconds });
        }
        var headers = new CfHeaders();
        headers.Set("x-passport-cache", hit ? "hit" : "miss");
        if (!html)
        {
            return CfResponse.Json(raw!, 200, headers);
        }
        var passport = JsonSerializer.Deserialize(
            raw!,
            PassportJsonContext.Default.BatchPassportResponse);
        if (passport is null)
        {
            return CfResponse.NotFound("Passport · not found");
        }
        return CfResponse.Html(PassportPage.RenderHtml(passport), 200, headers);
    }

    // Best-effort client error beacon: the PWA and rider handset report that a
    // screen failed, the tenant is registered and the per-hour cap is not
    // exceeded. Counts only — no message, no stack, no person (CHIGA-D-131).
    private static async Task<CfResponse> ServeClientErrorAsync(CfRouteContext ctx)
    {
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        ClientErrorRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                WorkerJsonContext.Default.ClientErrorRequest);
        }
        catch (JsonException)
        {
            return CfResponse.Empty(204);
        }
        if (payload is null)
        {
            return CfResponse.Empty(204);
        }
        var tenant = (payload.Tenant ?? string.Empty).Trim().ToLowerInvariant();
        if (tenant.Length == 0 || tenant.Length > 64)
        {
            return CfResponse.Empty(204);
        }
        var surface = OpsErrorStore.NormalizeRoute(payload.Surface ?? "app");
        var kind = NormalizeClientKind(payload.Kind);
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        if (!tenants.Contains(tenant, StringComparer.OrdinalIgnoreCase))
        {
            return CfResponse.Empty(204);
        }
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            var hour = DateTimeOffset.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);
            var rateKey = $"ops:client-rate:{tenant}:{hour}";
            var current = int.TryParse(
                await kv.GetTextAsync(rateKey, null),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsed)
                ? parsed
                : 0;
            if (current >= ClientErrorRateLimit)
            {
                return CfResponse.Empty(204);
            }
            await kv.PutAsync(
                rateKey,
                (current + 1).ToString(CultureInfo.InvariantCulture),
                new CfKvPutOptions { ExpirationTtl = 7200 });
            using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
            var payloadJson = JsonSerializer.Serialize(
                new OpsErrorRecordRequest
                {
                    Route = "client:" + surface,
                    Status = 0,
                    Ref = kind,
                },
                OpsJsonContext.Default.OpsErrorRecordRequest);
            var headers = new CfHeaders();
            headers.Set("content-type", "application/json");
            using var request = CfRequest.Create(
                "https://tenant.internal/internal/ops/errors",
                "POST",
                headers,
                payloadJson,
                null,
                null);
            using var reply = await stub.FetchAsync(request);
        }
        catch
        {
            // The beacon is best-effort and answers nothing.
        }
        return CfResponse.Empty(204);
    }

    // Tenant access mail (CHIGA-D-132): the Durable Object mints the code and
    // returns it in an internal envelope; the Worker sends the message and
    // strips the envelope, so a code never reaches a client response.
    private static CfResponse AccessMailRefuse(int status, string state)
        => CfResponse.Json(new ApiError(state), WorkerJsonContext.Default.ApiError, status);

    private static async Task<(int Status, string Raw)> ForwardTenantRawAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant");
        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
        using var response = await stub.FetchAsync(ctx.Request);
        var raw = await response.TextAsync();
        return (response.Status, raw ?? string.Empty);
    }

    private static async Task<CfResponse> ServeAccessEmailAsync(CfRouteContext ctx, string action)
    {
        var mailReady = await Mailer.ReadyAsync(ctx.Env);
        if (action == "request" && !mailReady)
        {
            return AccessMailRefuse(503, "Mail · not available");
        }
        var (status, raw) = await ForwardTenantRawAsync(ctx);
        if (status != 200)
        {
            return CfResponse.Json(raw, status);
        }
        AccessEmailDelivery? delivery;
        try
        {
            delivery = JsonSerializer.Deserialize(raw, AccessJsonContext.Default.AccessEmailDelivery);
        }
        catch (JsonException)
        {
            return AccessMailRefuse(502, "Mail · not sent");
        }
        if (delivery is null)
        {
            return AccessMailRefuse(502, "Mail · not sent");
        }
        var state = delivery.State with { MailReady = mailReady };
        if (delivery.Mail is not null)
        {
            var sent = await Mailer.SendAsync(ctx.Env, delivery.Mail);
            if (!sent && action == "request")
            {
                return AccessMailRefuse(502, "Mail · not sent");
            }
        }
        return CfResponse.Json(state, AccessJsonContext.Default.AccessEmailStateResponse);
    }

    private static async Task<CfResponse> ServeAccessPasswordForgotAsync(CfRouteContext ctx)
    {
        if (!await Mailer.ReadyAsync(ctx.Env))
        {
            return AccessMailRefuse(503, "Mail · not available");
        }
        var (status, raw) = await ForwardTenantRawAsync(ctx);
        if (status != 200)
        {
            return CfResponse.Json(raw, status);
        }
        AccessPasswordForgotDelivery? delivery = null;
        try
        {
            delivery = JsonSerializer.Deserialize(raw, AccessJsonContext.Default.AccessPasswordForgotDelivery);
        }
        catch (JsonException)
        {
            // An unreadable reminder is still accepted: this route never says
            // whether a login exists.
        }
        if (delivery?.Mail is not null)
        {
            await Mailer.SendAsync(ctx.Env, delivery.Mail);
        }
        var accepted = delivery?.State ?? new AccessPasswordForgotResponse(true);
        return CfResponse.Json(accepted, AccessJsonContext.Default.AccessPasswordForgotResponse);
    }

    private static async Task<CfResponse> ServeMailSinkAsync(CfRouteContext ctx)
    {
        if (await Mailer.ModeAsync(ctx.Env) != "sink")
        {
            return CfResponse.NotFound();
        }
        var mails = await Mailer.ReadSinkAsync(ctx.Env);
        return CfResponse.Json(
            new MailSinkResponse(mails),
            AccessJsonContext.Default.MailSinkResponse);
    }

    // Platform operator access mail settings (CHIGA-D-136): the provider key is
    // write-only, so a read reports the effective mode, where the credential
    // comes from, the sender and who saved it last — never the key itself.
    private static async Task<CfResponse> ServeOpsMailAsync(CfRouteContext ctx)
    {
        var settings = await Mailer.ReadAsync(ctx.Env);
        return CfResponse.Json(settings, WorkerJsonContext.Default.MailSettingsResponse);
    }

    private static async Task<CfResponse> SaveOpsMailAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        MailSettingsRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body, WorkerJsonContext.Default.MailSettingsRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Mail · unreadable");
        }
        var from = (payload?.From ?? string.Empty).Trim();
        if (from.Length == 0)
        {
            return PlatformRefuse(422, "Mail · sender required");
        }
        if (from.Length > 200
            || from.Contains('\n')
            || from.Contains('\r')
            || !from.Contains('@'))
        {
            return PlatformRefuse(422, "Mail · sender invalid");
        }
        var suppliedKey = (payload?.ApiKey ?? string.Empty).Trim();
        if (suppliedKey.Length > 512 || suppliedKey.Contains('\n') || suppliedKey.Contains('\r'))
        {
            return PlatformRefuse(422, "Mail · key invalid");
        }
        var existing = await Mailer.LoadSettingsAsync(ctx.Env);
        var storedKey = suppliedKey.Length > 0
            ? suppliedKey
            : (existing?.ApiKey ?? string.Empty).Trim();
        if (storedKey.Length == 0
            && string.IsNullOrWhiteSpace(ctx.Env.TryGetVar(Mailer.ResendKeyVar)))
        {
            return PlatformRefuse(422, "Mail · key required");
        }
        var record = new MailSettingsRecord
        {
            From = from,
            ApiKey = storedKey,
            UpdatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            UpdatedBy = session.Login,
        };
        try
        {
            await Mailer.SaveSettingsAsync(ctx.Env, record);
        }
        catch
        {
            return PlatformRefuse(503, "Mail · not saved");
        }
        var settings = await Mailer.ReadAsync(ctx.Env);
        return CfResponse.Json(settings, WorkerJsonContext.Default.MailSettingsResponse);
    }

    private static async Task<CfResponse> ClearOpsMailAsync(CfRouteContext ctx)
    {
        try
        {
            await Mailer.ClearSettingsAsync(ctx.Env);
        }
        catch
        {
            return PlatformRefuse(503, "Mail · not cleared");
        }
        var settings = await Mailer.ReadAsync(ctx.Env);
        return CfResponse.Json(settings, WorkerJsonContext.Default.MailSettingsResponse);
    }

    private static async Task<CfResponse> ServeOpsMailTestAsync(CfRouteContext ctx)
    {
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        MailTestRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body, WorkerJsonContext.Default.MailTestRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Mail · unreadable");
        }
        var to = (payload?.To ?? string.Empty).Trim();
        if (to.Length == 0)
        {
            return PlatformRefuse(422, "Mail · recipient required");
        }
        if (to.Length > 254
            || to.Contains(' ')
            || to.Contains('\t')
            || to.Contains('\n')
            || to.Contains('\r')
            || !to.Contains('@'))
        {
            return PlatformRefuse(422, "Mail · recipient invalid");
        }
        var settings = await Mailer.ReadAsync(ctx.Env);
        if (!settings.Ready)
        {
            return PlatformRefuse(503, "Mail · not available");
        }
        var sent = await Mailer.SendAsync(
            ctx.Env,
            new AccessMailMessage(to, "Chiga · Test email", "Chiga access mail test."));
        if (!sent)
        {
            return PlatformRefuse(502, "Mail · not sent");
        }
        return CfResponse.Json(
            new MailTestResponse(to, settings.Mode, true),
            WorkerJsonContext.Default.MailTestResponse);
    }

    private static string NormalizeClientKind(string? kind)
    {
        var value = (kind ?? string.Empty).Trim().ToLowerInvariant();
        return value is "exception" or "promise" or "network" or "offline_sync" or "render"
            ? value
            : "exception";
    }

    private static async Task<CfResponse> CreateShopAsync(CfRouteContext ctx)
    {
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        OnboardingRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(
                body,
                ConfigurationJsonContext.Default.OnboardingRequest);
        }
        catch (JsonException)
        {
            return RefuseSetup(400, "Setup · unreadable");
        }

        OnboardingPlan plan;
        try
        {
            plan = SetupStore.Validate(request);
        }
        catch (ConfigurationRefusalException refused)
        {
            return RefuseSetup(refused.Status, refused.State);
        }

        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(plan.ShopCode);
        var headers = new CfHeaders();
        headers.Set("content-type", "application/json");
        using var internalRequest = CfRequest.Create(
            "https://tenant.internal/internal/onboarding",
            "POST",
            headers,
            body,
            null,
            null);
        var response = await stub.FetchAsync(internalRequest);
        if (response.Status == 201)
        {
            await RegisterTenantAsync(ctx.Env, plan.ShopCode);
        }
        return response;
    }

    private static CfResponse RefuseSetup(int status, string state)
        => CfResponse.Json(new ApiError(state), AccessJsonContext.Default.ApiError, status);

    private static async Task<CfResponse> EnqueueTenantEventAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant");
        var request = await ctx.Request.JsonAsync(WorkerJsonContext.Default.TenantEventRequest);
        if (request is null || string.IsNullOrWhiteSpace(request.Kind))
        {
            return CfResponse.BadRequest("Event · kind required");
        }

        var envelope = new TenantEventEnvelope(
            tenant,
            request.Kind,
            request.Payload ?? string.Empty,
            DateTimeOffset.UtcNow.ToString("O"));

        await ctx.Env.GetQueue(EventQueue).SendJsonAsync(
            envelope,
            TenantJsonContext.Default.TenantEventEnvelope);

        return CfResponse.Json(
            envelope,
            TenantJsonContext.Default.TenantEventEnvelope,
            202);
    }

    public override async Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var heartbeat = new CronHeartbeat(
            scheduledEvent.Cron,
            scheduledEvent.ScheduledTime.ToString("O"),
            now.ToString("O"));
        var json = JsonSerializer.Serialize(heartbeat, WorkerJsonContext.Default.CronHeartbeat);
        using var bucket = env.GetBucket(BackupBinding);
        await bucket.PutAsync(
            "ops/cron-heartbeat.json",
            json,
            new SharpFlare.Bindings.CfR2PutOptions { ContentType = "application/json" });

        // The daily reminder schedule fans one queue message per registered
        // tenant; the queue consumer runs the sweep in that tenant's own DO.
        // The cron itself writes no tenant row.
        if (!string.Equals(scheduledEvent.Cron, OpsWatchdog.ReminderSchedule, StringComparison.Ordinal))
        {
            return;
        }
        var (tenants, _) = await ListRegisteredTenantsAsync(env);
        var queue = env.GetQueue(EventQueue);
        // The drill verifies the last complete business day (yesterday, UTC):
        // the day the cron wakes up on has barely started and would flag an
        // unfinished day.
        var yesterday = now.UtcDateTime.Date
            .AddDays(-1)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var tenant in tenants)
        {
            var envelope = new TenantEventEnvelope(
                tenant,
                OpsReminderKind,
                OpsWatchdog.ReminderSchedule,
                now.ToString("O"));
            await queue.SendJsonAsync(
                envelope,
                TenantJsonContext.Default.TenantEventEnvelope);
            // The daily backup runs in the tenant's own DO from the cron
            // itself: routing it through the queue consumer leaves the
            // SharpFlare queue export pending once the DO performs its R2
            // write, which stalls every later batch on local workerd.
            try
            {
                using var stub = env.GetDurableObject(TenantBinding).GetByName(tenant);
                var backupHeaders = new CfHeaders();
                backupHeaders.Set("content-type", "application/json");
                using var backupRequest = CfRequest.Create(
                    "https://tenant.internal/internal/ops/backup",
                    "POST",
                    backupHeaders,
                    "{}",
                    null,
                    null);
                using var backupResponse = await stub.FetchAsync(backupRequest);
            }
            catch
            {
                // One tenant's backup failure must not stop the fan to the
                // remaining tenants; the backup overview shows the gap.
            }
            // The day-verification drill runs on the tenant's own books and
            // its outcome is kept for the platform Alerts and Health reads.
            // A day with no posted activity is not stored: there is nothing
            // to verify yet (CHIGA-D-129).
            try
            {
                using var stub = env.GetDurableObject(TenantBinding).GetByName(tenant);
                using var verifyRequest = CfRequest.Create(
                    "https://tenant.internal/internal/verification?date=" + yesterday,
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var verifyResponse = await stub.FetchAsync(verifyRequest);
                if (verifyResponse.Ok)
                {
                    var raw = await verifyResponse.TextAsync();
                    var result = JsonSerializer.Deserialize(
                        raw,
                        VerificationJsonContext.Default.VerificationResponse);
                    if (result is not null && result.Evaluated)
                    {
                        var snapshot = new VerificationSnapshot(
                            tenant,
                            result.BusinessDate,
                            result.Source,
                            result.Evaluated,
                            result.Holds,
                            result.Checked,
                            result.Failed,
                            result.Skipped,
                            result.Summary,
                            now.ToString("O"),
                            OpsWatchdog.FormatTime(now));
                        using var kv = env.GetKv(OpsBinding);
                        await kv.PutAsync(
                            OpsVerificationPrefix + tenant,
                            JsonSerializer.Serialize(
                                snapshot,
                                OpsJsonContext.Default.VerificationSnapshot));
                    }
                }
            }
            catch
            {
                // A failed drill is retried by the next cron; it must not
                // stop the reminder/backup fan to the remaining tenants.
            }
        }
    }

    public override async Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
    {
        foreach (var message in batch.Messages)
        {
            var body = message.BodyText;
            if (string.IsNullOrEmpty(body))
            {
                message.Retry();
                continue;
            }

            var envelope = message.DeserializeBody(TenantJsonContext.Default.TenantEventEnvelope);
            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Tenant))
            {
                message.Retry();
                continue;
            }

            try
            {
                var isReminder = string.Equals(
                    envelope.Kind,
                    OpsReminderKind,
                    StringComparison.Ordinal);
                var isTelemetry = string.Equals(
                    envelope.Kind,
                    TelemetryKind,
                    StringComparison.Ordinal);
                var target = isReminder
                    ? "https://tenant.internal/internal/ops/sweep"
                    : isTelemetry
                        ? "https://tenant.internal/internal/telemetry/events"
                        : "https://tenant.internal/internal/events";
                var payload = isReminder
                    ? JsonSerializer.Serialize(
                        new OpsSweepRequest
                        {
                            Schedule = envelope.Payload,
                            At = envelope.At,
                        },
                        OpsJsonContext.Default.OpsSweepRequest)
                    : isTelemetry
                        ? envelope.Payload
                        : body;
                var headers = new CfHeaders();
                headers.Set("content-type", "application/json");
                using var stub = env.GetDurableObject(TenantBinding).GetByName(envelope.Tenant);
                using var request = CfRequest.Create(
                    target,
                    "POST",
                    headers,
                    payload,
                    null,
                    null);
                using var response = await stub.FetchAsync(request);
                if (response.Ok)
                {
                    message.Ack();
                }
                else
                {
                    message.Retry();
                }
            }
            catch
            {
                message.Retry();
            }
        }
    }

    private static async Task RegisterTenantAsync(CfEnv env, string tenant)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.PutAsync(
                OpsTenantPrefix + tenant.Trim().ToLowerInvariant(),
                "1");
        }
        catch
        {
            // The shop is already committed; a registry miss is retried by the next onboarding.
        }
    }

    private static async Task<(List<string> Tenants, bool Ok)> ListRegisteredTenantsAsync(CfEnv env)
    {
        var tenants = new List<string>();
        var ok = true;
        try
        {
            using var kv = env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(OpsTenantPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    var name = key.Name;
                    if (name.StartsWith(OpsTenantPrefix, StringComparison.Ordinal)
                        && name.Length > OpsTenantPrefix.Length)
                    {
                        tenants.Add(name[OpsTenantPrefix.Length..]);
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            // A registry outage leaves the watchdog unable to prove tenant
            // health; it reports degraded rather than passing on zero tenants.
            ok = false;
        }
        tenants.Sort(StringComparer.OrdinalIgnoreCase);
        return (tenants, ok);
    }

    private static async Task<(CronHeartbeat? Beat, DateTimeOffset? At)> ReadCronHeartbeatAsync(CfEnv env)
    {
        try
        {
            using var bucket = env.GetBucket(BackupBinding);
            using var obj = await bucket.GetAsync("ops/cron-heartbeat.json");
            if (obj is null)
            {
                return (null, null);
            }
            var text = await obj.TextAsync();
            var beat = JsonSerializer.Deserialize(
                text,
                WorkerJsonContext.Default.CronHeartbeat);
            if (beat is null)
            {
                return (null, null);
            }
            if (DateTimeOffset.TryParse(
                    beat.ScheduledAt,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var scheduled))
            {
                return (beat, scheduled);
            }
            if (DateTimeOffset.TryParse(
                    beat.RanAt,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var ran))
            {
                return (beat, ran);
            }
            return (beat, null);
        }
        catch
        {
            return (null, null);
        }
    }

    private static async Task<List<VerificationSnapshot>> ReadVerificationSnapshotsAsync(CfEnv env)
    {
        var snapshots = new List<VerificationSnapshot>();
        try
        {
            using var kv = env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(OpsVerificationPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    var raw = await kv.GetTextAsync(key.Name, null);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }
                    try
                    {
                        var snapshot = JsonSerializer.Deserialize(
                            raw,
                            OpsJsonContext.Default.VerificationSnapshot);
                        if (snapshot is not null)
                        {
                            snapshots.Add(snapshot);
                        }
                    }
                    catch (JsonException)
                    {
                        // A torn snapshot is ignored; the next cron rewrites it.
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            // An unreadable OPS KV leaves no verification rows rather than
            // failing the whole alerts read.
        }
        return snapshots;
    }

    private sealed record TenantFacts(
        string Tenant,
        bool Healthy,
        int SchemaPending,
        string? LastBackupAt,
        string? LastSweepAt,
        OpsAlertsResponse? Alerts);

    private static async Task<List<TenantFacts>> CollectTenantFactsAsync(
        CfEnv env,
        List<string> tenants)
    {
        var facts = new List<TenantFacts>();
        foreach (var tenant in tenants)
        {
            var healthy = false;
            var schemaPending = 0;
            string? lastBackupAt = null;
            OpsAlertsResponse? alerts = null;
            try
            {
                using var stub = env.GetDurableObject(TenantBinding).GetByName(tenant);
                using var healthRequest = CfRequest.Create(
                    $"https://tenant.internal/api/v1/tenants/" +
                    $"{Uri.EscapeDataString(tenant)}/health",
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var healthResponse = await stub.FetchAsync(healthRequest);
                if (healthResponse.Status == 200)
                {
                    var health = JsonSerializer.Deserialize(
                        await healthResponse.TextAsync(),
                        TenantJsonContext.Default.TenantHealthResponse);
                    if (health is not null)
                    {
                        healthy = health.State == "Healthy";
                        schemaPending = health.Schema.Pending;
                        lastBackupAt = health.Backup.LastBackupAt;
                    }
                }
                using var alertsRequest = CfRequest.Create(
                    "https://tenant.internal/internal/ops/alerts",
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var alertsResponse = await stub.FetchAsync(alertsRequest);
                if (alertsResponse.Status == 200)
                {
                    alerts = JsonSerializer.Deserialize(
                        await alertsResponse.TextAsync(),
                        OpsJsonContext.Default.OpsAlertsResponse);
                }
            }
            catch
            {
                // An unreachable tenant counts as unhealthy and contributes no facts.
            }
            facts.Add(new TenantFacts(
                tenant,
                healthy,
                schemaPending,
                lastBackupAt,
                alerts?.LastSweptAt,
                alerts));
        }
        return facts;
    }

    private static DateTimeOffset? ParseTime(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return null;
        }
        return DateTimeOffset.TryParse(
            iso,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;
    }

    private static OpsFleetEvaluation EvaluateFleet(
        DateTimeOffset now,
        List<TenantFacts> facts,
        List<VerificationSnapshot> snapshots)
        => OpsWatchdog.EvaluateFleet(
            now,
            facts.Select(fact => new OpsTenantSignal(
                fact.Tenant,
                fact.SchemaPending,
                ParseTime(fact.LastBackupAt),
                ParseTime(fact.LastSweepAt))).ToList(),
            snapshots.Select(snapshot => new OpsVerificationSignal(
                snapshot.Tenant,
                snapshot.BusinessDate,
                snapshot.Summary,
                snapshot.Failed,
                snapshot.Evaluated,
                snapshot.Holds)).ToList());

    private static async Task<OpsHealthResponse> BuildOpsHealthAsync(
        CfEnv env,
        DateTimeOffset now)
    {
        var (beat, lastCron) = await ReadCronHeartbeatAsync(env);
        var (tenants, registryOk) = await ListRegisteredTenantsAsync(env);
        var facts = await CollectTenantFactsAsync(env, tenants);
        var snapshots = await ReadVerificationSnapshotsAsync(env);
        var fleet = EvaluateFleet(now, facts, snapshots);
        var workerOk = true;
        try
        {
            // A real probe of the OPS KV binding: the Watchdog Worker check
            // is only Healthy when the Worker can reach its own ops store.
            using var kv = env.GetKv(OpsBinding);
            await kv.GetTextAsync("ops/probe", null);
        }
        catch
        {
            workerOk = false;
        }
        var target = tenants.Count switch
        {
            0 => "—",
            1 => "tenant:" + tenants[0],
            _ => $"{tenants.Count} tenants",
        };
        var schedule = string.IsNullOrWhiteSpace(beat?.Cron)
            ? OpsWatchdog.ReminderSchedule
            : beat!.Cron;
        return OpsWatchdog.Evaluate(
            now,
            lastCron,
            schedule,
            target,
            tenants.Count,
            facts.Count(fact => fact.Healthy),
            facts.Sum(fact => fact.Alerts?.OpenCount ?? 0),
            env.TryGetVar("WATCHDOG_TLS_HOST"),
            env.TryGetVar("WATCHDOG_TLS_EXPIRES_ON"),
            registryOk,
            workerOk,
            fleet.Checks);
    }

    private static CfResponse PlatformRefuse(int status, string state)
        => CfResponse.Json(new ApiError(state), WorkerJsonContext.Default.ApiError, status);

    private static async Task<(PlatformSessionRecord? Session, CfResponse? Refused)> RequirePlatformAsync(
        CfRouteContext ctx,
        bool requireCsrf)
    {
        var token = ctx.Request.GetCookie(PlatformCookieName);
        if (string.IsNullOrWhiteSpace(token))
        {
            return (null, PlatformRefuse(401, "Platform · signed out"));
        }
        PlatformSessionRecord? record = null;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(
                PlatformSessionPrefix + AccessCrypto.HashToken(token),
                null);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                record = JsonSerializer.Deserialize(
                    raw,
                    WorkerJsonContext.Default.PlatformSessionRecord);
            }
        }
        catch
        {
            record = null;
        }
        if (record is null)
        {
            return (null, PlatformRefuse(401, "Platform · signed out"));
        }
        if (DateTimeOffset.TryParse(
                record.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expiry)
            && expiry <= DateTimeOffset.UtcNow)
        {
            return (null, PlatformRefuse(401, "Platform · signed out"));
        }
        if (requireCsrf && !AccessCrypto.FixedTimeEquals(
                ctx.Request.Headers.Get(CsrfHeaderName),
                record.CsrfToken))
        {
            return (null, PlatformRefuse(403, "Platform · not permitted"));
        }
        return (record, null);
    }

    private static async Task<CfResponse> GuardedOpsAsync(
        CfRouteContext ctx,
        Func<Task<CfResponse>> handler,
        bool requireCsrf = false)
    {
        var (_, refused) = await RequirePlatformAsync(ctx, requireCsrf);
        if (refused is not null)
        {
            return refused;
        }
        return await handler();
    }

    private static async Task<CfResponse> PlatformSignInAsync(CfRouteContext ctx)
    {
        var login = ctx.Env.TryGetVar(PlatformLoginVar)?.Trim();
        var password = ctx.Env.TryGetVar(PlatformPasswordVar);
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return PlatformRefuse(503, "Platform · not configured");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformSignInRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                WorkerJsonContext.Default.PlatformSignInRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Platform · unreadable");
        }
        var suppliedLogin = payload?.Login?.Trim();
        var suppliedPassword = payload?.Password;
        if (!AccessCrypto.FixedTimeEquals(suppliedLogin, login)
            || !AccessCrypto.FixedTimeEquals(suppliedPassword, password))
        {
            return PlatformRefuse(401, "Platform · credentials invalid");
        }
        var name = ctx.Env.TryGetVar(PlatformNameVar)?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "Platform Operator";
        }
        var token = AccessCrypto.NewToken();
        var csrf = AccessCrypto.NewToken();
        var expires = DateTimeOffset.UtcNow.Add(AccessStore.SessionLifetime);
        var record = new PlatformSessionRecord(login, name, csrf, expires.ToString("O"));
        using (var kv = ctx.Env.GetKv(OpsBinding))
        {
            await kv.PutAsync(
                PlatformSessionPrefix + AccessCrypto.HashToken(token),
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.PlatformSessionRecord),
                new CfKvPutOptions
                {
                    ExpirationTtl = (int)AccessStore.SessionLifetime.TotalSeconds,
                });
        }
        var response = CfResponse.Json(
            new PlatformSessionResponse(login, name, csrf, record.ExpiresAt),
            WorkerJsonContext.Default.PlatformSessionResponse);
        response.WithCookie(PlatformCookieName, token, new CfCookieOptions
        {
            Path = "/",
            HttpOnly = true,
            Secure = true,
            SameSite = CfSameSiteMode.Lax,
            MaxAge = AccessStore.SessionLifetime,
        });
        return response;
    }

    private static async Task<CfResponse> PlatformSessionAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: false);
        if (refused is not null)
        {
            return refused;
        }
        return CfResponse.Json(
            new PlatformSessionResponse(
                session!.Login,
                session.Name,
                session.CsrfToken,
                session.ExpiresAt),
            WorkerJsonContext.Default.PlatformSessionResponse);
    }

    private static async Task<CfResponse> PlatformSignOutAsync(CfRouteContext ctx)
    {
        var (_, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null)
        {
            return refused;
        }
        var token = ctx.Request.GetCookie(PlatformCookieName);
        if (!string.IsNullOrWhiteSpace(token))
        {
            try
            {
                using var kv = ctx.Env.GetKv(OpsBinding);
                await kv.DeleteAsync(PlatformSessionPrefix + AccessCrypto.HashToken(token));
            }
            catch
            {
                // The cookie still expires at the session end.
            }
        }
        var response = CfResponse.Empty(204);
        response.DeleteCookie(PlatformCookieName);
        return response;
    }

    private static async Task<CfResponse> ServeOpsHealthAsync(CfRouteContext ctx)
    {
        var health = await BuildOpsHealthAsync(ctx.Env, DateTimeOffset.UtcNow);
        return CfResponse.Json(health, OpsJsonContext.Default.OpsHealthResponse);
    }

    private static async Task<CfResponse> ServeOpsErrorsAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var days = OpsErrorStore.DefaultDays;
        if (int.TryParse(
                QueryValue(ctx.Request, "days"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var requested))
        {
            days = Math.Clamp(requested, 1, OpsErrorStore.KeepDays);
        }
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var rows = new List<PlatformErrorRowResponse>();
        var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tenant in tenants)
        {
            try
            {
                using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
                using var request = CfRequest.Create(
                    $"https://tenant.internal/internal/ops/errors?days=" +
                    days.ToString(CultureInfo.InvariantCulture),
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var reply = await stub.FetchAsync(request);
                if (reply.Status != 200)
                {
                    continue;
                }
                var errors = JsonSerializer.Deserialize(
                    await reply.TextAsync(),
                    OpsJsonContext.Default.OpsErrorsResponse);
                if (errors is null)
                {
                    continue;
                }
                foreach (var row in errors.Rows)
                {
                    rows.Add(new PlatformErrorRowResponse(
                        tenant,
                        row.Day,
                        row.Route,
                        row.Status,
                        row.StatusLabel,
                        row.Count,
                        row.LastAt,
                        row.LastAtLabel,
                        row.LastRef));
                    if (row.Count > 0)
                    {
                        affected.Add(tenant);
                    }
                }
            }
            catch
            {
                // An unreachable tenant contributes no rows; the health read
                // already records that it could not be reached.
            }
        }
        var ordered = rows
            .OrderByDescending(row => row.LastAt, StringComparer.Ordinal)
            .ThenByDescending(row => row.Count)
            .ThenBy(row => row.Tenant, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var total = ordered.Sum(row => row.Count);
        var checks = new List<OpsCheckResponse>
        {
            new(
                $"Check · {ordered.Count} rows · {total} occurrences",
                total.ToString(CultureInfo.InvariantCulture),
                total >= 0),
        };
        var response = new PlatformErrorsResponse(
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            OpsWatchdog.FormatDate(now),
            days,
            total,
            affected.Count,
            ordered,
            checks,
            "Counts only · route class · no body or person");
        return CfResponse.Json(
            response,
            OpsJsonContext.Default.PlatformErrorsResponse);
    }

    private static async Task<CfResponse> ServeOpsAlertsAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var health = await BuildOpsHealthAsync(ctx.Env, now);
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var facts = await CollectTenantFactsAsync(ctx.Env, tenants);
        var snapshots = await ReadVerificationSnapshotsAsync(ctx.Env);
        var fleet = EvaluateFleet(now, facts, snapshots);
        var rows = new List<PlatformAlertRowResponse>();
        foreach (var fact in facts)
        {
            if (fact.Alerts is null)
            {
                continue;
            }
            foreach (var row in fact.Alerts.Rows)
            {
                rows.Add(new PlatformAlertRowResponse(
                    row.Kind,
                    row.KindLabel,
                    fact.Tenant,
                    row.Subject,
                    row.Basis,
                    row.State,
                    row.StateLabel));
            }
        }
        foreach (var finding in fleet.Findings)
        {
            rows.Add(new PlatformAlertRowResponse(
                finding.Kind,
                finding.KindLabel,
                finding.Tenant,
                finding.Subject,
                finding.Basis,
                "open",
                "Open"));
        }

        var healthCheck = health.Checks.FirstOrDefault(
            check => check.Check == "Health check");
        if (healthCheck is not null)
        {
            rows.Add(new PlatformAlertRowResponse(
                "health_check",
                "Health check",
                "platform",
                healthCheck.Target,
                $"{healthCheck.Observed} · {OpsWatchdog.FormatTime(now)}",
                healthCheck.Ok ? "resolved" : "open",
                healthCheck.Ok ? "Clear" : "Open"));
        }
        var sslCheck = health.Checks.FirstOrDefault(
            check => check.Check == "SSL certificate");
        rows.Add(new PlatformAlertRowResponse(
            "ssl_expiry",
            "SSL expiry",
            "platform",
            health.Ssl.Host,
            sslCheck?.Observed ?? "—",
            health.Ssl.Ok ? "resolved" : "open",
            health.Ssl.Ok ? "Clear" : "Open"));
        foreach (var snapshot in snapshots.OrderBy(
                     item => item.Tenant,
                     StringComparer.OrdinalIgnoreCase))
        {
            if (!snapshot.Evaluated)
            {
                continue;
            }
            rows.Add(new PlatformAlertRowResponse(
                "verification",
                "Verification",
                snapshot.Tenant,
                snapshot.BusinessDate,
                $"{snapshot.Summary} · {snapshot.CheckedAtLabel}",
                snapshot.Holds ? "resolved" : "open",
                snapshot.Holds ? "Clear" : "Open"));
        }

        var kindOrder = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["bill_due"] = 0,
            ["recall_follow_up"] = 1,
            ["revocation_expiry"] = 2,
            ["verification"] = 3,
            ["backup_stale"] = 4,
            ["sweep_missed"] = 5,
            ["schema_pending"] = 6,
            ["health_check"] = 7,
            ["ssl_expiry"] = 8,
        };
        var ordered = rows
            .OrderBy(row => kindOrder.TryGetValue(row.Kind, out var rank) ? rank : 9)
            .ThenBy(row => row.State == "open" ? 0 : 1)
            .ThenBy(row => row.Tenant, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Subject, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var open = ordered.Count(row => row.State == "open");
        var clear = ordered.Count - open;
        var next = new DateTimeOffset(
            now.Year,
            now.Month,
            now.Day,
            6,
            0,
            0,
            TimeSpan.Zero);
        if (next <= now)
        {
            next = next.AddDays(1);
        }
        var checks = new List<OpsCheckResponse>
        {
            new(
                $"Check · {open} open + {clear} clear = {ordered.Count} alerts",
                ordered.Count.ToString(CultureInfo.InvariantCulture),
                open + clear == ordered.Count),
        };
        var response = new PlatformAlertsResponse(
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            OpsWatchdog.FormatDate(now),
            open,
            clear,
            health.Cron.Schedule,
            health.Cron.LastRunAt,
            health.Cron.LastRunLabel,
            OpsWatchdog.FormatTime(next),
            ordered,
            checks,
            OpsWatchdog.AlertsNote);
        return CfResponse.Json(
            response,
            OpsJsonContext.Default.PlatformAlertsResponse);
    }

    private static async Task<CfResponse> ServeOpsTelemetryAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var rows = new List<PlatformTelemetryRowResponse>();
        var derivations = new List<PlatformTelemetryDerivationResponse>();
        var accepted = 0;
        var duplicate = 0;
        foreach (var tenant in tenants)
        {
            try
            {
                using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
                using var request = CfRequest.Create(
                    "https://tenant.internal/internal/telemetry",
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var reply = await stub.FetchAsync(request);
                if (reply.Status != 200)
                {
                    continue;
                }
                var telemetry = JsonSerializer.Deserialize(
                    await reply.TextAsync(),
                    TelemetryJsonContext.Default.TelemetryResponse);
                if (telemetry is null)
                {
                    continue;
                }
                accepted += telemetry.AcceptedCount;
                duplicate += telemetry.DuplicateCount;
                var target = "tenant:" + tenant;
                foreach (var row in telemetry.Rows)
                {
                    rows.Add(new PlatformTelemetryRowResponse(
                        target,
                        row.Machine,
                        row.Channel,
                        row.ChannelLabel,
                        row.Sequence,
                        row.Reading,
                        row.ReadingLabel,
                        row.Unit,
                        row.RunNo,
                        row.State,
                        row.StateLabel,
                        row.RecordedLabel));
                }
                foreach (var run in telemetry.Runs)
                {
                    derivations.Add(new PlatformTelemetryDerivationResponse(
                        target,
                        run.RunNo,
                        run.BatchCode,
                        run.Machine,
                        run.Bags,
                        run.FilmKg,
                        run.FilmGramsPerBag,
                        run.FilmNormGramsPerBag,
                        run.TolerancePercent,
                        run.DeviationPercent,
                        run.NormState,
                        run.NormStateLabel,
                        run.WaterPulses,
                        run.EcgPulses));
                }
            }
            catch
            {
                // A tenant that cannot be read contributes no telemetry rows.
            }
        }
        var channelOrder = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["sealer_count"] = 0,
            ["film_kg"] = 1,
            ["water_pulse"] = 2,
            ["ecg_pulse"] = 3,
        };
        rows = rows
            .OrderBy(row => row.State == "accepted" ? 0 : 1)
            .ThenBy(row => row.Tenant, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Machine, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => channelOrder.TryGetValue(row.Channel, out var rank) ? rank : 9)
            .ThenBy(row => row.Sequence)
            .ToList();
        var checks = new List<TelemetryCheckResponse>
        {
            new(
                $"Check · {accepted} accepted + {duplicate} duplicate = " +
                $"{accepted + duplicate} events",
                (accepted + duplicate).ToString(CultureInfo.InvariantCulture),
                accepted + duplicate == rows.Count),
        };
        var response = new PlatformTelemetryResponse(
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            OpsWatchdog.FormatDate(now),
            accepted,
            duplicate,
            rows,
            derivations,
            checks,
            TelemetryStore.Note);
        return CfResponse.Json(
            response,
            TelemetryJsonContext.Default.PlatformTelemetryResponse);
    }

    private static async Task<CfResponse> PlatformTenantListAsync(CfRouteContext ctx)
    {
        var (tenants, ok) = await ListRegisteredTenantsAsync(ctx.Env);
        var rows = new List<PlatformTenantRow>();
        foreach (var tenant in tenants)
        {
            var response = await TenantAdminRequestAsync(ctx, tenant, "GET", null, null);
            if (response.Status != 200)
            {
                continue;
            }
            var admin = JsonSerializer.Deserialize(
                await response.TextAsync(),
                TenantJsonContext.Default.TenantAdminResponse);
            if (admin is null)
            {
                continue;
            }
            rows.Add(new PlatformTenantRow(
                admin.Tenant,
                admin.Name,
                admin.Plan,
                admin.Suspended,
                admin.SuspendedReason,
                admin.SuspendedAt,
                admin.SuspendedBy,
                admin.UpdatedAt));
        }
        return CfResponse.Json(
            new PlatformTenantListResponse(rows.Count, rows),
            WorkerJsonContext.Default.PlatformTenantListResponse);
    }

    private static async Task<CfResponse> PlatformTenantGetAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant").Trim();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        using var response = await TenantAdminRequestAsync(ctx, tenant, "GET", null, null);
        var raw = await response.TextAsync();
        return CfResponse.Json(raw, response.Status);
    }

    private static async Task<CfResponse> PlatformTenantUpdateAsync(
        CfRouteContext ctx, string action)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var tenant = ctx.GetRequiredParam("tenant").Trim();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        if (!tenants.Contains(tenant, StringComparer.OrdinalIgnoreCase))
        {
            return PlatformRefuse(404, "Tenant · not found");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        TenantAdminUpdateRequest payload;
        if (string.IsNullOrWhiteSpace(body))
        {
            payload = new TenantAdminUpdateRequest();
        }
        else
        {
            var parsed = JsonSerializer.Deserialize(
                body, TenantJsonContext.Default.TenantAdminUpdateRequest);
            payload = parsed ?? new TenantAdminUpdateRequest();
        }
        payload.Actor = session.Login;
        if (action == "suspend")
        {
            payload.Suspended = true;
        }
        else if (action == "resume")
        {
            payload.Suspended = false;
        }
        using var response = await TenantAdminRequestAsync(
            ctx,
            tenant,
            "PUT",
            JsonSerializer.Serialize(payload, TenantJsonContext.Default.TenantAdminUpdateRequest),
            session.Login);
        var raw = await response.TextAsync();
        return CfResponse.Json(raw, response.Status);
    }

    private static async Task<CfResponse> TenantAdminRequestAsync(
        CfRouteContext ctx,
        string tenant,
        string method,
        string? body,
        string? operatorName)
    {
        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
        var headers = new CfHeaders();
        if (body is not null)
        {
            headers.Set("content-type", "application/json");
        }
        if (!string.IsNullOrWhiteSpace(operatorName))
        {
            headers.Set("x-platform-operator", operatorName);
        }
        using var request = CfRequest.Create(
            "https://tenant.internal/internal/platform/tenant",
            method,
            headers,
            body,
            null,
            null);
        return await stub.FetchAsync(request);
    }

    private static async Task<CfResponse> ServeOpsVerificationAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant").Trim();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var match = tenants.FirstOrDefault(
            name => string.Equals(name, tenant, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return PlatformRefuse(404, "Tenant · not found");
        }
        var date = QueryValue(ctx.Request, "date") ?? string.Empty;
        try
        {
            using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(match);
            using var request = CfRequest.Create(
                "https://tenant.internal/internal/verification?date="
                    + Uri.EscapeDataString(date),
                "GET",
                new CfHeaders(),
                null,
                null,
                null);
            using var reply = await stub.FetchAsync(request);
            var raw = await reply.TextAsync();
            return CfResponse.Json(raw, reply.Status);
        }
        catch
        {
            return PlatformRefuse(503, "Tenant · not reachable");
        }
    }

    private static string? QueryValue(CfRequest request, string name)
    {
        var url = request.Url;
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }
        var queryStart = url.IndexOf('?');
        if (queryStart < 0)
        {
            return null;
        }
        var query = url[(queryStart + 1)..];
        var hash = query.IndexOf('#');
        if (hash >= 0)
        {
            query = query[..hash];
        }
        foreach (var part in query.Split('&'))
        {
            if (part.Length == 0)
            {
                continue;
            }
            var equals = part.IndexOf('=');
            var key = equals < 0 ? part : part[..equals];
            var value = equals < 0 ? string.Empty : part[(equals + 1)..];
            if (string.Equals(
                    Uri.UnescapeDataString(key.Replace('+', ' ')),
                    name,
                    StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(value.Replace('+', ' '));
            }
        }
        return null;
    }

    private static async Task<CfResponse> ServeOpsBackupAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var rows = new List<BackupTenantRowResponse>();
        foreach (var tenant in tenants)
        {
            try
            {
                using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
                using var request = CfRequest.Create(
                    "https://tenant.internal/internal/backup",
                    "GET",
                    new CfHeaders(),
                    null,
                    null,
                    null);
                using var reply = await stub.FetchAsync(request);
                if (reply.Status != 200)
                {
                    continue;
                }
                var summary = JsonSerializer.Deserialize(
                    await reply.TextAsync(),
                    BackupJsonContext.Default.TenantBackupSummaryResponse);
                if (summary is null)
                {
                    continue;
                }
                rows.Add(new BackupTenantRowResponse(
                    "tenant:" + tenant,
                    summary.SnapshotLabel,
                    summary.BackupLabel,
                    summary.RestoreLabel,
                    summary.AuditExportLabel,
                    summary.RetentionLabel,
                    summary.PurgeLabel,
                    summary.State,
                    summary.StateLabel,
                    summary.Checks));
            }
            catch
            {
                // A registry tenant that cannot be read contributes no row.
            }
        }
        rows = rows
            .OrderBy(row => row.Tenant, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var response = new BackupOverviewResponse(
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            OpsWatchdog.FormatDate(now),
            rows.Count,
            rows.Count(row => row.BackupLabel != "—"),
            rows.Count(row => row.State == "verified"),
            rows.Count(row => row.AuditExportLabel != "—"),
            rows.Count(row => row.RetentionLabel.EndsWith(" set", StringComparison.Ordinal)),
            rows.Count(row => row.State == "blocked"),
            rows,
            TenantTransferStore.BackupNote);
        return CfResponse.Json(
            response,
            BackupJsonContext.Default.BackupOverviewResponse);
    }

    private static async Task<CfResponse> ImportTenantAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant").Trim();
        if (tenant.Length == 0)
        {
            return CfResponse.BadRequest("Backup · tenant required");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
        var headers = new CfHeaders();
        headers.Set("content-type", "application/json");
        using var request = CfRequest.Create(
            "https://tenant.internal/internal/backup/import",
            "POST",
            headers,
            body,
            null,
            null);
        using var reply = await stub.FetchAsync(request);
        var raw = await reply.TextAsync();
        if (reply.Status is >= 200 and < 300)
        {
            await RegisterTenantAsync(ctx.Env, tenant);
        }
        return CfResponse.Json(raw, reply.Status);
    }
}
