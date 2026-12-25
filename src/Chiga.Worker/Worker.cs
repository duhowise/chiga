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
    public string? Prehash { get; set; }
}

public sealed record PlatformSessionResponse(
    string Login,
    string Name,
    string Role,
    string CsrfToken,
    string ExpiresAt);

public sealed record PlatformSessionRecord(
    string Login,
    string Name,
    string CsrfToken,
    string ExpiresAt,
    string Role = PlatformRoles.Owner);

public sealed record PlatformTenantRow(
    string Tenant,
    string Name,
    string Plan,
    bool Suspended,
    string? SuspendedReason,
    string? SuspendedAt,
    string? SuspendedBy,
    string UpdatedAt,
    string Lifecycle,
    string LifecycleLabel,
    string LifecycleSince,
    string LifecycleReason,
    string LifecycleInvoice,
    string GraceEndsOn,
    string CloseOn,
    string CreatedAt,
    string OwnerName,
    string OwnerEmail);

public sealed record PlatformTenantListResponse(
    int Count,
    List<PlatformTenantRow> Tenants);

public sealed record TenantRefreshAllResponse(
    int Total,
    int Refreshed,
    int Failed,
    int Remaining);

// The value of an OPS KV registry key `ops:tenant:<tenant>` (CHIGA-D-151):
// written when a shop opens, after a platform edit/suspend/resume, after an
// import and by the on-demand refresh. The platform list and detail read this
// record instead of calling each tenant DO, which exceeds the Workers Free
// 10 ms CPU budget (Cloudflare error 1102). Legacy registry values (`"1"`)
// read as a fallback row until refreshed.
//
// CHIGA-D-152: the record is also the control plane for platform edits —
// `edit`, `suspend` and `resume` write it in the Worker and queue the tenant
// DO sync (`PendingSync`) instead of waiting on a DO that may exceed the same
// budget, and `UpdatedBy` names the last platform operator that wrote it.
public sealed class TenantRegistryRecord
{
    public string Name { get; set; } = string.Empty;
    public string Plan { get; set; } = string.Empty;
    public bool Suspended { get; set; }
    public string? SuspendedReason { get; set; }
    public string? SuspendedAt { get; set; }
    public string? SuspendedBy { get; set; }
    public string UpdatedAt { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = string.Empty;
    public string? PendingSync { get; set; }
    public string Lifecycle { get; set; } = string.Empty;
    public string LifecycleSince { get; set; } = string.Empty;
    public string LifecycleReason { get; set; } = string.Empty;
    public string LifecycleInvoice { get; set; } = string.Empty;
    public string GraceEndsOn { get; set; } = string.Empty;
    public string CloseOn { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
}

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
    string Text,
    string Html);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WorkerHealth))]
[JsonSerializable(typeof(TenantEventRequest))]
[JsonSerializable(typeof(CronHeartbeat))]
[JsonSerializable(typeof(PlatformSignInRequest))]
[JsonSerializable(typeof(PlatformSessionResponse))]
[JsonSerializable(typeof(PlatformSessionRecord))]
[JsonSerializable(typeof(PlatformTenantRow))]
[JsonSerializable(typeof(PlatformTenantListResponse))]
[JsonSerializable(typeof(TenantRefreshAllResponse))]
[JsonSerializable(typeof(TenantRegistryRecord))]
[JsonSerializable(typeof(ClientErrorRequest))]
[JsonSerializable(typeof(ResendMailRequest))]
[JsonSerializable(typeof(MailSettingsRequest))]
[JsonSerializable(typeof(MailSettingsRecord))]
[JsonSerializable(typeof(MailSettingsResponse))]
[JsonSerializable(typeof(MailSendRecord))]
[JsonSerializable(typeof(MailTestRequest))]
[JsonSerializable(typeof(MailTestResponse))]
[JsonSerializable(typeof(PlatformSettingsRecord))]
[JsonSerializable(typeof(PlatformSettingsRequest))]
[JsonSerializable(typeof(PlatformSettingsResponse))]
[JsonSerializable(typeof(PlatformOperatorRecord))]
[JsonSerializable(typeof(PlatformOperatorRequest))]
[JsonSerializable(typeof(PlatformOperatorRow))]
[JsonSerializable(typeof(PlatformOperatorListResponse))]
[JsonSerializable(typeof(OnboardingPolicyResponse))]
[JsonSerializable(typeof(PlatformNoticeResponse))]
[JsonSerializable(typeof(OnboardingEmailRecord))]
[JsonSerializable(typeof(SignupAttemptRecord))]
[JsonSerializable(typeof(SignupAttemptRow))]
[JsonSerializable(typeof(SignupAttemptListResponse))]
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
    private const string TenantAdminSyncKind = "tenant.admin.sync";
    private const int TenantRefreshAllBudget = 10;
    private const string PlatformCookieName = "__Host-chiga_platform_session";
    private const string PlatformSessionPrefix = "platform:session:";
    private const string PlatformOperatorPrefix = "platform:operator:";
    private const string PlatformSettingsKey = "ops:platform:settings";
    private const string OnboardingEmailPrefix = "onboarding:email:";
    private const int OnboardingEmailTtlSeconds = 3600;
    private const string SignupAttemptPrefix = "signup:attempt:";
    private const int SignupAttemptTtlSeconds = 2592000;
    private const string PlatformLoginVar = "PLATFORM_OPERATOR_LOGIN";
    private const string PlatformPasswordVar = "PLATFORM_OPERATOR_PASSWORD";
    private const string PlatformNameVar = "PLATFORM_OPERATOR_NAME";
    private const string PlatformBinding = "PLATFORM";
    private const string PlatformObjectName = "platform";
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
        .Get("/api/v1/tenants/:tenant/status", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/backup", ctx => GuardedOpsAsync(ctx, () => ForwardToTenantAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Backup, auditAction: "backup.create"))
        .Get("/api/v1/tenants/:tenant/backup/export", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/retention/purge", ctx => ForwardToTenantAsync(ctx))
        .Post("/api/v1/tenants/:tenant/restore", ctx => GuardedOpsAsync(ctx, () => ForwardToTenantAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Backup, auditAction: "backup.restore"))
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
        .Post("/api/v1/public/onboarding/email", ctx => SendOnboardingEmailAsync(ctx))
        .Post("/api/v1/public/client-errors", ctx => ServeClientErrorAsync(ctx))
        .Get("/api/v1/public/onboarding-policy", ctx => ServeOnboardingPolicyAsync(ctx))
        .Get("/api/v1/public/platform-notice", ctx => ServePlatformNoticeAsync(ctx))
        .Get("/api/v1/public/mail-sink", ctx => ServeMailSinkAsync(ctx))
        .Get("/api/v1/public/tenants/:tenant/batches/:batchCode/passport",
            ctx => ServePassportAsync(ctx, html: false))
        .Get("/passport/:tenant/:batchCode", ctx => ServePassportAsync(ctx, html: true))
        .Post("/api/v1/ops/sessions", ctx => PlatformSignInAsync(ctx))
        .Get("/api/v1/ops/session", ctx => PlatformSessionAsync(ctx))
        .Post("/api/v1/ops/sign-out", ctx => PlatformSignOutAsync(ctx))
        .Post("/api/v1/ops/sessions/sign-out-all", ctx => GuardedOpsAsync(ctx, () => PlatformSignOutAllAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.SettingsWrite, auditAction: "operator.sign-out-all"))
        .Get("/api/v1/ops/settings", ctx => GuardedOpsAsync(ctx, () => ServeOpsSettingsAsync(ctx), capability: PlatformCapabilities.SettingsRead))
        .Put("/api/v1/ops/settings", ctx => GuardedOpsAsync(ctx, () => SaveOpsSettingsAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.SettingsWrite, auditAction: "settings.save"))
        .Get("/api/v1/ops/operators", ctx => GuardedOpsAsync(ctx, () => ServeOpsOperatorsAsync(ctx), capability: PlatformCapabilities.Operators))
        .Post("/api/v1/ops/operators", ctx => GuardedOpsAsync(ctx, () => CreateOpsOperatorAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Operators, auditAction: "operator.create"))
        .Put("/api/v1/ops/operators/:login", ctx => GuardedOpsAsync(ctx, () => UpdateOpsOperatorAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Operators, auditAction: "operator.update"))
        .Get("/api/v1/ops/health", ctx => GuardedOpsAsync(ctx, () => ServeOpsHealthAsync(ctx), capability: PlatformCapabilities.HealthRead))
        .Get("/api/v1/ops/alerts", ctx => GuardedOpsAsync(ctx, () => ServeOpsAlertsAsync(ctx), capability: PlatformCapabilities.HealthRead))
        .Get("/api/v1/ops/errors", ctx => GuardedOpsAsync(ctx, () => ServeOpsErrorsAsync(ctx), capability: PlatformCapabilities.HealthRead))
        .Get("/api/v1/ops/telemetry", ctx => GuardedOpsAsync(ctx, () => ServeOpsTelemetryAsync(ctx), capability: PlatformCapabilities.HealthRead))
        .Get("/api/v1/ops/backup", ctx => GuardedOpsAsync(ctx, () => ServeOpsBackupAsync(ctx), capability: PlatformCapabilities.Backup))
        .Get("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => ServeOpsMailAsync(ctx), capability: PlatformCapabilities.Mail))
        .Put("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => SaveOpsMailAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Mail, auditAction: "mail.save"))
        .Delete("/api/v1/ops/mail", ctx => GuardedOpsAsync(ctx, () => ClearOpsMailAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Mail, auditAction: "mail.clear"))
        .Post("/api/v1/ops/mail/test", ctx => GuardedOpsAsync(ctx, () => ServeOpsMailTestAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Mail, auditAction: "mail.test"))
        .Get("/api/v1/ops/signup-attempts", ctx => GuardedOpsAsync(ctx, () => ServeOpsSignupAttemptsAsync(ctx), capability: PlatformCapabilities.OnboardingRead))
        .Post("/api/v1/ops/signup-attempts/:id/follow-up", ctx => GuardedOpsAsync(ctx, () => SendOpsSignupFollowUpAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.OnboardingWrite, auditAction: "setup.follow-up"))
        .Get("/api/v1/ops/approvals", ctx => GuardedOpsAsync(ctx, () => PlatformApprovalsAsync(ctx)))
        .Post("/api/v1/ops/approvals", ctx => GuardedOpsAsync(ctx, () => CreatePlatformApprovalAsync(ctx), requireCsrf: true, auditAction: "approval.request"))
        .Post("/api/v1/ops/approvals/:approvalNo/decide", ctx => GuardedOpsAsync(ctx, () => DecidePlatformApprovalAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.ApprovalsDecide, auditAction: "approval.decide"))
        .Get("/api/v1/ops/audit", ctx => GuardedOpsAsync(ctx, () => PlatformAuditAsync(ctx), capability: PlatformCapabilities.AuditRead))
        .Get("/api/v1/ops/tenants", ctx => GuardedOpsAsync(ctx, () => PlatformTenantListAsync(ctx), capability: PlatformCapabilities.TenantsRead))
        .Post("/api/v1/ops/tenants/refresh-all", ctx => GuardedOpsAsync(ctx, () => PlatformTenantRefreshAllAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.TenantsWrite, auditAction: "tenant.refresh-all"))
        .Get("/api/v1/ops/tenants/:tenant", ctx => GuardedOpsAsync(ctx, () => PlatformTenantGetAsync(ctx), capability: PlatformCapabilities.TenantsRead))
        .Post("/api/v1/ops/tenants/:tenant/refresh", ctx => GuardedOpsAsync(ctx, () => PlatformTenantRefreshAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.TenantsWrite, auditAction: "tenant.refresh"))
        .Get("/api/v1/ops/tenants/:tenant/verification", ctx => GuardedOpsAsync(ctx, () => ServeOpsVerificationAsync(ctx), capability: PlatformCapabilities.HealthRead))
        .Post("/api/v1/ops/tenants/:tenant/grace", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "grace"), requireCsrf: true, capability: PlatformCapabilities.TenantsWrite, auditAction: "tenant.grace"))
        .Post("/api/v1/ops/tenants/:tenant/restrict", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "restrict"), requireCsrf: true, capability: PlatformCapabilities.TenantsWrite, auditAction: "tenant.restrict"))
        .Post("/api/v1/ops/tenants/:tenant/suspend", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "suspend"), requireCsrf: true, capability: PlatformCapabilities.LifecycleOwner, auditAction: "tenant.suspend"))
        .Post("/api/v1/ops/tenants/:tenant/resume", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "resume"), requireCsrf: true, capability: PlatformCapabilities.LifecycleOwner, auditAction: "tenant.resume"))
        .Post("/api/v1/ops/tenants/:tenant/cancel", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "cancel"), requireCsrf: true, capability: PlatformCapabilities.LifecycleOwner, auditAction: "tenant.cancel"))
        .Post("/api/v1/ops/tenants/:tenant/close", ctx => GuardedOpsAsync(ctx, () => PlatformTenantLifecycleAsync(ctx, "close"), requireCsrf: true, capability: PlatformCapabilities.LifecycleOwner, auditAction: "tenant.close"))
        .Put("/api/v1/ops/tenants/:tenant", ctx => GuardedOpsAsync(ctx, () => PlatformTenantUpdateAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.TenantsWrite, auditAction: "tenant.edit"))
        .Post("/api/v1/ops/backup/:tenant/import", ctx => GuardedOpsAsync(ctx, () => ImportTenantAsync(ctx), requireCsrf: true, capability: PlatformCapabilities.Backup, auditAction: "backup.import"))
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
            if (IsMaintenanceGuarded(request) && await PlatformMaintenanceActiveAsync(env))
            {
                // Maintenance refuses shop writes and new shops; reads and the
                // platform's own ops routes stay open so the operator can lift it
                // (CHIGA-D-138).
                response = CfResponse.Json(
                    new ApiError("Platform · maintenance"),
                    WorkerJsonContext.Default.ApiError,
                    503);
            }
            else if (IsShellRequest(request))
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
            // An unreadable reminder is still accepted: a login that exists
            // and has no verified address answers the same way as an unknown
            // one (CHIGA-D-132).
        }
        if (delivery?.Mail is not null)
        {
            // A code that could not be sent is refused — the caller must not
            // wait for a mail the provider never accepted.
            var sent = await Mailer.SendAsync(ctx.Env, delivery.Mail);
            if (!sent)
            {
                return AccessMailRefuse(502, "Mail · not sent");
            }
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
            AccessMail.Test(to, settings.From));
        if (!sent)
        {
            return PlatformRefuse(502, "Mail · not sent");
        }
        return CfResponse.Json(
            new MailTestResponse(to, settings.Mode, true),
            WorkerJsonContext.Default.MailTestResponse);
    }

    // Platform settings and named operators (CHIGA-D-138).
    private static async Task<PlatformSettingsRecord> ReadPlatformSettingsAsync(CfEnv env)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(PlatformSettingsKey, null);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var record = JsonSerializer.Deserialize(
                    raw, WorkerJsonContext.Default.PlatformSettingsRecord);
                if (record is not null)
                {
                    return NormalizePlatformSettings(record);
                }
            }
        }
        catch
        {
            // An unreadable record reads as the defaults.
        }
        return new PlatformSettingsRecord();
    }

    private static PlatformSettingsRecord NormalizePlatformSettings(PlatformSettingsRecord record)
    {
        var mode = (record.OnboardingMode ?? string.Empty).Trim().ToLowerInvariant();
        record.OnboardingMode = mode is "open" or "invite" or "closed" ? mode : "open";
        record.InviteCode = (record.InviteCode ?? string.Empty).Trim();
        if (record.Plans is null || record.Plans.Count == 0)
        {
            record.Plans = new List<string> { "standard", "pro" };
        }
        record.DefaultPlan = string.IsNullOrWhiteSpace(record.DefaultPlan)
            ? "standard"
            : record.DefaultPlan.Trim();
        record.MaintenanceNotice = (record.MaintenanceNotice ?? string.Empty).Trim();
        record.Announcement = (record.Announcement ?? string.Empty).Trim();
        record.TlsHost = (record.TlsHost ?? string.Empty).Trim();
        record.TlsExpiresOn = (record.TlsExpiresOn ?? string.Empty).Trim();
        record.UpdatedAt ??= string.Empty;
        record.UpdatedBy ??= string.Empty;
        return record;
    }

    private static PlatformSettingsResponse ToPlatformSettingsResponse(PlatformSettingsRecord record)
        => new(
            record.OnboardingMode,
            record.InviteCode,
            record.DefaultPlan,
            record.Plans,
            record.Maintenance,
            record.MaintenanceNotice,
            record.Announcement,
            record.TlsHost,
            record.TlsExpiresOn,
            record.UpdatedAt,
            record.UpdatedBy);

    private static async Task<CfResponse> ServeOpsSettingsAsync(CfRouteContext ctx)
    {
        var record = await ReadPlatformSettingsAsync(ctx.Env);
        return CfResponse.Json(
            ToPlatformSettingsResponse(record),
            WorkerJsonContext.Default.PlatformSettingsResponse);
    }

    private static async Task<CfResponse> SaveOpsSettingsAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformSettingsRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body, WorkerJsonContext.Default.PlatformSettingsRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Settings · unreadable");
        }
        var record = await ReadPlatformSettingsAsync(ctx.Env);
        if (payload?.OnboardingMode is not null)
        {
            var mode = payload.OnboardingMode.Trim().ToLowerInvariant();
            if (mode is not ("open" or "invite" or "closed"))
            {
                return PlatformRefuse(422, "Settings · onboarding mode invalid");
            }
            record.OnboardingMode = mode;
        }
        if (payload?.InviteCode is not null)
        {
            var code = payload.InviteCode.Trim();
            if (code.Length > 64 || code.Any(char.IsWhiteSpace))
            {
                return PlatformRefuse(422, "Settings · invite code invalid");
            }
            record.InviteCode = code;
        }
        if (payload?.Plans is not null)
        {
            var plans = new List<string>();
            foreach (var item in payload.Plans)
            {
                var plan = (item ?? string.Empty).Trim().ToLowerInvariant();
                if (plan.Length == 0 || plan.Length > 64 || plan.Any(char.IsWhiteSpace))
                {
                    return PlatformRefuse(422, "Settings · plans invalid");
                }
                if (!plans.Contains(plan, StringComparer.Ordinal))
                {
                    plans.Add(plan);
                }
            }
            if (plans.Count == 0 || plans.Count > 12)
            {
                return PlatformRefuse(422, "Settings · plans invalid");
            }
            record.Plans = plans;
        }
        if (payload?.DefaultPlan is not null)
        {
            var plan = payload.DefaultPlan.Trim().ToLowerInvariant();
            if (plan.Length == 0 || plan.Length > 64 || plan.Any(char.IsWhiteSpace))
            {
                return PlatformRefuse(422, "Settings · plan invalid");
            }
            if (!record.Plans.Contains(plan, StringComparer.Ordinal))
            {
                return PlatformRefuse(422, "Settings · plan invalid");
            }
            record.DefaultPlan = plan;
        }
        if (!record.Plans.Contains(record.DefaultPlan, StringComparer.Ordinal))
        {
            return PlatformRefuse(422, "Settings · plan invalid");
        }
        if (record.OnboardingMode == "invite" && record.InviteCode.Length == 0)
        {
            return PlatformRefuse(422, "Settings · invite code invalid");
        }
        if (payload?.Maintenance is not null)
        {
            record.Maintenance = payload.Maintenance.Value;
        }
        if (payload?.MaintenanceNotice is not null)
        {
            var notice = payload.MaintenanceNotice.Trim();
            if (notice.Length > 200 || notice.Contains('\n') || notice.Contains('\r'))
            {
                return PlatformRefuse(422, "Settings · notice invalid");
            }
            record.MaintenanceNotice = notice;
        }
        if (payload?.Announcement is not null)
        {
            var notice = payload.Announcement.Trim();
            if (notice.Length > 200 || notice.Contains('\n') || notice.Contains('\r'))
            {
                return PlatformRefuse(422, "Settings · notice invalid");
            }
            record.Announcement = notice;
        }
        if (payload?.TlsHost is not null)
        {
            var host = payload.TlsHost.Trim().ToLowerInvariant();
            if (host.Length > 200 || host.Any(char.IsWhiteSpace))
            {
                return PlatformRefuse(422, "Settings · host invalid");
            }
            record.TlsHost = host;
        }
        if (payload?.TlsExpiresOn is not null)
        {
            var date = payload.TlsExpiresOn.Trim();
            if (date.Length > 0
                && !DateOnly.TryParseExact(
                    date,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _))
            {
                return PlatformRefuse(422, "Settings · date invalid");
            }
            record.TlsExpiresOn = date;
        }
        record.UpdatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        record.UpdatedBy = session.Login;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            await kv.PutAsync(
                PlatformSettingsKey,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.PlatformSettingsRecord));
        }
        catch
        {
            return PlatformRefuse(503, "Settings · not saved");
        }
        return CfResponse.Json(
            ToPlatformSettingsResponse(record),
            WorkerJsonContext.Default.PlatformSettingsResponse);
    }

    private static async Task<CfResponse> ServeOnboardingPolicyAsync(CfRouteContext ctx)
    {
        var record = await ReadPlatformSettingsAsync(ctx.Env);
        var mode = record.OnboardingMode;
        return CfResponse.Json(
            new OnboardingPolicyResponse(mode, mode == "invite"),
            WorkerJsonContext.Default.OnboardingPolicyResponse);
    }

    private static async Task<CfResponse> ServePlatformNoticeAsync(CfRouteContext ctx)
    {
        var record = await ReadPlatformSettingsAsync(ctx.Env);
        return CfResponse.Json(
            new PlatformNoticeResponse(record.Maintenance, record.MaintenanceNotice, record.Announcement),
            WorkerJsonContext.Default.PlatformNoticeResponse);
    }

    private static async Task<CfResponse> ServeOpsOperatorsAsync(CfRouteContext ctx)
    {
        var records = await ListPlatformOperatorRecordsAsync(ctx.Env);
        var rows = records
            .OrderBy(record => record.Login, StringComparer.Ordinal)
            .Select(record => new PlatformOperatorRow(
                record.Login,
                record.Name,
                PlatformRoles.Normalize(record.Role),
                record.Active,
                record.CreatedAt,
                record.UpdatedAt,
                record.UpdatedBy))
            .ToList();
        var environmentOperator = !string.IsNullOrWhiteSpace(ctx.Env.TryGetVar(PlatformLoginVar));
        return CfResponse.Json(
            new PlatformOperatorListResponse(rows.Count, environmentOperator, rows),
            WorkerJsonContext.Default.PlatformOperatorListResponse);
    }

    private static async Task<CfResponse> CreateOpsOperatorAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformOperatorRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body, WorkerJsonContext.Default.PlatformOperatorRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Operator · unreadable");
        }
        var login = (payload?.Login ?? string.Empty).Trim().ToLowerInvariant();
        if (login.Length == 0)
        {
            return PlatformRefuse(422, "Operator · login required");
        }
        if (!IsValidOperatorLogin(login))
        {
            return PlatformRefuse(422, "Operator · login invalid");
        }
        var name = (payload?.Name ?? string.Empty).Trim();
        if (name.Length == 0 || name.Length > 80)
        {
            return PlatformRefuse(422, "Operator · name required");
        }
        var prehash = (payload?.Prehash ?? string.Empty).Trim();
        if (!AccessCrypto.IsPrehashShaped(prehash))
        {
            return PlatformRefuse(422, "Operator · password required");
        }
        if (await FindPlatformOperatorAsync(ctx.Env, login) is not null)
        {
            return PlatformRefuse(409, "Operator · exists");
        }
        var role = PlatformRoles.Owner;
        if (!string.IsNullOrWhiteSpace(payload?.Role))
        {
            var requestedRole = payload!.Role!.Trim().ToLowerInvariant();
            if (!PlatformRoles.IsRole(requestedRole))
            {
                return PlatformRefuse(422, "Operator · role invalid");
            }
            role = requestedRole;
        }
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var record = new PlatformOperatorRecord
        {
            Login = login,
            Name = name,
            Hash = AccessCrypto.HashPrehash(prehash),
            Active = true,
            Role = role,
            CreatedAt = now,
            UpdatedAt = now,
            UpdatedBy = session.Login,
        };
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            await kv.PutAsync(
                PlatformOperatorPrefix + login,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.PlatformOperatorRecord));
        }
        catch
        {
            return PlatformRefuse(503, "Operator · not saved");
        }
        var row = new PlatformOperatorRow(
            record.Login,
            record.Name,
            PlatformRoles.Normalize(record.Role),
            record.Active,
            record.CreatedAt,
            record.UpdatedAt,
            record.UpdatedBy);
        return CfResponse.Json(row, WorkerJsonContext.Default.PlatformOperatorRow, 201);
    }

    private static async Task<CfResponse> UpdateOpsOperatorAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var rawLogin = ctx.GetRequiredParam("login") ?? string.Empty;
        var login = Uri.UnescapeDataString(rawLogin).Trim().ToLowerInvariant();
        var record = login.Length == 0 ? null : await FindPlatformOperatorAsync(ctx.Env, login);
        if (record is null)
        {
            return PlatformRefuse(404, "Operator · not found");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformOperatorRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body, WorkerJsonContext.Default.PlatformOperatorRequest);
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Operator · unreadable");
        }
        var revoke = false;
        if (payload?.Name is not null)
        {
            var name = payload.Name.Trim();
            if (name.Length == 0 || name.Length > 80)
            {
                return PlatformRefuse(422, "Operator · name required");
            }
            record.Name = name;
        }
        if (payload?.Prehash is not null && payload.Prehash.Trim().Length > 0)
        {
            var prehash = payload.Prehash.Trim();
            if (!AccessCrypto.IsPrehashShaped(prehash))
            {
                return PlatformRefuse(422, "Operator · password required");
            }
            record.Hash = AccessCrypto.HashPrehash(prehash);
            revoke = true;
        }
        if (payload?.Role is not null)
        {
            var requestedRole = payload.Role.Trim().ToLowerInvariant();
            if (!PlatformRoles.IsRole(requestedRole))
            {
                return PlatformRefuse(422, "Operator · role invalid");
            }
            var previousRole = PlatformRoles.Normalize(record.Role);
            if (!string.Equals(previousRole, requestedRole, StringComparison.Ordinal))
            {
                if (string.Equals(previousRole, PlatformRoles.Owner, StringComparison.Ordinal) && record.Active)
                {
                    var others = (await ListPlatformOperatorRecordsAsync(ctx.Env))
                        .Where(item => item.Active
                            && !string.Equals(item.Login, record.Login, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    var envOperator = !string.IsNullOrWhiteSpace(ctx.Env.TryGetVar(PlatformLoginVar));
                    if (!others.Any(item => string.Equals(
                            PlatformRoles.Normalize(item.Role), PlatformRoles.Owner, StringComparison.Ordinal))
                        && !envOperator)
                    {
                        return PlatformRefuse(422, "Operator · last owner");
                    }
                }
                record.Role = requestedRole;
                revoke = true;
            }
            else
            {
                record.Role = requestedRole;
            }
        }
        if (payload?.Active is not null && payload.Active.Value != record.Active)
        {
            if (!payload.Active.Value)
            {
                var others = (await ListPlatformOperatorRecordsAsync(ctx.Env))
                    .Where(item => item.Active
                        && !string.Equals(item.Login, record.Login, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var envOperator = !string.IsNullOrWhiteSpace(ctx.Env.TryGetVar(PlatformLoginVar));
                if (others.Count == 0 && !envOperator)
                {
                    return PlatformRefuse(422, "Operator · last one");
                }
                if (string.Equals(PlatformRoles.Normalize(record.Role), PlatformRoles.Owner, StringComparison.Ordinal)
                    && !others.Any(item => string.Equals(
                        PlatformRoles.Normalize(item.Role), PlatformRoles.Owner, StringComparison.Ordinal))
                    && !envOperator)
                {
                    return PlatformRefuse(422, "Operator · last owner");
                }
                revoke = true;
            }
            record.Active = payload.Active.Value;
        }
        record.UpdatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        record.UpdatedBy = session.Login;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            await kv.PutAsync(
                PlatformOperatorPrefix + record.Login,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.PlatformOperatorRecord));
        }
        catch
        {
            return PlatformRefuse(503, "Operator · not saved");
        }
        if (revoke)
        {
            await RevokePlatformSessionsAsync(ctx.Env, record.Login);
        }
        var row = new PlatformOperatorRow(
            record.Login,
            record.Name,
            PlatformRoles.Normalize(record.Role),
            record.Active,
            record.CreatedAt,
            record.UpdatedAt,
            record.UpdatedBy);
        return CfResponse.Json(row, WorkerJsonContext.Default.PlatformOperatorRow);
    }

    private static bool IsValidOperatorLogin(string login)
    {
        if (login.Length < 3 || login.Length > 80 || !login.Contains('@'))
        {
            return false;
        }
        foreach (var c in login)
        {
            if (!(char.IsLetterOrDigit(c) || c is '@' or '.' or '_' or '-' or '+'))
            {
                return false;
            }
        }
        return true;
    }

    private static async Task<PlatformOperatorRecord?> FindPlatformOperatorAsync(CfEnv env, string loginKey)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(PlatformOperatorPrefix + loginKey, null);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }
            return JsonSerializer.Deserialize(raw, WorkerJsonContext.Default.PlatformOperatorRecord);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<List<PlatformOperatorRecord>> ListPlatformOperatorRecordsAsync(CfEnv env)
    {
        var records = new List<PlatformOperatorRecord>();
        try
        {
            using var kv = env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(PlatformOperatorPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    var raw = await kv.GetTextAsync(key.Name, null);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }
                    var record = JsonSerializer.Deserialize(
                        raw, WorkerJsonContext.Default.PlatformOperatorRecord);
                    if (record is not null)
                    {
                        records.Add(record);
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            // An unreadable operator list returns what could be read.
        }
        return records;
    }

    private static async Task<int> PlatformOperatorCountAsync(CfEnv env)
        => (await ListPlatformOperatorRecordsAsync(env)).Count;

    private static async Task RevokePlatformSessionsAsync(CfEnv env, string? login)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(PlatformSessionPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    if (login is null)
                    {
                        await kv.DeleteAsync(key.Name);
                        continue;
                    }
                    var raw = await kv.GetTextAsync(key.Name, null);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }
                    var record = JsonSerializer.Deserialize(
                        raw, WorkerJsonContext.Default.PlatformSessionRecord);
                    if (record is not null
                        && string.Equals(record.Login, login, StringComparison.OrdinalIgnoreCase))
                    {
                        await kv.DeleteAsync(key.Name);
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            // A missed revoke still expires at the session end.
        }
    }

    private static bool IsMaintenanceGuarded(CfRequest request)
    {
        var method = request.Method;
        if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        var path = request.Path;
        return path.StartsWith("/api/v1/tenants/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/api/v1/public/onboarding", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> PlatformMaintenanceActiveAsync(CfEnv env)
        => (await ReadPlatformSettingsAsync(env)).Maintenance;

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

        var settings = await ReadPlatformSettingsAsync(ctx.Env);
        if (settings.OnboardingMode == "closed")
        {
            return RefuseSetup(403, "Shop · onboarding closed");
        }
        if (settings.OnboardingMode == "invite"
            && !string.Equals(
                (request?.InviteCode ?? string.Empty).Trim(),
                settings.InviteCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return RefuseSetup(422, "Shop · invite code invalid");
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
        var (emailRefused, consumedEmail) = await ConsumeOnboardingEmailCodeAsync(
            ctx.Env,
            plan.OwnerEmail,
            request?.EmailCode);
        if (emailRefused is not null)
        {
            return emailRefused;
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
            var openedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            var ownerName = string.Join(
                " ",
                new[] { plan.OwnerFirstName, plan.OwnerLastName }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
            await RegisterTenantAsync(ctx.Env, plan.ShopCode, new TenantRegistryRecord
            {
                Name = plan.ShopName,
                Plan = "standard",
                UpdatedAt = openedAt,
                Lifecycle = TenantLifecycle.Active,
                LifecycleSince = openedAt,
                CreatedAt = openedAt,
                OwnerName = ownerName,
                OwnerEmail = plan.OwnerEmail,
            });
            await ClearSignupAttemptAsync(ctx.Env, plan.OwnerEmail);
            var defaultPlan = settings.DefaultPlan.Trim();
            if (defaultPlan.Length > 0
                && !string.Equals(defaultPlan, "standard", StringComparison.OrdinalIgnoreCase))
            {
                var update = new TenantAdminUpdateRequest
                {
                    Plan = defaultPlan,
                    Actor = "Platform onboarding",
                };
                using var updated = await TenantAdminRequestAsync(
                    ctx,
                    plan.ShopCode,
                    "PUT",
                    JsonSerializer.Serialize(update, TenantJsonContext.Default.TenantAdminUpdateRequest),
                    "Platform onboarding");
                if (updated.Status == 200)
                {
                    await RefreshTenantRegistryAsync(
                        ctx.Env,
                        plan.ShopCode,
                        await updated.TextAsync(),
                        "Platform onboarding");
                }
            }
        }
        else
        {
            // A refused shop hands the code back so the owner can correct the
            // form without asking for a new email.
            await RestoreOnboardingEmailAsync(ctx.Env, plan.OwnerEmail, consumedEmail);
        }
        return response;
    }

    // Sign-up email confirmation (CHIGA-D-140): the public wizard asks for a
    // code before the shop opens. The pending code lives in OPS KV keyed by
    // the hash of the normalized address; only the code hash is stored, sends
    // are capped per address like a tenant email code, and the code is spent
    // once when the shop is created.
    private static string OnboardingEmailKey(string email)
        => OnboardingEmailPrefix + AccessCrypto.HashToken(email);

    private static string HashOnboardingEmailCode(string email, string code)
        => AccessCrypto.HashToken("onboarding:" + email + ":" + code);

    private static async Task<CfResponse> SendOnboardingEmailAsync(CfRouteContext ctx)
    {
        if (!await Mailer.ReadyAsync(ctx.Env))
        {
            return RefuseSetup(503, "Mail · not available");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        OnboardingEmailRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(
                body,
                ConfigurationJsonContext.Default.OnboardingEmailRequest);
        }
        catch (JsonException)
        {
            return RefuseSetup(400, "Setup · unreadable");
        }
        var email = AccessStore.NormalizeEmail(request?.Email);
        if (email is null)
        {
            return RefuseSetup(422, "Email · invalid");
        }
        var key = OnboardingEmailKey(email);
        string? previousRaw = null;
        OnboardingEmailRecord record = new() { Email = email };
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            previousRaw = await kv.GetTextAsync(key, null);
            if (!string.IsNullOrWhiteSpace(previousRaw))
            {
                var stored = JsonSerializer.Deserialize(
                    previousRaw,
                    WorkerJsonContext.Default.OnboardingEmailRecord);
                if (stored is not null)
                {
                    record = stored;
                }
            }
        }
        catch
        {
            // An unreadable record starts a fresh one; the put below decides.
        }
        var now = DateTimeOffset.UtcNow;
        var windowStart = DateTimeOffset.TryParse(
            record.WindowStart,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsedWindow)
            ? parsedWindow
            : (DateTimeOffset?)null;
        if (windowStart is null || now - windowStart.Value >= TimeSpan.FromHours(1))
        {
            windowStart = now;
            record.SentCount = 0;
        }
        if (record.SentCount >= AccessStore.MaxCodesPerWindow)
        {
            return RefuseSetup(429, "Email · too many codes");
        }
        var code = AccessCrypto.NewNumericCode(AccessStore.EmailCodeLength);
        record.Email = email;
        record.CodeHash = HashOnboardingEmailCode(email, code);
        record.ExpiresAt = (now + AccessStore.CodeLifetime).ToString("O", CultureInfo.InvariantCulture);
        record.Attempts = 0;
        record.WindowStart = windowStart.Value.ToString("O", CultureInfo.InvariantCulture);
        record.SentCount += 1;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            await kv.PutAsync(
                key,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.OnboardingEmailRecord),
                new CfKvPutOptions { ExpirationTtl = OnboardingEmailTtlSeconds });
        }
        catch
        {
            return RefuseSetup(503, "Email · not saved");
        }
        var sent = await Mailer.SendAsync(
            ctx.Env,
            AccessMail.Verify(request?.ShopName ?? string.Empty, email, code));
        if (!sent)
        {
            try
            {
                using var kv = ctx.Env.GetKv(OpsBinding);
                if (previousRaw is null)
                {
                    await kv.DeleteAsync(key);
                }
                else
                {
                    await kv.PutAsync(
                        key,
                        previousRaw,
                        new CfKvPutOptions { ExpirationTtl = OnboardingEmailTtlSeconds });
                }
            }
            catch
            {
                // The pending code expires on its own.
            }
            return RefuseSetup(502, "Mail · not sent");
        }
        await RecordSignupAttemptAsync(ctx.Env, email, request?.ShopName);
        return CfResponse.Json(
            new OnboardingEmailResponse(
                email,
                AccessStore.MaskEmail(email),
                (int)AccessStore.CodeLifetime.TotalMinutes),
            ConfigurationJsonContext.Default.OnboardingEmailResponse);
    }

    private static async Task<(CfResponse? Refused, string? Consumed)> ConsumeOnboardingEmailCodeAsync(
        CfEnv env,
        string email,
        string? code)
    {
        var supplied = (code ?? string.Empty).Trim();
        if (supplied.Length == 0)
        {
            return (RefuseSetup(422, "Email code · required"), null);
        }
        var key = OnboardingEmailKey(email);
        string? raw = null;
        OnboardingEmailRecord? record = null;
        try
        {
            using var kv = env.GetKv(OpsBinding);
            raw = await kv.GetTextAsync(key, null);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                record = JsonSerializer.Deserialize(
                    raw,
                    WorkerJsonContext.Default.OnboardingEmailRecord);
            }
        }
        catch
        {
            record = null;
        }
        if (record is null
            || string.IsNullOrEmpty(record.CodeHash)
            || string.IsNullOrEmpty(record.ExpiresAt))
        {
            return (RefuseSetup(422, "Email code · invalid"), null);
        }
        if (!DateTimeOffset.TryParse(
                record.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expires)
            || DateTimeOffset.UtcNow >= expires)
        {
            return (RefuseSetup(422, "Email code · expired"), null);
        }
        if (!AccessCrypto.FixedTimeEquals(
                HashOnboardingEmailCode(email, supplied),
                record.CodeHash))
        {
            record.Attempts += 1;
            try
            {
                using var kv = env.GetKv(OpsBinding);
                if (record.Attempts >= AccessStore.MaxCodeAttempts)
                {
                    await kv.DeleteAsync(key);
                }
                else
                {
                    await kv.PutAsync(
                        key,
                        JsonSerializer.Serialize(record, WorkerJsonContext.Default.OnboardingEmailRecord),
                        new CfKvPutOptions { ExpirationTtl = OnboardingEmailTtlSeconds });
                }
            }
            catch
            {
                // The stored hash and expiry still refuse a wrong code.
            }
            return (RefuseSetup(422, "Email code · invalid"), null);
        }
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.DeleteAsync(key);
        }
        catch
        {
            return (RefuseSetup(503, "Email code · not saved"), null);
        }
        return (null, raw);
    }

    private static async Task RestoreOnboardingEmailAsync(CfEnv env, string email, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.PutAsync(
                OnboardingEmailKey(email),
                raw,
                new CfKvPutOptions { ExpirationTtl = OnboardingEmailTtlSeconds });
        }
        catch
        {
            // The code expires on its own; a failed hand-back costs one resend.
        }
    }

    // Abandoned sign-up attempts (CHIGA-D-142): a code that was mailed but no
    // shop opened is kept for 30 days so the platform can follow up once a
    // day. The record is removed the moment the shop opens.
    private static string SignupAttemptKey(string email)
        => SignupAttemptPrefix + AccessCrypto.HashToken(email);

    private static async Task RecordSignupAttemptAsync(CfEnv env, string email, string? shopName)
    {
        try
        {
            var key = SignupAttemptKey(email);
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(key, null);
            SignupAttemptRecord? existing = null;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                existing = JsonSerializer.Deserialize(
                    raw, WorkerJsonContext.Default.SignupAttemptRecord);
            }
            var record = SignupAttempts.Touch(existing, email, shopName, DateTimeOffset.UtcNow);
            await kv.PutAsync(
                key,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.SignupAttemptRecord),
                new CfKvPutOptions { ExpirationTtl = SignupAttemptTtlSeconds });
        }
        catch
        {
            // A sign-up never fails because its attempt record could not be written.
        }
    }

    private static async Task ClearSignupAttemptAsync(CfEnv env, string email)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.DeleteAsync(SignupAttemptKey(email));
        }
        catch
        {
            // The attempt record expires on its own.
        }
    }

    private static SignupAttemptRow ToSignupAttemptRow(
        string id,
        SignupAttemptRecord record,
        DateTimeOffset now)
        => new(
            id,
            AccessStore.MaskEmail(record.Email),
            record.ShopName ?? string.Empty,
            SignupAttempts.StateLabel(record, now),
            record.FirstSeenAt ?? string.Empty,
            record.LastCodeAt ?? string.Empty,
            record.CodeSends,
            record.LastFollowUpAt ?? string.Empty,
            record.FollowUpCount,
            SignupAttempts.CanFollowUp(record, now));

    private static async Task<CfResponse> ServeOpsSignupAttemptsAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var attempts = new List<SignupAttemptRow>();
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(SignupAttemptPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    var name = key.Name;
                    if (!name.StartsWith(SignupAttemptPrefix, StringComparison.Ordinal)
                        || name.Length <= SignupAttemptPrefix.Length)
                    {
                        continue;
                    }
                    var raw = await kv.GetTextAsync(name, null);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }
                    try
                    {
                        var record = JsonSerializer.Deserialize(
                            raw, WorkerJsonContext.Default.SignupAttemptRecord);
                        if (record is not null && !string.IsNullOrWhiteSpace(record.Email))
                        {
                            attempts.Add(ToSignupAttemptRow(
                                name[SignupAttemptPrefix.Length..], record, now));
                        }
                    }
                    catch (JsonException)
                    {
                        // A torn attempt record is skipped; the rest of the list stays usable.
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            return PlatformRefuse(503, "Attempts · unreadable");
        }
        attempts.Sort((left, right) => string.CompareOrdinal(right.LastCodeAt, left.LastCodeAt));
        return CfResponse.Json(
            new SignupAttemptListResponse(attempts.Count, attempts),
            WorkerJsonContext.Default.SignupAttemptListResponse);
    }

    private static async Task<CfResponse> SendOpsSignupFollowUpAsync(CfRouteContext ctx)
    {
        var id = (ctx.GetRequiredParam("id") ?? string.Empty).Trim();
        if (id.Length == 0 || id.Length > 128)
        {
            return PlatformRefuse(404, "Attempt · not found");
        }
        SignupAttemptRecord? record = null;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(SignupAttemptPrefix + id, null);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                record = JsonSerializer.Deserialize(
                    raw, WorkerJsonContext.Default.SignupAttemptRecord);
            }
        }
        catch
        {
            record = null;
        }
        if (record is null || string.IsNullOrWhiteSpace(record.Email))
        {
            return PlatformRefuse(404, "Attempt · not found");
        }
        var now = DateTimeOffset.UtcNow;
        if (!SignupAttempts.CanFollowUp(record, now))
        {
            return PlatformRefuse(409, "Attempt · followed up");
        }
        if (!await Mailer.ReadyAsync(ctx.Env))
        {
            return PlatformRefuse(503, "Mail · not available");
        }
        var sent = await Mailer.SendAsync(
            ctx.Env,
            AccessMail.SetupFollowUp(record.ShopName, record.Email));
        if (!sent)
        {
            return PlatformRefuse(502, "Mail · not sent");
        }
        record.LastFollowUpAt = now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        record.FollowUpCount += 1;
        try
        {
            using var kv = ctx.Env.GetKv(OpsBinding);
            await kv.PutAsync(
                SignupAttemptPrefix + id,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.SignupAttemptRecord),
                new CfKvPutOptions { ExpirationTtl = SignupAttemptTtlSeconds });
        }
        catch
        {
            return PlatformRefuse(503, "Attempt · not saved");
        }
        return CfResponse.Json(
            ToSignupAttemptRow(id, record, now),
            WorkerJsonContext.Default.SignupAttemptRow);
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
                // CHIGA-D-152: a platform edit, suspend or resume wrote the
                // registry record and queued this message; the store applies
                // the record's pending change. The message carries no payload
                // of its own: whatever the registry holds now is the truth,
                // so an older message can never overwrite a newer edit.
                if (string.Equals(envelope.Kind, TenantAdminSyncKind, StringComparison.Ordinal))
                {
                    if (await SyncTenantAdminAsync(env, envelope.Tenant))
                    {
                        message.Ack();
                    }
                    else
                    {
                        message.Retry();
                    }
                    continue;
                }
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

    private static string TenantRegistryKey(string tenant)
        => OpsTenantPrefix + tenant.Trim().ToLowerInvariant();

    private static string TelemetrySnapshotKey(string tenant)
        => "ops/telemetry/" + tenant.Trim().ToLowerInvariant() + ".json";

    private static TenantRegistryRecord ToRegistryRecord(TenantAdminResponse admin, string updatedBy = "")
        => new()
        {
            Name = admin.Name,
            Plan = admin.Plan,
            Suspended = admin.Suspended,
            SuspendedReason = admin.SuspendedReason,
            SuspendedAt = admin.SuspendedAt,
            SuspendedBy = admin.SuspendedBy,
            UpdatedAt = admin.UpdatedAt,
            UpdatedBy = updatedBy,
            Lifecycle = admin.Lifecycle,
            LifecycleSince = admin.LifecycleSince,
            LifecycleReason = admin.LifecycleReason,
            LifecycleInvoice = admin.LifecycleInvoice,
            GraceEndsOn = admin.GraceEndsOn,
            CloseOn = admin.CloseOn,
            CreatedAt = admin.CreatedAt,
            OwnerName = admin.OwnerName,
            OwnerEmail = admin.OwnerEmail,
        };

    // The registry record is the platform's read model; rows saved before
    // CHIGA-D-156 have no lifecycle and read from the suspension flag.
    private static string RegistryLifecycle(TenantRegistryRecord? record)
    {
        if (record is null)
        {
            return TenantLifecycle.Active;
        }
        if (!string.IsNullOrWhiteSpace(record.Lifecycle))
        {
            return TenantLifecycle.Normalize(record.Lifecycle);
        }
        return record.Suspended ? TenantLifecycle.Suspended : TenantLifecycle.Active;
    }

    private static TenantAdminResponse ToAdminResponse(string tenant, TenantRegistryRecord? record)
    {
        var lifecycle = RegistryLifecycle(record);
        return new TenantAdminResponse(
            tenant,
            string.IsNullOrWhiteSpace(record?.Name) ? tenant : record!.Name,
            string.IsNullOrWhiteSpace(record?.Plan) ? "standard" : record!.Plan,
            string.Equals(lifecycle, TenantLifecycle.Suspended, StringComparison.Ordinal),
            record?.SuspendedReason,
            record?.SuspendedAt,
            record?.SuspendedBy,
            record?.UpdatedAt ?? string.Empty,
            lifecycle,
            TenantLifecycle.Label(lifecycle),
            record?.LifecycleSince ?? string.Empty,
            record?.LifecycleReason ?? string.Empty,
            record?.LifecycleInvoice ?? string.Empty,
            record?.GraceEndsOn ?? string.Empty,
            record?.CloseOn ?? string.Empty,
            record?.CreatedAt ?? string.Empty,
            record?.OwnerName ?? string.Empty,
            record?.OwnerEmail ?? string.Empty);
    }

    private static PlatformTenantRow ToTenantRow(string tenant, TenantRegistryRecord? record)
    {
        var admin = ToAdminResponse(tenant, record);
        return new PlatformTenantRow(
            admin.Tenant,
            admin.Name,
            admin.Plan,
            admin.Suspended,
            admin.SuspendedReason,
            admin.SuspendedAt,
            admin.SuspendedBy,
            admin.UpdatedAt,
            admin.Lifecycle,
            admin.LifecycleLabel,
            admin.LifecycleSince,
            admin.LifecycleReason,
            admin.LifecycleInvoice,
            admin.GraceEndsOn,
            admin.CloseOn,
            admin.CreatedAt,
            admin.OwnerName,
            admin.OwnerEmail);
    }

    private static async Task<bool> RegisterTenantAsync(CfEnv env, string tenant, TenantRegistryRecord record)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.PutAsync(
                TenantRegistryKey(tenant),
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.TenantRegistryRecord));
            return true;
        }
        catch
        {
            // The shop is already committed; a registry miss is retried by the
            // next onboarding or the platform refresh.
            return false;
        }
    }

    private static async Task<bool> RefreshTenantRegistryAsync(CfEnv env, string tenant, string adminJson, string updatedBy = "")
    {
        TenantAdminResponse? admin;
        try
        {
            admin = JsonSerializer.Deserialize(adminJson, TenantJsonContext.Default.TenantAdminResponse);
        }
        catch (JsonException)
        {
            return false;
        }
        return admin is not null && await RegisterTenantAsync(env, tenant, ToRegistryRecord(admin, updatedBy));
    }

    // CHIGA-D-152: the pending queue sync is stored on the registry record as
    // the serialized TenantAdminUpdateRequest holding only the fields the
    // platform changed. Merging a newer edit over an older pending one keeps
    // both changes until the tenant store has taken them.
    private static TenantAdminUpdateRequest ParsePendingSync(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new TenantAdminUpdateRequest();
        }
        try
        {
            return JsonSerializer.Deserialize(raw, TenantJsonContext.Default.TenantAdminUpdateRequest)
                ?? new TenantAdminUpdateRequest();
        }
        catch (JsonException)
        {
            return new TenantAdminUpdateRequest();
        }
    }

    // The same refusals TenantStore.UpdateAdmin throws, checked in the Worker
    // before the registry write so a refused edit answers the operator even
    // when the tenant store is out of reach.
    private static (int Status, string State)? ValidateAdminUpdate(TenantAdminUpdateRequest payload)
    {
        if (payload.Name is not null)
        {
            var name = payload.Name.Trim();
            if (name.Length == 0 || name.Length > 160)
            {
                return (422, "Tenant · name invalid");
            }
        }
        if (payload.Plan is not null)
        {
            var plan = payload.Plan.Trim();
            if (plan.Length == 0 || plan.Length > 64)
            {
                return (422, "Tenant · plan invalid");
            }
        }
        if (payload.Suspended is true && (payload.Reason ?? string.Empty).Trim().Length > 500)
        {
            return (422, "Tenant · reason too long");
        }
        return null;
    }

    private static TenantRegistryRecord BuildRegistryUpdate(
        TenantRegistryRecord? record,
        TenantAdminUpdateRequest payload,
        string actor,
        string now)
    {
        var next = new TenantRegistryRecord
        {
            Name = record?.Name ?? string.Empty,
            Plan = record?.Plan ?? string.Empty,
            Suspended = record?.Suspended ?? false,
            SuspendedReason = record?.SuspendedReason,
            SuspendedAt = record?.SuspendedAt,
            SuspendedBy = record?.SuspendedBy,
            Lifecycle = record?.Lifecycle ?? string.Empty,
            LifecycleSince = record?.LifecycleSince ?? string.Empty,
            LifecycleReason = record?.LifecycleReason ?? string.Empty,
            LifecycleInvoice = record?.LifecycleInvoice ?? string.Empty,
            GraceEndsOn = record?.GraceEndsOn ?? string.Empty,
            CloseOn = record?.CloseOn ?? string.Empty,
            CreatedAt = record?.CreatedAt ?? string.Empty,
            OwnerName = record?.OwnerName ?? string.Empty,
            OwnerEmail = record?.OwnerEmail ?? string.Empty,
        };
        var pending = ParsePendingSync(record?.PendingSync);
        if (payload.Name is not null)
        {
            next.Name = payload.Name.Trim();
            pending.Name = next.Name;
        }
        if (payload.Plan is not null)
        {
            next.Plan = payload.Plan.Trim();
            pending.Plan = next.Plan;
        }
        if (payload.Suspended is not null)
        {
            next.Suspended = payload.Suspended.Value;
            if (payload.Suspended.Value)
            {
                next.SuspendedReason = (payload.Reason ?? string.Empty).Trim();
                next.SuspendedAt = now;
                next.SuspendedBy = actor;
                pending.Reason = next.SuspendedReason;
            }
            else
            {
                next.SuspendedReason = string.Empty;
                next.SuspendedAt = string.Empty;
                next.SuspendedBy = actor;
                pending.Reason = null;
            }
            pending.Suspended = payload.Suspended.Value;
        }
        pending.Actor = actor;
        next.UpdatedAt = now;
        next.UpdatedBy = actor;
        next.PendingSync = JsonSerializer.Serialize(
            pending,
            TenantJsonContext.Default.TenantAdminUpdateRequest);
        return next;
    }

    // Applies the registry record's pending change to the tenant store through
    // the DO's own `/internal/platform/tenant` update (the same path a direct
    // platform edit always took, so the shop's audit trail is still written).
    // Returns true when nothing is pending or the store took the change.
    private static async Task<bool> SyncTenantAdminAsync(CfEnv env, string tenant)
    {
        var (registered, record) = await ReadTenantRegistryRecordAsync(env, tenant);
        if (!registered || record is null || string.IsNullOrWhiteSpace(record.PendingSync))
        {
            return true;
        }
        var pendingJson = record.PendingSync;
        var pending = ParsePendingSync(pendingJson);
        if (string.IsNullOrWhiteSpace(pending.Actor))
        {
            pending.Actor = "platform";
        }
        try
        {
            using var stub = env.GetDurableObject(TenantBinding).GetByName(tenant);
            var headers = new CfHeaders();
            headers.Set("content-type", "application/json");
            using var request = CfRequest.Create(
                "https://tenant.internal/internal/platform/tenant",
                "PUT",
                headers,
                JsonSerializer.Serialize(pending, TenantJsonContext.Default.TenantAdminUpdateRequest),
                null,
                null);
            using var response = await stub.FetchAsync(request);
            if (!response.Ok)
            {
                return false;
            }
            // Clear the pending change only while the record still carries the
            // same one; a newer edit keeps its own pending change and message.
            var (stillRegistered, current) = await ReadTenantRegistryRecordAsync(env, tenant);
            if (stillRegistered
                && current is not null
                && string.Equals(current.PendingSync, pendingJson, StringComparison.Ordinal))
            {
                current.PendingSync = null;
                await RegisterTenantAsync(env, tenant, current);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static TenantRegistryRecord? ParseRegistryRecord(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || !raw.TrimStart().StartsWith('{'))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(raw, WorkerJsonContext.Default.TenantRegistryRecord);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<(List<(string Tenant, TenantRegistryRecord? Record)> Entries, bool Ok)> ReadTenantRegistryAsync(CfEnv env)
    {
        var entries = new List<(string Tenant, TenantRegistryRecord? Record)>();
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
                    if (!name.StartsWith(OpsTenantPrefix, StringComparison.Ordinal)
                        || name.Length <= OpsTenantPrefix.Length)
                    {
                        continue;
                    }
                    string? raw = null;
                    try
                    {
                        raw = await kv.GetTextAsync(name, null);
                    }
                    catch
                    {
                        raw = null;
                    }
                    entries.Add((name[OpsTenantPrefix.Length..], ParseRegistryRecord(raw)));
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            ok = false;
        }
        entries.Sort((left, right) => string.Compare(
            left.Tenant, right.Tenant, StringComparison.OrdinalIgnoreCase));
        return (entries, ok);
    }

    private static async Task<(bool Registered, TenantRegistryRecord? Record)> ReadTenantRegistryRecordAsync(CfEnv env, string tenant)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(TenantRegistryKey(tenant), null);
            return raw is null ? (false, null) : (true, ParseRegistryRecord(raw));
        }
        catch
        {
            return (false, null);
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
        var settings = await ReadPlatformSettingsAsync(env);
        var tlsHost = string.IsNullOrWhiteSpace(settings.TlsHost)
            ? env.TryGetVar("WATCHDOG_TLS_HOST")
            : settings.TlsHost;
        var tlsExpiresOn = string.IsNullOrWhiteSpace(settings.TlsExpiresOn)
            ? env.TryGetVar("WATCHDOG_TLS_EXPIRES_ON")
            : settings.TlsExpiresOn;
        return OpsWatchdog.Evaluate(
            now,
            lastCron,
            schedule,
            target,
            tenants.Count,
            facts.Count(fact => fact.Healthy),
            facts.Sum(fact => fact.Alerts?.OpenCount ?? 0),
            tlsHost,
            tlsExpiresOn,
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
        bool requireCsrf = false,
        string? capability = null,
        string? auditAction = null)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        if (!PlatformRoles.IsCapable(session.Role, capability))
        {
            return PlatformRefuse(403, "Access · not permitted");
        }
        var response = await handler();
        if (response.Status < 400 && IsWorkerMutation(ctx.Request.Method))
        {
            // Every successful platform mutation leaves one row in the
            // platform audit ledger (design §7.4). The write is best effort:
            // a ledger hiccup never turns a completed action into an error.
            var action = string.IsNullOrWhiteSpace(auditAction)
                ? ctx.Request.Method.ToUpperInvariant() + " " + ctx.Request.Path
                : auditAction!;
            await AppendPlatformAuditAsync(
                ctx.Env,
                session.Login,
                PlatformRoles.Normalize(session.Role),
                action,
                AuditSubject(ctx),
                string.Empty);
        }
        return response;
    }

    private static bool IsWorkerMutation(string method)
    {
        var upper = method.ToUpperInvariant();
        return upper is "POST" or "PUT" or "DELETE" or "PATCH";
    }

    private static string AuditSubject(CfRouteContext ctx)
    {
        foreach (var name in new[] { "tenant", "login", "approvalNo", "id" })
        {
            try
            {
                var value = ctx.GetRequiredParam(name);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim().ToLowerInvariant();
                }
            }
            catch
            {
                // The route has no such parameter.
            }
        }
        return string.Empty;
    }

    private static async Task<CfResponse> PlatformObjectRequestAsync(
        CfEnv env, string path, string method, string? body, string? actor)
    {
        using var stub = env.GetDurableObject(PlatformBinding).GetByName(PlatformObjectName);
        var headers = new CfHeaders();
        if (body is not null)
        {
            headers.Set("content-type", "application/json");
        }
        if (!string.IsNullOrWhiteSpace(actor))
        {
            headers.Set("x-platform-operator", actor);
        }
        using var request = CfRequest.Create(
            "https://platform.internal" + path,
            method,
            headers,
            body,
            null,
            null);
        return await stub.FetchAsync(request);
    }

    private static async Task AppendPlatformAuditAsync(
        CfEnv env, string actor, string role, string action, string subject, string detail)
    {
        try
        {
            var payload = JsonSerializer.Serialize(
                new PlatformAuditRequest
                {
                    Actor = actor,
                    Role = role,
                    Action = action,
                    Subject = subject,
                    Detail = detail,
                },
                PlatformJsonContext.Default.PlatformAuditRequest);
            using var response = await PlatformObjectRequestAsync(
                env, "/internal/platform/audit", "POST", payload, null);
        }
        catch
        {
            // A ledger write that fails never fails the completed action.
        }
    }

    private static async Task AppendPlatformLifecycleEventAsync(
        CfEnv env,
        string tenant,
        string fromState,
        string toState,
        string reasonCode,
        string invoiceNo,
        string note,
        string actor,
        string approvalNo)
    {
        try
        {
            var payload = JsonSerializer.Serialize(
                new PlatformLifecycleEventRequest
                {
                    Tenant = tenant,
                    FromState = fromState,
                    ToState = toState,
                    ReasonCode = reasonCode,
                    InvoiceNo = invoiceNo,
                    Note = note,
                    Actor = actor,
                    ApprovalNo = approvalNo,
                },
                PlatformJsonContext.Default.PlatformLifecycleEventRequest);
            using var response = await PlatformObjectRequestAsync(
                env, "/internal/platform/lifecycle-events", "POST", payload, null);
        }
        catch
        {
            // The tenant store and the shop audit trail are authoritative;
            // the platform ledger row is best effort.
        }
    }

    private static async Task<CfResponse> PlatformSignInAsync(CfRouteContext ctx)
    {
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
        var suppliedLogin = (payload?.Login ?? string.Empty).Trim();
        var suppliedPassword = payload?.Password ?? string.Empty;
        var suppliedPrehash = (payload?.Prehash ?? string.Empty).Trim();
        var loginKey = suppliedLogin.ToLowerInvariant();
        string login;
        string name;
        string role;
        var operatorRecord = loginKey.Length == 0
            ? null
            : await FindPlatformOperatorAsync(ctx.Env, loginKey);
        if (operatorRecord is not null)
        {
            // A named operator signs in with the browser-stretched credential;
            // the plain password never verifies a stored operator.
            if (!operatorRecord.Active
                || !AccessCrypto.IsPrehashShaped(suppliedPrehash)
                || !AccessCrypto.VerifyPrehash(suppliedPrehash, operatorRecord.Hash))
            {
                return PlatformRefuse(401, "Platform · credentials invalid");
            }
            login = operatorRecord.Login;
            name = operatorRecord.Name;
            role = PlatformRoles.Normalize(operatorRecord.Role);
        }
        else
        {
            // The deploy-secret operator stays as the break-glass fallback until
            // named operators are added (CHIGA-D-138).
            var envLogin = ctx.Env.TryGetVar(PlatformLoginVar)?.Trim();
            var envPassword = ctx.Env.TryGetVar(PlatformPasswordVar);
            if (string.IsNullOrWhiteSpace(envLogin) || string.IsNullOrEmpty(envPassword))
            {
                var existing = await PlatformOperatorCountAsync(ctx.Env);
                return existing == 0
                    ? PlatformRefuse(503, "Platform · not configured")
                    : PlatformRefuse(401, "Platform · credentials invalid");
            }
            if (!AccessCrypto.FixedTimeEquals(suppliedLogin, envLogin)
                || !AccessCrypto.FixedTimeEquals(suppliedPassword, envPassword))
            {
                return PlatformRefuse(401, "Platform · credentials invalid");
            }
            login = envLogin;
            name = ctx.Env.TryGetVar(PlatformNameVar)?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "Platform Operator";
            }
            role = PlatformRoles.Owner;
        }
        var token = AccessCrypto.NewToken();
        var csrf = AccessCrypto.NewToken();
        var expires = DateTimeOffset.UtcNow.Add(AccessStore.SessionLifetime);
        var record = new PlatformSessionRecord(login, name, csrf, expires.ToString("O"), role);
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
            new PlatformSessionResponse(login, name, role, csrf, record.ExpiresAt),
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
                PlatformRoles.Normalize(session.Role),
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

    private static async Task<CfResponse> PlatformSignOutAllAsync(CfRouteContext ctx)
    {
        await RevokePlatformSessionsAsync(ctx.Env, null);
        return CfResponse.Empty(204);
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

    // Platform telemetry (CHIGA-D-151): each tenant DO writes its own snapshot
    // to R2 (`ops/telemetry/<tenant>.json`) after an ingest, so this read is an
    // R2 get per registered tenant and never calls a tenant DO — a DO fan-out
    // exceeds the Workers Free 10 ms CPU budget (Cloudflare error 1102).
    private static async Task<CfResponse> ServeOpsTelemetryAsync(CfRouteContext ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var rows = new List<PlatformTelemetryRowResponse>();
        var derivations = new List<PlatformTelemetryDerivationResponse>();
        var accepted = 0;
        var duplicate = 0;
        using var bucket = ctx.Env.GetBucket(BackupBinding);
        foreach (var tenant in tenants)
        {
            try
            {
                using var snapshot = await bucket.GetAsync(TelemetrySnapshotKey(tenant));
                if (snapshot is null)
                {
                    continue;
                }
                var telemetry = JsonSerializer.Deserialize(
                    await snapshot.TextAsync(),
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
                // A tenant without a readable snapshot contributes no telemetry
                // rows.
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
        var (entries, _) = await ReadTenantRegistryAsync(ctx.Env);
        var rows = new List<PlatformTenantRow>(entries.Count);
        foreach (var (tenant, record) in entries)
        {
            rows.Add(ToTenantRow(tenant, record));
        }
        return CfResponse.Json(
            new PlatformTenantListResponse(rows.Count, rows),
            WorkerJsonContext.Default.PlatformTenantListResponse);
    }

    private static async Task<CfResponse> PlatformTenantGetAsync(CfRouteContext ctx)
    {
        var tenant = ctx.GetRequiredParam("tenant").Trim().ToLowerInvariant();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (registered, record) = await ReadTenantRegistryRecordAsync(ctx.Env, tenant);
        if (!registered)
        {
            return PlatformRefuse(404, "Tenant · not found");
        }
        return CfResponse.Json(
            ToAdminResponse(tenant, record),
            TenantJsonContext.Default.TenantAdminResponse);
    }

    private static async Task<CfResponse> PlatformTenantRefreshAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var tenant = ctx.GetRequiredParam("tenant").Trim().ToLowerInvariant();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (registered, record) = await ReadTenantRegistryRecordAsync(ctx.Env, tenant);
        if (!registered)
        {
            return PlatformRefuse(404, "Tenant · not found");
        }
        // A pending platform change is pushed first: reading the store before
        // it has taken the change would put the older values back.
        if (record is not null
            && !string.IsNullOrWhiteSpace(record.PendingSync)
            && !await SyncTenantAdminAsync(ctx.Env, tenant))
        {
            return PlatformRefuse(502, "Tenant · not refreshed");
        }
        CfResponse response;
        try
        {
            response = await TenantAdminRequestAsync(ctx, tenant, "GET", null, null);
        }
        catch
        {
            return PlatformRefuse(502, "Tenant · not refreshed");
        }
        using (response)
        {
            var raw = await response.TextAsync();
            if (response.Status != 200
                || !await RefreshTenantRegistryAsync(ctx.Env, tenant, raw, session.Login))
            {
                return PlatformRefuse(502, "Tenant · not refreshed");
            }
            return CfResponse.Json(raw, response.Status);
        }
    }

    private static async Task<CfResponse> PlatformTenantRefreshAllAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var (tenants, _) = await ListRegisteredTenantsAsync(ctx.Env);
        var total = tenants.Count;
        var refreshed = 0;
        var failed = 0;
        var remaining = 0;
        for (var index = 0; index < total; index++)
        {
            // One invocation gets 50 subrequests on Workers Free and a tenant
            // takes three (registry read, store read, registry write) or four
            // when a pending change is pushed first, so the rest wait for the
            // next press.
            if (index >= TenantRefreshAllBudget)
            {
                remaining = total - index;
                break;
            }
            var tenant = tenants[index];
            var (registered, record) = await ReadTenantRegistryRecordAsync(ctx.Env, tenant);
            if (!registered)
            {
                failed++;
                continue;
            }
            if (record is not null && !string.IsNullOrWhiteSpace(record.PendingSync))
            {
                // Push the pending change instead of reading the store: a read
                // now would put the older values back.
                if (await SyncTenantAdminAsync(ctx.Env, tenant))
                {
                    refreshed++;
                }
                else
                {
                    failed++;
                }
                continue;
            }
            try
            {
                using var response = await TenantAdminRequestAsync(ctx, tenant, "GET", null, null);
                var raw = await response.TextAsync();
                if (response.Status == 200
                    && await RefreshTenantRegistryAsync(ctx.Env, tenant, raw, session.Login))
                {
                    refreshed++;
                }
                else
                {
                    failed++;
                }
            }
            catch
            {
                failed++;
            }
        }
        return CfResponse.Json(
            new TenantRefreshAllResponse(total, refreshed, failed, remaining),
            WorkerJsonContext.Default.TenantRefreshAllResponse);
    }

    private static async Task<CfResponse> PlatformTenantUpdateAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var tenant = ctx.GetRequiredParam("tenant").Trim().ToLowerInvariant();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (registered, record) = await ReadTenantRegistryRecordAsync(ctx.Env, tenant);
        if (!registered)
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
            TenantAdminUpdateRequest? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize(
                    body, TenantJsonContext.Default.TenantAdminUpdateRequest);
            }
            catch (JsonException)
            {
                return PlatformRefuse(400, "Tenant · unreadable");
            }
            payload = parsed ?? new TenantAdminUpdateRequest();
        }
        payload.Actor = session.Login;
        // The edit route changes name and plan only; the shop state has its
        // own routes, transition table and approval rule (CHIGA-D-156).
        payload.Suspended = null;
        payload.Reason = null;
        var invalid = ValidateAdminUpdate(payload);
        if (invalid is not null)
        {
            return PlatformRefuse(invalid.Value.Status, invalid.Value.State);
        }
        // CHIGA-D-152: the registry record answers the platform at once and
        // the queued sync brings the tenant store in line. An edit no longer
        // waits on a DO that can exceed the Workers Free 10 ms CPU budget.
        var now = DateTimeOffset.UtcNow.ToString("O");
        var next = BuildRegistryUpdate(record, payload, session.Login, now);
        if (!await RegisterTenantAsync(ctx.Env, tenant, next))
        {
            return PlatformRefuse(503, "Tenant · not saved");
        }
        var envelope = new TenantEventEnvelope(tenant, TenantAdminSyncKind, "edit", now);
        try
        {
            await ctx.Env.GetQueue(EventQueue).SendJsonAsync(
                envelope,
                TenantJsonContext.Default.TenantEventEnvelope);
        }
        catch
        {
            // The registry holds the change; a refresh pushes the pending
            // sync, so a failed enqueue does not lose the edit.
        }
        return CfResponse.Json(
            ToAdminResponse(tenant, next),
            TenantJsonContext.Default.TenantAdminResponse);
    }

    // One platform shop-state move (BO-02, CHIGA-D-156). Validates the
    // transition against the registry first, consumes the two-operator
    // approval for suspend and cancel, then applies the move in the tenant
    // store (which writes the shop audit_trail row) and refreshes the registry
    // from the store's answer.
    private static async Task<CfResponse> PlatformTenantLifecycleAsync(
        CfRouteContext ctx, string action)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var tenant = ctx.GetRequiredParam("tenant").Trim().ToLowerInvariant();
        if (tenant.Length == 0)
        {
            return PlatformRefuse(400, "Tenant · required");
        }
        var (registered, record) = await ReadTenantRegistryRecordAsync(ctx.Env, tenant);
        if (!registered || record is null)
        {
            return PlatformRefuse(404, "Tenant · not found");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        TenantLifecycleRequest payload;
        if (string.IsNullOrWhiteSpace(body))
        {
            payload = new TenantLifecycleRequest();
        }
        else
        {
            TenantLifecycleRequest? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize(body, TenantJsonContext.Default.TenantLifecycleRequest);
            }
            catch (JsonException)
            {
                return PlatformRefuse(400, "Shop state · unreadable");
            }
            payload = parsed ?? new TenantLifecycleRequest();
        }
        var target = action switch
        {
            "grace" => TenantLifecycle.Grace,
            "restrict" => TenantLifecycle.Restricted,
            "suspend" => TenantLifecycle.Suspended,
            "resume" => TenantLifecycle.Active,
            "cancel" => TenantLifecycle.Canceled,
            "close" => TenantLifecycle.Closed,
            _ => string.Empty,
        };
        if (target.Length == 0)
        {
            return PlatformRefuse(422, "Shop state · transition refused");
        }
        var current = RegistryLifecycle(record);
        if (string.Equals(current, target, StringComparison.Ordinal))
        {
            return PlatformRefuse(422, "Shop state · already in state");
        }
        if (!TenantLifecycle.CanTransition(current, target))
        {
            return PlatformRefuse(422, "Shop state · transition refused");
        }
        var reasonCode = (payload.ReasonCode ?? string.Empty).Trim().ToLowerInvariant();
        if (TenantLifecycle.RequiresReasonCode(target) && !TenantLifecycle.IsReasonCode(reasonCode))
        {
            return PlatformRefuse(422, "Shop state · reason required");
        }
        if (string.Equals(target, TenantLifecycle.Canceled, StringComparison.Ordinal)
            && string.IsNullOrWhiteSpace(payload.CloseOn))
        {
            return PlatformRefuse(422, "Shop state · transition refused");
        }
        // A pending edit is pushed first: the tenant store's answer rewrites
        // the registry, so an unpushed name or plan change would be lost.
        if (!string.IsNullOrWhiteSpace(record.PendingSync)
            && !await SyncTenantAdminAsync(ctx.Env, tenant))
        {
            return PlatformRefuse(502, "Shop state · not saved");
        }
        var approvalNo = string.Empty;
        var approvalAction = TenantLifecycle.ApprovalAction(target);
        if (approvalAction is not null)
        {
            approvalNo = (payload.ApprovalNo ?? string.Empty).Trim();
            if (approvalNo.Length == 0)
            {
                return PlatformRefuse(422, "Approval · required");
            }
            var consume = JsonSerializer.Serialize(
                new PlatformApprovalConsumeRequest
                {
                    Action = approvalAction,
                    Subject = tenant,
                    Actor = session.Login,
                },
                PlatformJsonContext.Default.PlatformApprovalConsumeRequest);
            using var consumed = await PlatformObjectRequestAsync(
                ctx.Env,
                "/internal/platform/approvals/" + Uri.EscapeDataString(approvalNo) + "/consume",
                "POST",
                consume,
                session.Login);
            if (consumed.Status != 200)
            {
                return CfResponse.Json(await consumed.TextAsync(), consumed.Status);
            }
        }
        payload.Lifecycle = target;
        payload.Actor = session.Login;
        CfResponse storeResponse;
        try
        {
            storeResponse = await TenantLifecycleRequestAsync(
                ctx,
                tenant,
                JsonSerializer.Serialize(payload, TenantJsonContext.Default.TenantLifecycleRequest));
        }
        catch
        {
            return PlatformRefuse(502, "Shop state · not saved");
        }
        using (storeResponse)
        {
            var raw = await storeResponse.TextAsync();
            if (storeResponse.Status != 200)
            {
                return CfResponse.Json(raw, storeResponse.Status);
            }
            if (!await RefreshTenantRegistryAsync(ctx.Env, tenant, raw, session.Login))
            {
                return PlatformRefuse(503, "Shop state · not saved");
            }
            await AppendPlatformLifecycleEventAsync(
                ctx.Env,
                tenant,
                current,
                target,
                reasonCode,
                (payload.InvoiceNo ?? string.Empty).Trim(),
                (payload.Note ?? string.Empty).Trim(),
                session.Login,
                approvalNo);
            return CfResponse.Json(raw, storeResponse.Status);
        }
    }

    private static async Task<CfResponse> TenantLifecycleRequestAsync(
        CfRouteContext ctx, string tenant, string body)
    {
        using var stub = ctx.Env.GetDurableObject(TenantBinding).GetByName(tenant);
        var headers = new CfHeaders();
        headers.Set("content-type", "application/json");
        using var request = CfRequest.Create(
            "https://tenant.internal/internal/platform/lifecycle",
            "POST",
            headers,
            body,
            null,
            null);
        return await stub.FetchAsync(request);
    }

    private static async Task<CfResponse> PlatformApprovalsAsync(CfRouteContext ctx)
    {
        var state = QueryValue(ctx.Request, "state") ?? string.Empty;
        using var response = await PlatformObjectRequestAsync(
            ctx.Env,
            "/internal/platform/approvals?state=" + Uri.EscapeDataString(state),
            "GET",
            null,
            null);
        return CfResponse.Json(await response.TextAsync(), response.Status);
    }

    private static async Task<CfResponse> PlatformAuditAsync(CfRouteContext ctx)
    {
        var subject = QueryValue(ctx.Request, "subject") ?? string.Empty;
        var limit = QueryValue(ctx.Request, "limit") ?? string.Empty;
        var path = "/internal/platform/audit?subject=" + Uri.EscapeDataString(subject)
            + (limit.Length > 0 ? "&limit=" + Uri.EscapeDataString(limit) : string.Empty);
        using var response = await PlatformObjectRequestAsync(ctx.Env, path, "GET", null, null);
        return CfResponse.Json(await response.TextAsync(), response.Status);
    }

    private static async Task<CfResponse> CreatePlatformApprovalAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformApprovalRequest? payload;
        try
        {
            payload = string.IsNullOrWhiteSpace(body)
                ? new PlatformApprovalRequest()
                : JsonSerializer.Deserialize(body, PlatformJsonContext.Default.PlatformApprovalRequest)
                    ?? new PlatformApprovalRequest();
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Approval · unreadable");
        }
        using var response = await PlatformObjectRequestAsync(
            ctx.Env,
            "/internal/platform/approvals",
            "POST",
            JsonSerializer.Serialize(payload, PlatformJsonContext.Default.PlatformApprovalRequest),
            session.Login);
        return CfResponse.Json(await response.TextAsync(), response.Status);
    }

    private static async Task<CfResponse> DecidePlatformApprovalAsync(CfRouteContext ctx)
    {
        var (session, refused) = await RequirePlatformAsync(ctx, requireCsrf: true);
        if (refused is not null || session is null)
        {
            return refused ?? PlatformRefuse(401, "Platform · signed out");
        }
        var approvalNo = ctx.GetRequiredParam("approvalNo").Trim();
        if (approvalNo.Length == 0)
        {
            return PlatformRefuse(404, "Approval · not found");
        }
        var body = await ctx.Request.TextAsync() ?? string.Empty;
        PlatformApprovalDecisionRequest? payload;
        try
        {
            payload = string.IsNullOrWhiteSpace(body)
                ? new PlatformApprovalDecisionRequest()
                : JsonSerializer.Deserialize(body, PlatformJsonContext.Default.PlatformApprovalDecisionRequest)
                    ?? new PlatformApprovalDecisionRequest();
        }
        catch (JsonException)
        {
            return PlatformRefuse(400, "Approval · unreadable");
        }
        using var response = await PlatformObjectRequestAsync(
            ctx.Env,
            "/internal/platform/approvals/" + Uri.EscapeDataString(approvalNo) + "/decide",
            "POST",
            JsonSerializer.Serialize(payload, PlatformJsonContext.Default.PlatformApprovalDecisionRequest),
            session.Login);
        return CfResponse.Json(await response.TextAsync(), response.Status);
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
            var record = new TenantRegistryRecord
            {
                Name = tenant,
                Plan = "standard",
                UpdatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            };
            try
            {
                using var admin = await TenantAdminRequestAsync(ctx, tenant, "GET", null, null);
                if (admin.Status == 200
                    && JsonSerializer.Deserialize(
                        await admin.TextAsync(),
                        TenantJsonContext.Default.TenantAdminResponse) is { } fresh)
                {
                    record = ToRegistryRecord(fresh, "Backup import");
                }
            }
            catch
            {
                // The fallback record still lists the restored tenant.
            }
            await RegisterTenantAsync(ctx.Env, tenant, record);
        }
        return CfResponse.Json(raw, reply.Status);
    }
}
