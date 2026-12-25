using System.Globalization;
using System.Text.Json;
using Chiga.Core;
using SharpFlare;
using SharpFlare.Bindings;

namespace Chiga.Worker;

/// <summary>
/// One Durable Object per tenant. Its SQLite database is the tenant's boundary:
/// no query crosses into another tenant's object, and a snapshot from another
/// tenant is refused on restore.
/// </summary>
[DurableObject("TenantDurableObject")]
public sealed class TenantDurableObject : DurableObjectBase
{
    private const string BackupBinding = "BACKUPS";
    private const string PassportBinding = "PASSPORTS";
    private const string EventQueue = "EVENTS";
    private const string TelemetryKind = "production.telemetry";
    private const string TelemetrySnapshotMetaKey = "telemetry.snapshot_at";
    private const string TelemetrySnapshotVar = "CHIGA_TELEMETRY_SNAPSHOT_SECONDS";
    private const int TelemetrySnapshotDefaultSeconds = 60;
    private const string SessionCookieName = "__Host-chiga_session";
    private const string CsrfHeaderName = "X-CSRF-Token";

    private TenantStore? _store;
    private AccessStore? _access;
    private FixtureStore? _fixture;
    private SetupStore? _setup;
    private SettingsStore? _settings;
    private RetentionStore? _retention;
    private ProductLineStore? _productLines;
    private ProductStore? _products;
    private PriceListStore? _priceLists;
    private TaxRateStore? _taxRates;
    private CreditTermsStore? _creditTerms;
    private CustomerStore? _customers;
    private VehicleStore? _vehicles;
    private RiderStore? _riders;
    private RouteStore? _routes;
    private LoadOutStore? _loadOuts;
    private DispatchOpsStore? _dispatchOps;
    private RiderHandsetStore? _riderHandset;
    private SettlementStore? _settlements;
    private SaleDocumentStore? _sales;
    private ReceivablesStore? _receivables;
    private CashBookStore? _cashbook;
    private ApprovalStore? _approvals;
    private ProductionStore? _production;
    private BatchStore? _batches;
    private QcSpecStore? _qcSpecs;
    private RateCardStore? _rateCards;
    private StockStore? _stock;
    private PayablesStore? _payables;
    private TaxReturnStore? _taxReturn;
    private CloseStore? _close;
    private ReportingStore? _reporting;
    private OpsStore? _ops;
    private OpsErrorStore? _errors;
    private TelemetryStore? _telemetry;
    private TenantTransferStore? _transfer;

    private static readonly string[] SaleReadPermissions =
    {
        "Settlement.Trips.Read",
        "Settlement.Trips.Read.All",
        "Dispatch.LoadOut.Write",
        "Production.Batches.Read",
        "Receivables.Debtors.Read",
        "Receivables.Payments.Write",
        "Receivables.CreditNotes.Write",
    };

    private string TenantId => State.Id.Name ?? State.Id.ToString();

    private TenantStore Store
        => _store ??= new TenantStore(new SharpFlareTenantDatabase(State.Storage.Sql), TenantId);

    private AccessStore Access
        => _access ??= new AccessStore(
            new SharpFlareTenantDatabase(State.Storage.Sql),
            TenantId,
            clock: null,
            passwordIterations: AccessCrypto.WorkerIterations);

    private FixtureStore Fixture
        => _fixture ??= new FixtureStore(
            new SharpFlareTenantDatabase(State.Storage.Sql),
            TenantId);

    private SetupStore Setup
        => _setup ??= new SetupStore(
            new SharpFlareTenantDatabase(State.Storage.Sql),
            TenantId,
            clock: null,
            passwordIterations: AccessCrypto.WorkerIterations);

    private SettingsStore Settings
        => _settings ??= new SettingsStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private RetentionStore Retention
        => _retention ??= new RetentionStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ProductLineStore ProductLines
        => _productLines ??= new ProductLineStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ProductStore Products
        => _products ??= new ProductStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private PriceListStore PriceLists
        => _priceLists ??= new PriceListStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private TaxRateStore TaxRates
        => _taxRates ??= new TaxRateStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private CreditTermsStore CreditTerms
        => _creditTerms ??= new CreditTermsStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private CustomerStore Customers
        => _customers ??= new CustomerStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private VehicleStore Vehicles
        => _vehicles ??= new VehicleStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private RiderStore Riders
        => _riders ??= new RiderStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private RouteStore Routes
        => _routes ??= new RouteStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private LoadOutStore LoadOuts
        => _loadOuts ??= new LoadOutStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private DispatchOpsStore DispatchOps
        => _dispatchOps ??= new DispatchOpsStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private RiderHandsetStore RiderHandset
        => _riderHandset ??= new RiderHandsetStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private SettlementStore Settlements
        => _settlements ??= new SettlementStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private SaleDocumentStore Sales
        => _sales ??= new SaleDocumentStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ReceivablesStore Receivables
        => _receivables ??= new ReceivablesStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private CashBookStore CashBook
        => _cashbook ??= new CashBookStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ApprovalStore Approvals
        => _approvals ??= new ApprovalStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ProductionStore Production
        => _production ??= new ProductionStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private BatchStore Batches
        => _batches ??= new BatchStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private QcSpecStore QcSpecs
        => _qcSpecs ??= new QcSpecStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private RateCardStore RateCards
        => _rateCards ??= new RateCardStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private StockStore Stock
        => _stock ??= new StockStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private PayablesStore Payables
        => _payables ??= new PayablesStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private TaxReturnStore TaxReturn
        => _taxReturn ??= new TaxReturnStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private CloseStore Close
        => _close ??= new CloseStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ReportingStore Reporting
        => _reporting ??= new ReportingStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private OpsStore Ops
        => _ops ??= new OpsStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private OpsErrorStore Errors
        => _errors ??= new OpsErrorStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private TelemetryStore Telemetry
        => _telemetry ??= new TelemetryStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private TenantTransferStore Transfer
        => _transfer ??= new TenantTransferStore(
            new SharpFlareTenantDatabase(State.Storage.Sql),
            TenantId);

    private OpeningBalanceStore? _opening;

    private OpeningBalanceStore Opening
        => _opening ??= new OpeningBalanceStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private PayrollStore? _payroll;

    private PayrollStore Payroll
        => _payroll ??= new PayrollStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ReplenishmentStore? _replenishment;

    private ReplenishmentStore Replenishment
        => _replenishment ??= new ReplenishmentStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private StatementImportStore? _statementImports;

    private StatementImportStore StatementImports
        => _statementImports ??= new StatementImportStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ReturnablesStore? _returnables;

    private ReturnablesStore Returnables
        => _returnables ??= new ReturnablesStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private ConsignmentStore? _consignments;

    private ConsignmentStore Consignments
        => _consignments ??= new ConsignmentStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private FinanceStore? _finance;

    private FinanceStore Finance
        => _finance ??= new FinanceStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private TaxBreadthStore? _taxBreadth;

    private TaxBreadthStore TaxBreadth
        => _taxBreadth ??= new TaxBreadthStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    private PricingGuardrailStore? _pricing;

    private PricingGuardrailStore Pricing
        => _pricing ??= new PricingGuardrailStore(
            new SharpFlareTenantDatabase(State.Storage.Sql));

    public override async Task<CfResponse> FetchAsync(CfRequest request)
    {
        var store = Store;
        store.Migrate();

        var path = request.Path;
        var method = request.Method;

        // The Worker forwards tenant requests with their tenant prefix intact
        // (`/api/v1/tenants/<tenant>/...`). Strip it before the marker routing
        // below: a tenant whose name starts with a module word (`opening…`,
        // `payroll…`, `pricing…`) must never be routed to that module.
        var tenantPrefix = "/api/v1/tenants/" + TenantId;
        if (path.StartsWith(tenantPrefix, StringComparison.OrdinalIgnoreCase))
        {
            path = path[tenantPrefix.Length..];
        }

        // CHIGA-D-156 (BO-02): the shop state gate. `closed` turns the tenant
        // API off; `restricted`, `suspended` and `canceled` refuse writes
        // only, so reads and the backup export stay open. `/health`,
        // `/internal/*` and the public passport are never refused by state.
        var lifecycle = store.GetLifecycleState();
        if (path.IndexOf("/internal/", StringComparison.Ordinal) < 0
            && !path.EndsWith("/health", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf("/public/passport/", StringComparison.Ordinal) < 0)
        {
            if (TenantLifecycle.RefusesAll(lifecycle))
            {
                return Refuse(403, "Shop · closed");
            }
            if (TenantLifecycle.RefusesWrites(lifecycle) && IsMutation(method.ToUpperInvariant()))
            {
                return Refuse(403, TenantLifecycle.WriteRefusal(lifecycle) ?? "Shop · restricted");
            }
        }

        if (path.IndexOf("/internal/platform/tenant", StringComparison.Ordinal) >= 0)
        {
            return await HandlePlatformTenantAsync(request);
        }

        if (path.IndexOf("/internal/platform/lifecycle", StringComparison.Ordinal) >= 0)
        {
            return await HandlePlatformLifecycleAsync(request);
        }

        if (EndsWith(path, "/status") && Is(method, "GET"))
        {
            return HandleTenantStatus(request);
        }

        // The public passport is read-only and carries no session: the Worker
        // caches its JSON in KV and calls this projection on a miss.
        var passportMarker = path.IndexOf("/public/passport/", StringComparison.Ordinal);
        if (passportMarker >= 0)
        {
            if (!Is(method, "GET"))
            {
                return Refuse(405, "Method · not available");
            }
            var passportBatch = Uri.UnescapeDataString(
                path[(passportMarker + "/public/passport/".Length)..].Trim('/'));
            try
            {
                var passport = Batches.GetPassport(passportBatch, TenantId);
                return CfResponse.Json(
                    passport,
                    PassportJsonContext.Default.BatchPassportResponse);
            }
            catch (ConfigurationRefusalException refused)
            {
                return Refuse(refused.Status, refused.State);
            }
        }

        // The reminder sweep runs in the tenant's own DO from the queue; it
        // reads the tenant's facts and writes only ops_alerts.
        if (EndsWith(path, "/internal/ops/sweep") && Is(method, "POST"))
        {
            return await SweepOpsAsync(request);
        }
        // The daily backup runs in the tenant's own DO from the queue; it
        // writes the same full format 2 package as the operator backup route.
        if (EndsWith(path, "/internal/ops/backup") && Is(method, "POST"))
        {
            return await BackupAsync(store);
        }
        if (EndsWith(path, "/internal/ops/alerts") && Is(method, "GET"))
        {
            return CfResponse.Json(
                Ops.List(),
                OpsJsonContext.Default.OpsAlertsResponse);
        }
        // Refused and failed request counters: counts only, written by the
        // Worker after a tenant request fails, read by the platform Errors
        // screen (CHIGA-D-130).
        if (EndsWith(path, "/internal/ops/errors") && Is(method, "POST"))
        {
            return await RecordOpsErrorAsync(request);
        }
        if (EndsWith(path, "/internal/ops/errors") && Is(method, "GET"))
        {
            var days = OpsErrorStore.DefaultDays;
            if (int.TryParse(
                    QueryParameter(request, "days"),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var requestedDays))
            {
                days = requestedDays;
            }
            return CfResponse.Json(
                Errors.List(days),
                OpsJsonContext.Default.OpsErrorsResponse);
        }
        // The platform admin Verification screen runs the day-close identity
        // checks: the fixture day when one is loaded (CHIGA-D-119), the shop's
        // own posted books otherwise (CHIGA-D-129).
        if (EndsWith(path, "/internal/verification") && Is(method, "GET"))
        {
            return CfResponse.Json(
                DayVerification.RunForTenant(
                    TenantId,
                    QueryParameter(request, "date"),
                    Fixture,
                    new SharpFlareTenantDatabase(State.Storage.Sql)),
                VerificationJsonContext.Default.VerificationResponse);
        }

        var opsMarker = path.IndexOf("/ops/alerts", StringComparison.Ordinal);
        if (opsMarker >= 0)
        {
            return HandleOpsAlerts(request);
        }

        // Factory-floor telemetry: the queue consumer and platform aggregate
        // call the internal paths; the tenant routes are session-gated below.
        if (EndsWith(path, "/internal/telemetry/events") && Is(method, "POST"))
        {
            return await IngestTelemetryAsync(request);
        }
        if (EndsWith(path, "/internal/telemetry") && Is(method, "GET"))
        {
            return CfResponse.Json(
                Telemetry.List(QueryParameter(request, "runNo")),
                TelemetryJsonContext.Default.TelemetryResponse);
        }
        var telemetryMarker = path.IndexOf("/telemetry", StringComparison.Ordinal);
        if (telemetryMarker >= 0)
        {
            return await HandleTelemetryAsync(
                request,
                path[(telemetryMarker + "/telemetry".Length)..]);
        }

        if (EndsWith(path, "/internal/backup/import") && Is(method, "POST"))
        {
            return await ImportBackupAsync(request);
        }
        if (EndsWith(path, "/internal/backup") && Is(method, "GET"))
        {
            return CfResponse.Json(
                Transfer.Summary(),
                BackupJsonContext.Default.TenantBackupSummaryResponse);
        }
        if (EndsWith(path, "/backup/export"))
        {
            return await ExportBackupAsync(request);
        }
        var purgeMarker = path.IndexOf("/retention/purge", StringComparison.Ordinal);
        if (purgeMarker >= 0)
        {
            return await HandleRetentionPurgeAsync(request);
        }

        var openingMarker = path.IndexOf("/opening", StringComparison.Ordinal);
        if (openingMarker >= 0)
        {
            return await HandleOpeningAsync(
                request,
                path.Substring(openingMarker + "/opening".Length));
        }

        var payrollMarker = path.IndexOf("/payroll", StringComparison.Ordinal);
        if (payrollMarker >= 0)
        {
            return await HandlePayrollAsync(
                request,
                path.Substring(payrollMarker + "/payroll".Length));
        }

        var replenishmentMarker = path.IndexOf("/replenishment", StringComparison.Ordinal);
        if (replenishmentMarker >= 0)
        {
            return await HandleReplenishmentAsync(
                request,
                path.Substring(replenishmentMarker + "/replenishment".Length));
        }

        var statementImportMarker = path.IndexOf("/statement-imports", StringComparison.Ordinal);
        if (statementImportMarker >= 0)
        {
            return await HandleStatementImportAsync(
                request,
                path.Substring(statementImportMarker + "/statement-imports".Length));
        }

        var returnablesMarker = path.IndexOf("/returnables", StringComparison.Ordinal);
        if (returnablesMarker >= 0)
        {
            return await HandleReturnablesAsync(
                request,
                path.Substring(returnablesMarker + "/returnables".Length));
        }

        var consignmentMarker = path.IndexOf("/consignments", StringComparison.Ordinal);
        if (consignmentMarker >= 0)
        {
            return await HandleConsignmentsAsync(
                request,
                path.Substring(consignmentMarker + "/consignments".Length));
        }

        var recurringMarker = path.IndexOf("/recurring", StringComparison.Ordinal);
        if (recurringMarker >= 0)
        {
            return await HandleRecurringAsync(
                request,
                path.Substring(recurringMarker + "/recurring".Length));
        }

        var fixedAssetMarker = path.IndexOf("/fixed-assets", StringComparison.Ordinal);
        if (fixedAssetMarker >= 0)
        {
            return await HandleFixedAssetsAsync(
                request,
                path.Substring(fixedAssetMarker + "/fixed-assets".Length));
        }

        var loanMarker = path.IndexOf("/loans", StringComparison.Ordinal);
        if (loanMarker >= 0)
        {
            return await HandleLoansAsync(
                request,
                path.Substring(loanMarker + "/loans".Length));
        }

        var taxBreadthMarker = path.IndexOf("/tax-breadth", StringComparison.Ordinal);
        if (taxBreadthMarker >= 0)
        {
            return await HandleTaxBreadthAsync(
                request,
                path.Substring(taxBreadthMarker + "/tax-breadth".Length));
        }

        var pricingMarker = path.IndexOf("/pricing", StringComparison.Ordinal);
        if (pricingMarker >= 0)
        {
            return await HandlePricingAsync(
                request,
                path.Substring(pricingMarker + "/pricing".Length));
        }

        var accessMarker = path.IndexOf("/access/", StringComparison.Ordinal);
        if (accessMarker >= 0)
        {
            return await HandleAccessAsync(
                request,
                path.Substring(accessMarker + "/access".Length));
        }

        if (EndsWith(path, "/internal/onboarding") && Is(method, "POST"))
        {
            return await OnboardAsync(request);
        }

        var configurationMarker = path.IndexOf("/configuration/", StringComparison.Ordinal);
        if (configurationMarker >= 0)
        {
            return await HandleConfigurationAsync(
                request,
                path.Substring(configurationMarker + "/configuration".Length));
        }

        if (EndsWith(path, "/branding") && Is(method, "GET"))
        {
            var configured = store.GetMeta("name");
            return CfResponse.Json(
                new TenantBrandingResponse(
                    TenantId,
                    string.IsNullOrWhiteSpace(configured) ? "Chiga" : configured),
                AccessJsonContext.Default.TenantBrandingResponse);
        }

        if (EndsWith(path, "/fixture/load") && Is(method, "POST"))
        {
            return await LoadFixtureAsync(request);
        }

        if (EndsWith(path, "/dispatch/summary") && Is(method, "GET"))
        {
            var summary = Fixture.GetDispatchSummary(QueryParameter(request, "date"));
            return summary is null
                ? Refuse(404, "Fixture · not loaded")
                : CfResponse.Json(summary, FixtureJsonContext.Default.DispatchSummaryResponse);
        }

        var dispatchMarker = path.IndexOf("/dispatch/", StringComparison.Ordinal);
        if (dispatchMarker >= 0)
        {
            return await HandleDispatchMastersAsync(
                request,
                path.Substring(dispatchMarker + "/dispatch".Length));
        }

        var productionMarker = path.IndexOf("/production/", StringComparison.Ordinal);
        if (productionMarker >= 0)
        {
            return await HandleProductionAsync(
                request,
                path.Substring(productionMarker + "/production".Length));
        }

        var stockMarker = path.IndexOf("/stock/", StringComparison.Ordinal);
        if (stockMarker >= 0)
        {
            return await HandleStockAsync(
                request,
                path.Substring(stockMarker + "/stock".Length));
        }

        if (EndsWith(path, "/utilities") && Is(method, "GET"))
        {
            return await HandleUtilitiesAsync(request, string.Empty);
        }

        var utilitiesMarker = path.IndexOf("/utilities/", StringComparison.Ordinal);
        if (utilitiesMarker >= 0)
        {
            return await HandleUtilitiesAsync(
                request,
                path.Substring(utilitiesMarker + "/utilities".Length));
        }

        var payablesMarker = path.IndexOf("/payables/", StringComparison.Ordinal);
        if (payablesMarker >= 0)
        {
            return await HandlePayablesAsync(
                request,
                path.Substring(payablesMarker + "/payables".Length));
        }

        var taxMarker = path.IndexOf("/tax/", StringComparison.Ordinal);
        if (taxMarker >= 0)
        {
            return await HandleTaxAsync(
                request,
                path.Substring(taxMarker + "/tax".Length));
        }

        var closeMarker = path.IndexOf("/close/", StringComparison.Ordinal);
        if (closeMarker >= 0)
        {
            return await HandleCloseAsync(request, path.Substring(closeMarker));
        }

        var periodMarker = path.IndexOf("/reporting/period-close", StringComparison.Ordinal);
        if (periodMarker >= 0)
        {
            return await HandleCloseAsync(
                request,
                "/close/period" + path[(periodMarker + "/reporting/period-close".Length)..]);
        }

        if (EndsWith(path, "/close/overview") && Is(method, "GET"))
        {
            return await HandleReportingAsync(request, "/overview");
        }
        var reportingMarker = path.IndexOf("/reporting/", StringComparison.Ordinal);
        if (reportingMarker >= 0)
        {
            return await HandleReportingAsync(
                request, path.Substring(reportingMarker + "/reporting".Length));
        }
        if (EndsWith(path, "/overview") && Is(method, "GET"))
        {
            return await HandleReportingAsync(request, "/overview");
        }
        var reportsIndex = path.IndexOf("/reports", StringComparison.Ordinal);
        if (reportsIndex >= 0
            && (path.EndsWith("/reports", StringComparison.Ordinal)
                || path[reportsIndex..].StartsWith("/reports/", StringComparison.Ordinal)))
        {
            return await HandleReportingAsync(request, path[reportsIndex..]);
        }
        var ledgerIndex = path.IndexOf("/ledger", StringComparison.Ordinal);
        if (ledgerIndex >= 0
            && (path.EndsWith("/ledger", StringComparison.Ordinal)
                || path[ledgerIndex..].StartsWith("/ledger/", StringComparison.Ordinal)))
        {
            return await HandleReportingAsync(request, path[ledgerIndex..]);
        }
        var trialMarker = path.IndexOf("/trial-balance", StringComparison.Ordinal);
        if (trialMarker >= 0)
        {
            return await HandleReportingAsync(request, path[trialMarker..]);
        }
        var statementMarker = path.IndexOf("/statements", StringComparison.Ordinal);
        if (statementMarker >= 0)
        {
            return await HandleReportingAsync(request, path[statementMarker..]);
        }

        if (EndsWith(path, "/audit") || path.IndexOf("/audit/", StringComparison.Ordinal) >= 0)
        {
            return await HandleAuditAsync(request, path);
        }

        var approvalsMarker = path.IndexOf("/approvals/", StringComparison.Ordinal);
        if (approvalsMarker >= 0)
        {
            return await HandleApprovalsAsync(
                request,
                path.Substring(approvalsMarker + "/approvals".Length));
        }
        if (EndsWith(path, "/approvals") && Is(method, "GET"))
        {
            return await HandleApprovalsAsync(request, string.Empty);
        }

        var receivablesMarker = path.IndexOf("/receivables/", StringComparison.Ordinal);
        if (receivablesMarker >= 0)
        {
            return await HandleReceivablesAsync(
                request,
                path.Substring(receivablesMarker + "/receivables".Length));
        }

        if (EndsWith(path, "/cashbook") && Is(method, "GET"))
        {
            return await HandleMoneyAsync(request, "/cashbook");
        }

        var moneyMarker = path.IndexOf("/money/", StringComparison.Ordinal);
        if (moneyMarker >= 0)
        {
            return await HandleMoneyAsync(
                request,
                path.Substring(moneyMarker + "/money".Length));
        }

        var settlementMarker = path.IndexOf("/settlement/trips/", StringComparison.Ordinal);
        if (settlementMarker >= 0)
        {
            return await HandleSettlementAsync(
                request,
                path.Substring(settlementMarker + "/settlement".Length));
        }

        if (EndsWith(path, "/settlement/trips") && Is(method, "GET"))
        {
            var trips = Fixture.GetSettlementTrips(QueryParameter(request, "date"));
            return trips is null
                ? Refuse(404, "Fixture · not loaded")
                : CfResponse.Json(trips, FixtureJsonContext.Default.SettlementTripsResponse);
        }

        if (EndsWith(path, "/credit-notes")
            || path.IndexOf("/credit-notes/", StringComparison.Ordinal) >= 0)
        {
            var index = path.IndexOf("/credit-notes", StringComparison.Ordinal);
            return await HandleSalesAsync(request, path[index..]);
        }
        if (EndsWith(path, "/payments")
            || path.IndexOf("/payments/", StringComparison.Ordinal) >= 0)
        {
            var index = path.IndexOf("/payments", StringComparison.Ordinal);
            return await HandleSalesAsync(request, path[index..]);
        }
        if (EndsWith(path, "/sales/documents")
            || path.IndexOf("/sales/documents/", StringComparison.Ordinal) >= 0)
        {
            var index = path.IndexOf("/sales", StringComparison.Ordinal);
            return await HandleSalesAsync(request, path[(index + "/sales".Length)..]);
        }

        if (EndsWith(path, "/owner/money-view") && Is(method, "GET"))
        {
            var view = Fixture.GetOwnerMoneyView(QueryParameter(request, "date"));
            return view is null
                ? Refuse(404, "Fixture · not loaded")
                : CfResponse.Json(view, FixtureJsonContext.Default.OwnerMoneyViewResponse);
        }

        if (EndsWith(path, "/internal/events") && Is(method, "POST"))
        {
            return await AppendQueuedEventAsync(store, request);
        }

        if (EndsWith(path, "/health") && Is(method, "GET"))
        {
            return CfResponse.Json(store.Health(), TenantJsonContext.Default.TenantHealthResponse);
        }

        if (EndsWith(path, "/backup") && Is(method, "POST"))
        {
            return await BackupAsync(store);
        }

        if (EndsWith(path, "/restore") && Is(method, "POST"))
        {
            return await RestoreAsync(store);
        }

        if (EndsWith(path, "/events"))
        {
            if (Is(method, "GET"))
            {
                return CfResponse.Json(
                    new AuditEventList(TenantId, store.ListAuditEvents()),
                    TenantJsonContext.Default.AuditEventList);
            }

            return CfResponse.MethodNotAllowed("Method not allowed");
        }

        var metaIndex = path.LastIndexOf("/meta/", StringComparison.Ordinal);
        if (metaIndex >= 0)
        {
            var key = path.Substring(metaIndex + "/meta/".Length);
            if (key.Length == 0)
            {
                return CfResponse.BadRequest("Meta · key required");
            }

            if (Is(method, "GET"))
            {
                var value = store.GetMeta(key);
                return value is null
                    ? CfResponse.NotFound("Meta · not found")
                    : CfResponse.Json(new TenantMetaResponse(key, value), TenantJsonContext.Default.TenantMetaResponse);
            }

            if (Is(method, "PUT"))
            {
                var value = await request.TextAsync();
                store.PutMeta(key, value ?? string.Empty);
                return CfResponse.Json(
                    new TenantMetaResponse(key, value ?? string.Empty),
                    TenantJsonContext.Default.TenantMetaResponse);
            }

            return CfResponse.MethodNotAllowed("Method not allowed");
        }

        if (EndsWith(path, "/connect") && Is(method, "GET"))
        {
            return OpenWebSocket(request);
        }

        return CfResponse.NotFound();
    }

    public override async Task WebSocketMessageAsync(CfWebSocket webSocket, string? text, byte[]? bytes)
    {
        if (text is not null)
        {
            if (IsTelemetrySocket(webSocket, text))
            {
                var reply = HandleTelemetryFrame(text);
                webSocket.Send(JsonSerializer.Serialize(
                    reply,
                    TelemetryJsonContext.Default.TelemetryIngestResponse));
                if (reply.Accepted || reply.Duplicate)
                {
                    await WriteTelemetrySnapshotAsync();
                }
            }
            else
            {
                webSocket.Send($"tenant:{TenantId}:{text}");
            }
        }
        else if (bytes is not null)
        {
            webSocket.Send(bytes);
        }
    }

    private bool IsTelemetrySocket(CfWebSocket webSocket, string text)
    {
        foreach (var socket in State.GetWebSockets("telemetry"))
        {
            if (ReferenceEquals(socket, webSocket) || socket.Handle == webSocket.Handle)
            {
                return true;
            }
        }
        var trimmed = text.TrimStart();
        return trimmed.StartsWith("{", StringComparison.Ordinal)
            && trimmed.Contains("\"eventId\"", StringComparison.Ordinal);
    }

    private TelemetryIngestResponse HandleTelemetryFrame(string text)
    {
        TelemetryEventRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                text,
                TelemetryJsonContext.Default.TelemetryEventRequest);
        }
        catch (JsonException)
        {
            return TelemetryIngestResponse.Refused(TelemetryStore.UnreadableError);
        }
        try
        {
            return Telemetry.Ingest(payload, TelemetryStore.GatewayActor);
        }
        catch (ConfigurationRefusalException refused)
        {
            return TelemetryIngestResponse.Refused(refused.State);
        }
    }

    private async Task<CfResponse> IngestTelemetryAsync(CfRequest request)
    {
        var body = await request.TextAsync() ?? string.Empty;
        TelemetryEventRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                TelemetryJsonContext.Default.TelemetryEventRequest);
        }
        catch (JsonException)
        {
            return CfResponse.Json(
                TelemetryIngestResponse.Refused(TelemetryStore.UnreadableError),
                TelemetryJsonContext.Default.TelemetryIngestResponse);
        }
        try
        {
            var result = Telemetry.Ingest(payload, TelemetryStore.IntakeActor);
            if (result.Accepted || result.Duplicate)
            {
                await WriteTelemetrySnapshotAsync();
            }
            return CfResponse.Json(
                result,
                TelemetryJsonContext.Default.TelemetryIngestResponse,
                result.Accepted ? 201 : 200);
        }
        catch (ConfigurationRefusalException refused)
        {
            return CfResponse.Json(
                TelemetryIngestResponse.Refused(refused.State),
                TelemetryJsonContext.Default.TelemetryIngestResponse);
        }
    }

    /// <summary>
    /// Refreshes the platform telemetry snapshot (CHIGA-D-151): the platform
    /// read aggregates R2 `ops/telemetry/&lt;tenant&gt;.json` instead of calling
    /// every tenant DO, which exceeds the Workers Free 10 ms CPU budget. The
    /// write runs after an ingest that changed the store, at most once per
    /// interval (CHIGA_TELEMETRY_SNAPSHOT_SECONDS, default 60; local 0 writes
    /// every ingest), and never fails the ingest.
    /// </summary>
    private async Task WriteTelemetrySnapshotAsync()
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            var interval = TelemetrySnapshotIntervalSeconds();
            if (interval > 0
                && DateTimeOffset.TryParse(
                    Store.GetMeta(TelemetrySnapshotMetaKey),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var last)
                && now - last < TimeSpan.FromSeconds(interval))
            {
                return;
            }
            var snapshot = Telemetry.List();
            var json = JsonSerializer.Serialize(
                snapshot,
                TelemetryJsonContext.Default.TelemetryResponse);
            using var bucket = Env.GetBucket(BackupBinding);
            await bucket.PutAsync(
                "ops/telemetry/" + TenantId.ToLowerInvariant() + ".json",
                json,
                new CfR2PutOptions
                {
                    ContentType = "application/json",
                    CustomMetadata = new Dictionary<string, string>
                    {
                        ["tenant"] = TenantId,
                    },
                });
            Store.PutMeta(
                TelemetrySnapshotMetaKey,
                now.ToString("O", CultureInfo.InvariantCulture));
        }
        catch
        {
            // The snapshot is a platform diagnostic; a failed write never fails
            // the ingest.
        }
    }

    private int TelemetrySnapshotIntervalSeconds()
    {
        var raw = Env.TryGetVar(TelemetrySnapshotVar);
        return int.TryParse(
            raw,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var seconds)
            && seconds >= 0
            ? seconds
            : TelemetrySnapshotDefaultSeconds;
    }

    private async Task<CfResponse> HandleTelemetryAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (subPath is "" or "/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(
                    session,
                    "Production.Runs.Read",
                    "Production.Batches.Read",
                    "Overview.Read",
                    "Close.DayClose.Read");
                return deniedRead ?? CfResponse.Json(
                    Telemetry.List(QueryParameter(request, "runNo")),
                    TelemetryJsonContext.Default.TelemetryResponse);
            }
            if (subPath is "/events" or "/events/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                if (!AccessCrypto.FixedTimeEquals(
                        session.CsrfToken,
                        request.Headers.Get(CsrfHeaderName)))
                {
                    return Refuse(403, "Access · not permitted");
                }
                var deniedWrite = Require(session, "Production.Runs.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                TelemetryEventRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        TelemetryJsonContext.Default.TelemetryEventRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Telemetry · unreadable");
                }
                var prepared = Telemetry.Prepare(payload);
                var now = DateTimeOffset.UtcNow;
                var envelope = new TenantEventEnvelope(
                    TenantId,
                    TelemetryKind,
                    JsonSerializer.Serialize(
                        prepared,
                        TelemetryJsonContext.Default.TelemetryEventRequest),
                    now.ToString("O", CultureInfo.InvariantCulture));
                await Env.GetQueue(EventQueue).SendJsonAsync(
                    envelope,
                    TenantJsonContext.Default.TenantEventEnvelope);
                return CfResponse.Json(
                    new TelemetryQueuedResponse(
                        true,
                        prepared.EventId ?? string.Empty,
                        prepared.Machine ?? string.Empty,
                        prepared.Channel ?? string.Empty,
                        prepared.Sequence ?? 0),
                    TelemetryJsonContext.Default.TelemetryQueuedResponse,
                    202);
            }
            if (subPath is "/connect" or "/connect/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedConnect = Require(session, "Production.Runs.Write");
                return deniedConnect ?? OpenTelemetryWebSocket(request);
            }
            return CfResponse.NotFound();
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private CfResponse OpenTelemetryWebSocket(CfRequest request)
    {
        var upgrade = request.Headers.Get("Upgrade");
        if (!string.Equals(upgrade, "websocket", StringComparison.OrdinalIgnoreCase))
        {
            return CfResponse.Error("Expected Upgrade: websocket", 426);
        }
        var pair = CfWebSocketPair.Create();
        State.AcceptWebSocket(pair.Server, new[] { "telemetry" });
        return CfResponse.WebSocketUpgrade(pair.Client);
    }

    private async Task<CfResponse> HandleAccessAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            if (subPath == "/bootstrap" && method == "POST")
            {
                var body = await request.JsonAsync(AccessJsonContext.Default.AccessBootstrapRequest);
                if (body is null)
                {
                    return Refuse(400, "Access · refused");
                }
                var user = Access.BootstrapOwner(body.Name, body.Login, body.Password, body.Prehash);
                return CfResponse.Json(user, AccessJsonContext.Default.AccessUserSummary, 201);
            }

            if (subPath == "/sessions" && method == "POST")
            {
                return await SignInAsync(request);
            }

            // Signed-out recovery (CHIGA-D-132): the forgot call never says
            // whether a login exists; the reset call spends the emailed code.
            if (subPath == "/password/forgot" && method == "POST")
            {
                return await ForgotPasswordAsync(request);
            }

            if (subPath == "/password/reset" && method == "POST")
            {
                var body = await request.JsonAsync(AccessJsonContext.Default.AccessPasswordResetRequest);
                if (body is null)
                {
                    return Refuse(400, "Access · unreadable");
                }
                Access.ResetPassword(body.Login, body.Code, body.Password, body.Prehash);
                return CfResponse.Json(
                    new AccessPasswordResetResponse(true),
                    AccessJsonContext.Default.AccessPasswordResetResponse);
            }

            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath == "/session" && method == "GET")
            {
                return CfResponse.Json(
                    new AccessSessionResponse(
                        session.User,
                        session.Permissions,
                        session.CsrfToken,
                        session.ExpiresAt),
                    AccessJsonContext.Default.AccessSessionResponse);
            }

            if (subPath == "/sign-out" && method == "POST")
            {
                Access.RevokeSession(session.SessionId);
                var response = CfResponse.Empty(204);
                response.DeleteCookie(SessionCookieName);
                return response;
            }

            // The signed-in user's own email (CHIGA-D-132): set it, send a
            // code, verify the code. Any role manages its own address.
            if (subPath == "/email")
            {
                if (method == "GET")
                {
                    var snapshot = Access.GetEmailState(session.User.Id);
                    var notice = snapshot.Pending ? "Code sent" : null;
                    return CfResponse.Json(
                        new AccessEmailDelivery(EmailState(snapshot, notice), null),
                        AccessJsonContext.Default.AccessEmailDelivery);
                }

                if (method == "POST")
                {
                    var body = await request.JsonAsync(AccessJsonContext.Default.AccessEmailRequest);
                    if (body is null)
                    {
                        return Refuse(400, "Access · unreadable");
                    }
                    var issued = Access.RequestEmailCode(session.User.Id, body.Email);
                    if (issued is null)
                    {
                        // Same address already verified: no second mail.
                        return CfResponse.Json(
                            new AccessEmailDelivery(
                                EmailState(Access.GetEmailState(session.User.Id), "Email verified"),
                                null),
                            AccessJsonContext.Default.AccessEmailDelivery);
                    }
                    var mail = AccessMail.Verify(ShopName(), issued.Email, issued.Code);
                    return CfResponse.Json(
                        new AccessEmailDelivery(EmailState(issued.Snapshot, "Code sent"), mail),
                        AccessJsonContext.Default.AccessEmailDelivery);
                }

                return Refuse(405, "Method · not available");
            }

            if (subPath == "/email/verify" && method == "POST")
            {
                var body = await request.JsonAsync(AccessJsonContext.Default.AccessEmailVerifyRequest);
                if (body is null)
                {
                    return Refuse(400, "Access · unreadable");
                }
                var snapshot = Access.VerifyEmailCode(session.User.Id, body.Code);
                return CfResponse.Json(
                    new AccessEmailDelivery(EmailState(snapshot, "Email verified"), null),
                    AccessJsonContext.Default.AccessEmailDelivery);
            }

            if (subPath == "/catalog" && method == "GET")
            {
                var denied = Require(session, AccessCatalog.RolesRead);
                return denied ?? CfResponse.Json(
                    Access.Catalog(),
                    AccessJsonContext.Default.AccessCatalogResponse);
            }

            if (subPath == "/roles")
            {
                if (method == "GET")
                {
                    var denied = Require(session, AccessCatalog.RolesRead);
                    return denied ?? CfResponse.Json(
                        Access.ListRoles(),
                        AccessJsonContext.Default.AccessRolesResponse);
                }

                if (method == "POST")
                {
                    var denied = Require(session, AccessCatalog.RolesManage);
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.JsonAsync(AccessJsonContext.Default.AccessCreateRoleRequest);
                    if (body is null)
                    {
                        return Refuse(400, "Role · refused");
                    }
                    var role = Access.CreateRole(body.Name, body.Description);
                    return CfResponse.Json(role, AccessJsonContext.Default.AccessRoleView, 201);
                }

                return Refuse(405, "Method · not available");
            }

            if (TryParseRoleMemberPath(subPath, out var memberRole, out var memberIdText))
            {
                if (method != "PUT" && method != "DELETE")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, AccessCatalog.IdentityRolesManage);
                if (denied is not null)
                {
                    return denied;
                }
                if (!long.TryParse(memberIdText, out var memberId))
                {
                    return Refuse(400, "User · refused");
                }
                var view = Access.SetMember(memberRole, memberId, method == "PUT");
                return CfResponse.Json(view, AccessJsonContext.Default.AccessRoleView);
            }

            if (TryParseRoleGrantPath(subPath, out var grantRole, out var grantPermission))
            {
                if (method != "PUT" && method != "DELETE")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, AccessCatalog.GrantsManage);
                if (denied is not null)
                {
                    return denied;
                }
                if (!AccessCatalog.IsKnown(grantPermission))
                {
                    return Refuse(400, "Permission · not found");
                }
                if (!session.Permissions.Contains(grantPermission))
                {
                    return Refuse(403, "Access · not permitted");
                }
                var view = Access.SetGrant(grantRole, grantPermission, method == "PUT");
                return CfResponse.Json(view, AccessJsonContext.Default.AccessRoleView);
            }

            if (subPath == "/users")
            {
                if (method == "GET")
                {
                    var denied = Require(session, AccessCatalog.UsersRead);
                    return denied ?? CfResponse.Json(
                        new AccessUsersResponse(Access.ListUsers()),
                        AccessJsonContext.Default.AccessUsersResponse);
                }

                if (method == "POST")
                {
                    var denied = Require(session, AccessCatalog.UsersManage);
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.JsonAsync(AccessJsonContext.Default.AccessCreateUserRequest);
                    if (body is null)
                    {
                        return Refuse(400, "User · refused");
                    }
                    var user = Access.CreateUser(body.Name, body.Login, body.Password, body.Prehash);
                    return CfResponse.Json(user, AccessJsonContext.Default.AccessUserSummary, 201);
                }

                return Refuse(405, "Method · not available");
            }

            if (TryParseUserRevokePath(subPath, out var revokeIdText))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, AccessCatalog.UsersManage);
                if (denied is not null)
                {
                    return denied;
                }
                if (!long.TryParse(revokeIdText, out var revokeId))
                {
                    return Refuse(400, "User · refused");
                }
                var revoked = Access.RevokeUserSessions(revokeId);
                return CfResponse.Json(
                    new AccessRevokeResponse(revoked),
                    AccessJsonContext.Default.AccessRevokeResponse);
            }

            return Refuse(404, "Access · not found");
        }
        catch (AccessRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
        catch (JsonException)
        {
            return Refuse(400, "Access · unreadable");
        }
    }

    private async Task<CfResponse> SignInAsync(CfRequest request)
    {
        var body = await request.JsonAsync(AccessJsonContext.Default.AccessSignInRequest);
        if (body is null)
        {
            return Refuse(401, "Credentials · invalid");
        }

        var result = Access.SignIn(
            body.Login,
            body.Password,
            request.Headers.Get("User-Agent"),
            body.Prehash,
            body.LegacyPrehash);
        if (result is null)
        {
            return Refuse(401, "Credentials · invalid");
        }

        var response = CfResponse.Json(
            new AccessSessionResponse(
                result.User,
                result.Permissions,
                result.CsrfToken,
                result.ExpiresAt),
            AccessJsonContext.Default.AccessSessionResponse);
        response.WithCookie(SessionCookieName, result.SessionToken, new CfCookieOptions
        {
            Path = "/",
            HttpOnly = true,
            Secure = true,
            SameSite = CfSameSiteMode.Lax,
            MaxAge = AccessStore.SessionLifetime,
        });
        return response;
    }

    private async Task<CfResponse> ForgotPasswordAsync(CfRequest request)
    {
        var body = await request.JsonAsync(AccessJsonContext.Default.AccessPasswordForgotRequest);
        if (body is null)
        {
            return Refuse(400, "Access · unreadable");
        }
        var issued = Access.RequestPasswordReset(body.Login);
        AccessMailMessage? mail = issued is null
            ? null
            : AccessMail.Reset(ShopName(), issued.Email, issued.Login, issued.Code);
        return CfResponse.Json(
            new AccessPasswordForgotDelivery(new AccessPasswordForgotResponse(true), mail),
            AccessJsonContext.Default.AccessPasswordForgotDelivery);
    }

    private static AccessEmailStateResponse EmailState(AccessEmailSnapshot snapshot, string? notice)
        => new(
            snapshot.Email,
            snapshot.Masked,
            snapshot.Verified,
            snapshot.VerifiedAt,
            false,
            notice);

    private string ShopName()
    {
        var configured = Store.GetMeta("name");
        return string.IsNullOrWhiteSpace(configured) ? TenantId : configured!;
    }

    private static CfResponse Refuse(int status, string state)
        => CfResponse.Json(new ApiError(state), AccessJsonContext.Default.ApiError, status);

    /// <summary>
    /// Drops the public passport cached for a batch so the next read re-projects
    /// it. KV is a cache: an unavailable binding must never fail the ledger act
    /// that triggered the invalidation.
    /// </summary>
    private async Task InvalidatePassportAsync(string? batchCode)
    {
        if (string.IsNullOrWhiteSpace(batchCode))
        {
            return;
        }
        try
        {
            using var kv = Env.GetKv(PassportBinding);
            await kv.DeleteAsync(PassportCache.Key(TenantId, batchCode));
        }
        catch
        {
            // The ledger write already committed; the KV entry expires by TTL.
        }
    }

    private async Task<CfResponse> RecordOpsErrorAsync(CfRequest request)
    {
        var body = await request.TextAsync() ?? string.Empty;
        OpsErrorRecordRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                OpsJsonContext.Default.OpsErrorRecordRequest);
        }
        catch (JsonException)
        {
            return Refuse(400, "Ops errors · unreadable");
        }
        if (payload is null)
        {
            return Refuse(400, "Ops errors · unreadable");
        }
        var status = payload.Status is >= 0 and <= 599 ? payload.Status : 500;
        var row = Errors.Record(payload.Route, status, payload.Ref);
        return CfResponse.Json(
            row,
            OpsJsonContext.Default.OpsErrorRowResponse,
            201);
    }

    private async Task<CfResponse> SweepOpsAsync(CfRequest request)
    {
        var body = await request.TextAsync() ?? string.Empty;
        OpsSweepRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                OpsJsonContext.Default.OpsSweepRequest);
        }
        catch (JsonException)
        {
            return Refuse(400, "Ops sweep · unreadable");
        }
        DateTimeOffset? at = null;
        if (!string.IsNullOrWhiteSpace(payload?.At)
            && DateTimeOffset.TryParse(
                payload!.At,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            at = parsed;
        }
        try
        {
            var result = Ops.Sweep(payload?.Schedule, at);
            return CfResponse.Json(
                result,
                OpsJsonContext.Default.OpsSweepResponse);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private CfResponse HandleOpsAlerts(CfRequest request)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            if (method != "GET")
            {
                return Refuse(405, "Method · not available");
            }
            var denied = RequireAny(
                lookup.Session,
                "Overview.Read",
                "Close.DayClose.Read",
                "Dispatch.LoadOut.Read",
                "Production.Batches.Read");
            return denied ?? CfResponse.Json(
                Ops.List(),
                OpsJsonContext.Default.OpsAlertsResponse);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private static CfResponse? Require(AccessSessionInfo session, string permission)
        => session.Permissions.Contains(permission)
            ? null
            : Refuse(403, "Access · not permitted");

    private static CfResponse? RequireAny(AccessSessionInfo session, params string[] permissions)
        => permissions.Any(session.Permissions.Contains)
            ? null
            : Refuse(403, "Access · not permitted");

    private static bool TryParseRoleGrantPath(string subPath, out string role, out string permission)
    {
        role = string.Empty;
        permission = string.Empty;
        if (!subPath.StartsWith("/roles/", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = subPath["/roles/".Length..];
        const string marker = "/grants/";
        var index = rest.IndexOf(marker, StringComparison.Ordinal);
        if (index <= 0 || index + marker.Length >= rest.Length)
        {
            return false;
        }

        role = Uri.UnescapeDataString(rest[..index]);
        permission = Uri.UnescapeDataString(rest[(index + marker.Length)..]);
        return role.Length > 0 && permission.Length > 0;
    }

    private static bool TryParseRoleMemberPath(string subPath, out string role, out string userId)
    {
        role = string.Empty;
        userId = string.Empty;
        if (!subPath.StartsWith("/roles/", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = subPath["/roles/".Length..];
        const string marker = "/members/";
        var index = rest.IndexOf(marker, StringComparison.Ordinal);
        if (index <= 0 || index + marker.Length >= rest.Length)
        {
            return false;
        }

        role = Uri.UnescapeDataString(rest[..index]);
        userId = Uri.UnescapeDataString(rest[(index + marker.Length)..]);
        return role.Length > 0 && userId.Length > 0;
    }

    private static bool TryParseUserRevokePath(string subPath, out string userId)
    {
        userId = string.Empty;
        if (!subPath.StartsWith("/users/", StringComparison.Ordinal)
            || !subPath.EndsWith("/revoke", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = subPath["/users/".Length..];
        rest = rest[..^"/revoke".Length];
        if (rest.Length == 0 || rest.Contains('/'))
        {
            return false;
        }

        userId = Uri.UnescapeDataString(rest);
        return userId.Length > 0;
    }

    private static bool IsMutation(string method)
        => method is "POST" or "PUT" or "DELETE" or "PATCH";

    private async Task<CfResponse> BackupAsync(TenantStore store)
    {
        var key = $"tenants/{TenantId}/backup.json";
        var package = Transfer.Export();
        var json = JsonSerializer.Serialize(package, BackupJsonContext.Default.TenantExportPackage);
        var bucket = Env.GetBucket(BackupBinding);
        await bucket.PutAsync(
            key,
            json,
            new CfR2PutOptions
            {
                ContentType = "application/json",
                CustomMetadata = new Dictionary<string, string>
                {
                    ["tenant"] = TenantId,
                    ["format"] = package.Format.ToString(),
                    ["schemaVersion"] = package.SchemaVersion.ToString(),
                    ["tables"] = package.TableCount.ToString(),
                    ["rows"] = package.RowCount.ToString(),
                    ["checksum"] = package.Checksum,
                },
            });
        store.RecordBackup(key, package.TakenAt);
        return CfResponse.Json(
            new TenantBackupResult(TenantId, key, package.TakenAt, package.SchemaVersion, true),
            TenantJsonContext.Default.TenantBackupResult);
    }

    private async Task<CfResponse> RestoreAsync(TenantStore store)
    {
        var key = $"tenants/{TenantId}/backup.json";
        var bucket = Env.GetBucket(BackupBinding);
        using var obj = await bucket.GetAsync(key);
        if (obj is null)
        {
            return CfResponse.NotFound("Backup · not found");
        }

        var json = await obj.TextAsync();
        var format = 0;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("format", out var formatElement)
                && formatElement.TryGetInt32(out var parsedFormat))
            {
                format = parsedFormat;
            }
        }
        catch (JsonException)
        {
            return CfResponse.BadRequest("Backup · unreadable");
        }

        if (format == TenantTransferStore.ExportFormat)
        {
            TenantExportPackage? package;
            try
            {
                package = JsonSerializer.Deserialize(
                    json,
                    BackupJsonContext.Default.TenantExportPackage);
            }
            catch (JsonException)
            {
                return CfResponse.BadRequest("Backup · unreadable");
            }
            if (package is null)
            {
                return CfResponse.BadRequest("Backup · unreadable");
            }
            try
            {
                var result = Transfer.RestoreInPlace(package, key);
                if (!result.Ok)
                {
                    return CfResponse.Error("Restore · verification failed", 409);
                }
                return CfResponse.Json(result, TenantJsonContext.Default.TenantRestoreResult);
            }
            catch (ConfigurationRefusalException refused)
            {
                return CfResponse.Error(refused.State, refused.Status);
            }
            catch (TenantIsolationException)
            {
                return CfResponse.Error("Restore · tenant mismatch", 409);
            }
            catch (InvalidOperationException)
            {
                return CfResponse.BadRequest("Restore · incompatible backup");
            }
        }

        TenantSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize(json, TenantJsonContext.Default.TenantSnapshot);
        }
        catch (JsonException)
        {
            return CfResponse.BadRequest("Backup · unreadable");
        }

        if (snapshot is null)
        {
            return CfResponse.BadRequest("Backup · unreadable");
        }

        try
        {
            var result = store.RestoreSnapshot(snapshot, key);
            return CfResponse.Json(result, TenantJsonContext.Default.TenantRestoreResult);
        }
        catch (TenantIsolationException)
        {
            return CfResponse.Error("Restore · tenant mismatch", 409);
        }
        catch (InvalidOperationException)
        {
            return CfResponse.BadRequest("Restore · incompatible backup");
        }
    }

    private async Task<CfResponse> OnboardAsync(CfRequest request)
    {
        var body = await request.TextAsync() ?? string.Empty;
        OnboardingRequest? onboarding;
        try
        {
            onboarding = JsonSerializer.Deserialize(
                body,
                ConfigurationJsonContext.Default.OnboardingRequest);
        }
        catch (JsonException)
        {
            return Refuse(400, "Setup · unreadable");
        }

        try
        {
            var response = Setup.Onboard(onboarding);
            return CfResponse.Json(
                response,
                ConfigurationJsonContext.Default.OnboardingResponse,
                201);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleOpeningAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var readDenied = Require(session, "Configuration.Settings.Read");
                return readDenied ?? CfResponse.Json(
                    Opening.Get(),
                    OpeningJsonContext.Default.OpeningSummaryResponse);
            }

            var denied = Require(session, "Configuration.Settings.Write");
            if (denied is not null)
            {
                return denied;
            }
            if (!IsMutation(method))
            {
                return Refuse(405, "Method · not available");
            }
            var body = await request.TextAsync() ?? string.Empty;
            if (segment == "/customer-debt")
            {
                var payload = DeserializeOpening(body, OpeningJsonContext.Default.OpeningCustomerDebtRequest);
                if (payload is null)
                {
                    return Refuse(400, "Opening · unreadable");
                }
                return CfResponse.Json(
                    Opening.PostCustomerDebt(payload, session.User.Name),
                    OpeningJsonContext.Default.OpeningDocumentResponse);
            }
            if (segment == "/supplier-balance")
            {
                var payload = DeserializeOpening(body, OpeningJsonContext.Default.OpeningSupplierBalanceRequest);
                if (payload is null)
                {
                    return Refuse(400, "Opening · unreadable");
                }
                return CfResponse.Json(
                    Opening.PostSupplierBalance(payload, session.User.Name),
                    OpeningJsonContext.Default.OpeningDocumentResponse);
            }
            if (segment == "/cash")
            {
                var payload = DeserializeOpening(body, OpeningJsonContext.Default.OpeningCashRequest);
                if (payload is null)
                {
                    return Refuse(400, "Opening · unreadable");
                }
                return CfResponse.Json(
                    Opening.PostCash(payload, session.User.Name),
                    OpeningJsonContext.Default.OpeningDocumentResponse);
            }
            if (segment == "/finished-goods")
            {
                var payload = DeserializeOpening(body, OpeningJsonContext.Default.OpeningFinishedGoodsRequest);
                if (payload is null)
                {
                    return Refuse(400, "Opening · unreadable");
                }
                return CfResponse.Json(
                    Opening.PostFinishedGoods(payload, session.User.Name),
                    OpeningJsonContext.Default.OpeningDocumentResponse);
            }
            if (segment == "/lock")
            {
                var lockPayload = DeserializeOpening(
                    body, OpeningJsonContext.Default.OpeningLockRequest);
                if (lockPayload is null)
                {
                    return Refuse(400, "Opening · unreadable");
                }
                return CfResponse.Json(
                    Opening.Lock(session.User.Name, lockPayload),
                    OpeningJsonContext.Default.OpeningSummaryResponse);
            }
            return Refuse(404, "Opening · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandlePricingAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken, request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var segment = subPath.TrimEnd('/');
            if (segment == "/guardrails")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.PriceLists.Read");
                    return denied ?? CfResponse.Json(
                        Pricing.ListGuardrails(QueryParameter(request, "asOf")),
                        PricingGuardrailJsonContext.Default.PricingGuardrailListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.PriceLists.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, PricingGuardrailJsonContext.Default.PricingGuardrailCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Pricing · unreadable");
                    }
                    return CfResponse.Json(
                        Pricing.CreateGuardrail(payload, session.User.Name),
                        PricingGuardrailJsonContext.Default.PricingGuardrailResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment == "/overrides")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.PriceLists.Read");
                    return denied ?? CfResponse.Json(
                        Pricing.ListOverrides(QueryParameter(request, "customer")),
                        PricingGuardrailJsonContext.Default.PriceOverrideListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, PricingGuardrailJsonContext.Default.PriceOverrideCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Pricing · unreadable");
                    }
                    return CfResponse.Json(
                        Pricing.RequestOverride(payload, session.User.Name),
                        PricingGuardrailJsonContext.Default.PriceOverrideResponse);
                }
                return Refuse(405, "Method · not available");
            }
            var parts = segment.TrimStart('/').Split('/');
            if (parts.Length == 3 && parts[0] == "overrides" && parts[2] == "decide")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.CreditOverride.Decide");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, PricingGuardrailJsonContext.Default.PriceOverrideDecisionRequest);
                if (payload is null)
                {
                    return Refuse(400, "Pricing · unreadable");
                }
                return CfResponse.Json(
                    Pricing.DecideOverride(
                        Uri.UnescapeDataString(parts[1]), payload, session.User.Name),
                    PricingGuardrailJsonContext.Default.PriceOverrideResponse);
            }
            return Refuse(404, "Pricing · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleTaxBreadthAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken, request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var segment = subPath.TrimEnd('/');
            if (segment == "/paye")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Reporting.TaxReturn.Read");
                    return denied ?? CfResponse.Json(
                        TaxBreadth.GetPaye(QueryParameter(request, "period")),
                        TaxBreadthJsonContext.Default.PayrollTaxReturnResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Reporting.TaxReturn.File");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        TaxBreadth.FilePaye(
                            QueryParameter(request, "period"), session.User.Name),
                        TaxBreadthJsonContext.Default.PayrollTaxFilingResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment == "/corporate")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Reporting.TaxReturn.Read");
                    int? rate = int.TryParse(QueryParameter(request, "taxRateBps"), out var parsedRate)
                        ? parsedRate
                        : null;
                    return denied ?? CfResponse.Json(
                        TaxBreadth.GetCorporate(QueryParameter(request, "year"), rate),
                        TaxBreadthJsonContext.Default.CorporateTaxReturnResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Reporting.TaxReturn.File");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, TaxBreadthJsonContext.Default.CorporateTaxFilingRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Corporate tax · unreadable");
                    }
                    return CfResponse.Json(
                        TaxBreadth.FileCorporate(payload, session.User.Name),
                        TaxBreadthJsonContext.Default.CorporateTaxFilingResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment == "/filings")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Reporting.TaxReturn.Read");
                return denied ?? CfResponse.Json(
                    TaxBreadth.ListFilings(),
                    TaxBreadthJsonContext.Default.TaxBreadthFilingListResponse);
            }
            return Refuse(404, "Tax return · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleRecurringAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken, request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    return denied ?? CfResponse.Json(
                        Finance.ListRecurring(),
                        FinanceJsonContext.Default.RecurringTemplateListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, FinanceJsonContext.Default.RecurringTemplateCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Recurring · unreadable");
                    }
                    return CfResponse.Json(
                        Finance.CreateRecurring(payload, session.User.Name),
                        FinanceJsonContext.Default.RecurringTemplateResponse);
                }
                return Refuse(405, "Method · not available");
            }
            var parts = segment.TrimStart('/').Split('/');
            if (parts.Length == 2 && parts[1] == "post")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, FinanceJsonContext.Default.RecurringOccurrenceRequest);
                if (payload is null)
                {
                    return Refuse(400, "Recurring · unreadable");
                }
                return CfResponse.Json(
                    Finance.PostRecurringOccurrence(
                        Uri.UnescapeDataString(parts[0]), payload, session.User.Name),
                    FinanceJsonContext.Default.RecurringOccurrenceResponse);
            }
            return Refuse(404, "Recurring · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleFixedAssetsAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken, request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    return denied ?? CfResponse.Json(
                        Finance.ListAssets(),
                        FinanceJsonContext.Default.FixedAssetListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, FinanceJsonContext.Default.FixedAssetCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Fixed asset · unreadable");
                    }
                    return CfResponse.Json(
                        Finance.RegisterAsset(payload, session.User.Name),
                        FinanceJsonContext.Default.FixedAssetResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment == "/depreciation")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, FinanceJsonContext.Default.DepreciationPostRequest);
                if (payload is null)
                {
                    return Refuse(400, "Depreciation · unreadable");
                }
                return CfResponse.Json(
                    Finance.PostDepreciation(payload, session.User.Name),
                    FinanceJsonContext.Default.DepreciationPostResponse);
            }
            return Refuse(404, "Fixed asset · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleLoansAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken, request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    return denied ?? CfResponse.Json(
                        Finance.ListLoans(),
                        FinanceJsonContext.Default.LoanListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, FinanceJsonContext.Default.LoanCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Loan · unreadable");
                    }
                    return CfResponse.Json(
                        Finance.CreateLoan(payload, session.User.Name),
                        FinanceJsonContext.Default.LoanResponse);
                }
                return Refuse(405, "Method · not available");
            }
            var parts = segment.TrimStart('/').Split('/');
            if (parts.Length == 2 && parts[1] == "payments")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, FinanceJsonContext.Default.LoanPaymentRequest);
                if (payload is null)
                {
                    return Refuse(400, "Loan · unreadable");
                }
                return CfResponse.Json(
                    Finance.PostLoanPayment(
                        Uri.UnescapeDataString(parts[0]), payload, session.User.Name),
                    FinanceJsonContext.Default.LoanPaymentResponse);
            }
            return Refuse(404, "Loan · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleConsignmentsAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    return denied ?? CfResponse.Json(
                        Consignments.List(QueryParameter(request, "customer")),
                        ConsignmentJsonContext.Default.ConsignmentListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, ConsignmentJsonContext.Default.ConsignmentSendRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Consignment · unreadable");
                    }
                    return CfResponse.Json(
                        Consignments.Send(payload, session.User.Name),
                        ConsignmentJsonContext.Default.ConsignmentHeaderResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment == "/aging")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.LoadOut.Read");
                return denied ?? CfResponse.Json(
                    Consignments.GetAging(
                        QueryParameter(request, "asOf"),
                        QueryParameter(request, "customer")),
                    ConsignmentJsonContext.Default.ConsignmentAgingResponse);
            }
            var parts = segment.TrimStart('/').Split('/');
            if (parts.Length == 1)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.LoadOut.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var header = Consignments.Get(Uri.UnescapeDataString(parts[0]));
                return header is null
                    ? Refuse(404, "Consignment · not found")
                    : CfResponse.Json(header,
                        ConsignmentJsonContext.Default.ConsignmentHeaderResponse);
            }
            if (parts.Length == 2 && parts[1] is "settle" or "return")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.LoadOut.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var consignmentNo = Uri.UnescapeDataString(parts[0]);
                var body = await request.TextAsync() ?? string.Empty;
                if (parts[1] == "settle")
                {
                    var payload = DeserializeOpening(
                        body, ConsignmentJsonContext.Default.ConsignmentSettleRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Consignment · unreadable");
                    }
                    return CfResponse.Json(
                        Consignments.Settle(consignmentNo, payload, session.User.Name),
                        ConsignmentJsonContext.Default.ConsignmentSettlementResponse);
                }
                var returnPayload = DeserializeOpening(
                    body, ConsignmentJsonContext.Default.ConsignmentReturnRequest);
                if (returnPayload is null)
                {
                    return Refuse(400, "Consignment · unreadable");
                }
                return CfResponse.Json(
                    Consignments.Return(consignmentNo, returnPayload, session.User.Name),
                    ConsignmentJsonContext.Default.ConsignmentHeaderResponse);
            }
            return Refuse(404, "Consignment · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandlePlatformTenantAsync(CfRequest request)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            if (method == "GET")
            {
                return CfResponse.Json(
                    Store.GetAdmin(),
                    TenantJsonContext.Default.TenantAdminResponse);
            }
            if (method is "POST" or "PUT")
            {
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, TenantJsonContext.Default.TenantAdminUpdateRequest);
                if (payload is null)
                {
                    return Refuse(400, "Tenant · unreadable");
                }
                var actor = request.Headers.Get("x-platform-operator");
                return CfResponse.Json(
                    Store.UpdateAdmin(payload, actor ?? payload.Actor),
                    TenantJsonContext.Default.TenantAdminResponse);
            }
            return Refuse(405, "Method · not available");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    // The platform lifecycle move (BO-02, CHIGA-D-156): the tenant store
    // validates the transition and the reason code, writes the meta and the
    // shop audit_trail row and answers with the admin record the Worker uses
    // to refresh the registry.
    private async Task<CfResponse> HandlePlatformLifecycleAsync(CfRequest request)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            if (method == "GET")
            {
                return CfResponse.Json(
                    Store.GetAdmin(),
                    TenantJsonContext.Default.TenantAdminResponse);
            }
            if (method == "POST")
            {
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, TenantJsonContext.Default.TenantLifecycleRequest);
                if (payload is null)
                {
                    return Refuse(400, "Shop state · unreadable");
                }
                var actor = request.Headers.Get("x-platform-operator");
                return CfResponse.Json(
                    Store.SetLifecycle(payload, actor ?? payload.Actor),
                    TenantJsonContext.Default.TenantAdminResponse);
            }
            return Refuse(405, "Method · not available");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    // The shop shell's state strip (any signed-in shop user): the state, the
    // label with its date, the bill line when there is one and the payment
    // instructions from the shop settings.
    private CfResponse HandleTenantStatus(CfRequest request)
    {
        var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
        if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
        {
            var state = lookup.State == AccessSessionState.Expired
                ? "Session · expired"
                : "Session · signed out";
            var refused = Refuse(401, state);
            if (lookup.State == AccessSessionState.Expired)
            {
                refused.DeleteCookie(SessionCookieName);
            }
            return refused;
        }
        var admin = Store.GetAdmin();
        var payment = Settings.Get("shop.payment_instruction", null)?.Value ?? string.Empty;
        return CfResponse.Json(
            new TenantStatusResponse(
                TenantId,
                admin.Lifecycle,
                TenantLifecycle.StatusLabel(admin.Lifecycle, admin.GraceEndsOn, admin.CloseOn),
                admin.LifecycleSince,
                admin.LifecycleInvoice,
                string.Empty,
                admin.GraceEndsOn,
                admin.CloseOn,
                payment),
            TenantJsonContext.Default.TenantStatusResponse);
    }

    private async Task<CfResponse> HandleReturnablesAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                return denied ?? CfResponse.Json(
                    Returnables.Summary(),
                    ReturnablesJsonContext.Default.ReturnablesSummaryResponse);
            }
            if (segment == "/deposits")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, ReturnablesJsonContext.Default.ReturnableDepositRequest);
                if (payload is null)
                {
                    return Refuse(400, "Returnables · unreadable");
                }
                return CfResponse.Json(
                    Returnables.Collect(payload, session.User.Name),
                    ReturnablesJsonContext.Default.ReturnablePostingResponse);
            }
            if (segment == "/returns")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                var payload = DeserializeOpening(
                    body, ReturnablesJsonContext.Default.ReturnableReturnRequest);
                if (payload is null)
                {
                    return Refuse(400, "Returnables · unreadable");
                }
                return CfResponse.Json(
                    Returnables.Return(payload, session.User.Name),
                    ReturnablesJsonContext.Default.ReturnablePostingResponse);
            }
            return Refuse(404, "Returnables · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleStatementImportAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Settings.Read");
                    return denied ?? CfResponse.Json(
                        StatementImports.ListBatches(),
                        StatementImportJsonContext.Default.StatementImportBatchListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.Settings.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, StatementImportJsonContext.Default.StatementImportRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Statement import · unreadable");
                    }
                    return CfResponse.Json(
                        StatementImports.Import(payload, session.User.Name),
                        StatementImportJsonContext.Default.StatementImportBatchResponse);
                }
                return Refuse(405, "Method · not available");
            }
            var parts = segment.TrimStart('/').Split('/');
            if (parts.Length == 1)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Configuration.Settings.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var batch = StatementImports.GetBatch(Uri.UnescapeDataString(parts[0]));
                return batch is null
                    ? Refuse(404, "Statement import · batch not found")
                    : CfResponse.Json(batch,
                        StatementImportJsonContext.Default.StatementImportBatchResponse);
            }
            if (parts.Length == 4 && parts[1] == "lines" && parts[3] is "accept" or "reject")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Configuration.Settings.Write");
                if (denied is not null)
                {
                    return denied;
                }
                if (!int.TryParse(parts[2], out var lineNo) || lineNo <= 0)
                {
                    return Refuse(422, "Statement import · line invalid");
                }
                var batchNo = Uri.UnescapeDataString(parts[0]);
                if (parts[3] == "accept")
                {
                    return CfResponse.Json(
                        StatementImports.AcceptLine(batchNo, lineNo, session.User.Name),
                        StatementImportJsonContext.Default.StatementImportBatchResponse);
                }
                var body = await request.TextAsync() ?? string.Empty;
                StatementImportLineActionRequest? payload = null;
                if (!string.IsNullOrWhiteSpace(body))
                {
                    payload = DeserializeOpening(
                        body, StatementImportJsonContext.Default.StatementImportLineActionRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Statement import · unreadable");
                    }
                }
                return CfResponse.Json(
                    StatementImports.RejectLine(batchNo, lineNo, payload, session.User.Name),
                    StatementImportJsonContext.Default.StatementImportBatchResponse);
            }
            return Refuse(404, "Statement import · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleReplenishmentAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment.Length == 0)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.GoodsReceived.Read");
                return denied ?? CfResponse.Json(
                    Replenishment.GetDashboard(QueryParameter(request, "date")),
                    ReplenishmentJsonContext.Default.ReplenishmentDashboardResponse);
            }
            if (segment is "/settings")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Stock.GoodsReceived.Read");
                    return denied ?? CfResponse.Json(
                        new ReplenishmentSettingsResponse(Replenishment.ListSettings()),
                        ReplenishmentJsonContext.Default.ReplenishmentSettingsResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Stock.GoodsReceived.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, ReplenishmentJsonContext.Default.ReplenishmentSettingRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Replenishment · unreadable");
                    }
                    return CfResponse.Json(
                        Replenishment.SetSetting(payload, session.User.Name),
                        ReplenishmentJsonContext.Default.ReplenishmentSettingResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment is "/orders")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Stock.GoodsReceived.Read");
                    return denied ?? CfResponse.Json(
                        Replenishment.ListOrders(),
                        ReplenishmentJsonContext.Default.PurchaseOrderListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Stock.GoodsReceived.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, ReplenishmentJsonContext.Default.PurchaseOrderCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Replenishment · unreadable");
                    }
                    return CfResponse.Json(
                        Replenishment.CreateOrder(payload, session.User.Name),
                        ReplenishmentJsonContext.Default.PurchaseOrderResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment.StartsWith("/orders/", StringComparison.Ordinal))
            {
                var rest = segment["/orders/".Length..];
                var sendSuffix = "/send";
                var receiveSuffix = "/receive";
                if (rest.EndsWith(sendSuffix, StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Stock.GoodsReceived.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var poNo = Uri.UnescapeDataString(rest[..^sendSuffix.Length]);
                    return CfResponse.Json(
                        Replenishment.SendOrder(poNo, session.User.Name),
                        ReplenishmentJsonContext.Default.PurchaseOrderResponse);
                }
                if (rest.EndsWith(receiveSuffix, StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Stock.GoodsReceived.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, ReplenishmentJsonContext.Default.PurchaseOrderReceiveRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Replenishment · unreadable");
                    }
                    var poNo = Uri.UnescapeDataString(rest[..^receiveSuffix.Length]);
                    return CfResponse.Json(
                        Replenishment.ReceiveOrder(poNo, payload, session.User.Name),
                        ReplenishmentJsonContext.Default.PurchaseOrderResponse);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var readDenied = Require(session, "Stock.GoodsReceived.Read");
                if (readDenied is not null)
                {
                    return readDenied;
                }
                var po = Replenishment.GetOrder(Uri.UnescapeDataString(rest));
                return po is null
                    ? Refuse(404, "Replenishment · order not found")
                    : CfResponse.Json(po, ReplenishmentJsonContext.Default.PurchaseOrderResponse);
            }
            return Refuse(404, "Replenishment · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandlePayrollAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            var segment = subPath.TrimEnd('/');
            if (segment is "/employees")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Settings.Read");
                    return denied ?? CfResponse.Json(
                        Payroll.ListEmployees(),
                        PayrollJsonContext.Default.PayrollEmployeeListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.Settings.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, PayrollJsonContext.Default.PayrollEmployeeCreateRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Payroll · unreadable");
                    }
                    return CfResponse.Json(
                        Payroll.CreateEmployee(payload, session.User.Name),
                        PayrollJsonContext.Default.PayrollEmployeeResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment is "/advances")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Settings.Read");
                    return denied ?? CfResponse.Json(
                        Payroll.ListAdvances(),
                        PayrollJsonContext.Default.PayrollAdvanceListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.Settings.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, PayrollJsonContext.Default.PayrollAdvanceRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Payroll · unreadable");
                    }
                    return CfResponse.Json(
                        Payroll.PostAdvance(payload, session.User.Name),
                        PayrollJsonContext.Default.PayrollAdvanceResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment is "/runs")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Settings.Read");
                    return denied ?? CfResponse.Json(
                        Payroll.ListRuns(),
                        PayrollJsonContext.Default.PayrollRunListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.Settings.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    var payload = DeserializeOpening(
                        body, PayrollJsonContext.Default.PayrollRunPostRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Payroll · unreadable");
                    }
                    return CfResponse.Json(
                        Payroll.PostRun(payload, session.User.Name),
                        PayrollJsonContext.Default.PayrollRunResponse);
                }
                return Refuse(405, "Method · not available");
            }
            if (segment.StartsWith("/runs/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Configuration.Settings.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var runNo = Uri.UnescapeDataString(segment["/runs/".Length..]);
                var run = Payroll.GetRun(runNo);
                return run is null
                    ? Refuse(404, "Payroll · run not found")
                    : CfResponse.Json(run, PayrollJsonContext.Default.PayrollRunResponse);
            }
            if (segment.Length == 0)
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Configuration.Settings.Read");
                return denied ?? CfResponse.Json(
                    Payroll.ListRuns(),
                    PayrollJsonContext.Default.PayrollRunListResponse);
            }
            return Refuse(404, "Payroll · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private static T? DeserializeOpening<T>(
        string body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return default;
        }
        try
        {
            return JsonSerializer.Deserialize(body, typeInfo);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private async Task<CfResponse> HandleConfigurationAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/settings" or "/settings/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Configuration.Settings.Read");
                return denied ?? CfResponse.Json(
                    Settings.List(),
                    ConfigurationJsonContext.Default.SettingsListResponse);
            }

            if (subPath.StartsWith("/settings/", StringComparison.Ordinal))
            {
                var key = Uri.UnescapeDataString(subPath["/settings/".Length..]);
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Settings.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var setting = Settings.Get(key, QueryParameter(request, "as_of"));
                    return setting is null
                        ? Refuse(404, "Settings · not found")
                        : CfResponse.Json(setting, ConfigurationJsonContext.Default.SettingResponse);
                }
                if (method == "PUT")
                {
                    var denied = Require(session, "Configuration.Settings.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    SettingPutRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ConfigurationJsonContext.Default.SettingPutRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Settings · unreadable");
                    }
                    var saved = Settings.Put(key, payload);
                    return CfResponse.Json(saved, ConfigurationJsonContext.Default.SettingResponse);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath is "/retention" or "/retention/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Retention.Read");
                    return denied ?? CfResponse.Json(
                        Retention.GetRegister(),
                        ConfigurationJsonContext.Default.RetentionRegisterResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Configuration.Retention.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    RetentionSetRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ConfigurationJsonContext.Default.RetentionSetRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Retention · unreadable");
                    }
                    var register = Retention.Set(payload, session.User.Login);
                    return CfResponse.Json(
                        register,
                        ConfigurationJsonContext.Default.RetentionRegisterResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath is "/product-lines" or "/product-lines/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.ProductLines.Read");
                    return denied ?? CfResponse.Json(
                        ProductLines.List(),
                        ConfigurationJsonContext.Default.ProductLineListResponse);
                }
                var deniedWrite = Require(session, "Configuration.ProductLines.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                ProductLineCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ConfigurationJsonContext.Default.ProductLineCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Product line · unreadable");
                }
                var created = ProductLines.Create(payload);
                return CfResponse.Json(
                    created,
                    ConfigurationJsonContext.Default.ProductLineResponse,
                    201);
            }

            if (subPath.StartsWith("/product-lines/", StringComparison.Ordinal))
            {
                var code = Uri.UnescapeDataString(subPath["/product-lines/".Length..]);
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.ProductLines.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var line = ProductLines.Get(code);
                    return line is null
                        ? Refuse(404, "Product line · not found")
                        : CfResponse.Json(line, ConfigurationJsonContext.Default.ProductLineResponse);
                }
                if (method == "PUT")
                {
                    var denied = Require(session, "Configuration.ProductLines.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    ProductLineUpdateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ConfigurationJsonContext.Default.ProductLineUpdateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Product line · unreadable");
                    }
                    var updated = ProductLines.Update(code, payload);
                    return CfResponse.Json(updated, ConfigurationJsonContext.Default.ProductLineResponse);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath is "/products" or "/products/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Products.Read");
                    return denied ?? CfResponse.Json(
                        Products.List(),
                        ConfigurationJsonContext.Default.ProductListResponse);
                }
                var deniedWrite = Require(session, "Configuration.Products.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                ProductCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ConfigurationJsonContext.Default.ProductCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Product · unreadable");
                }
                var created = Products.Create(payload);
                return CfResponse.Json(
                    created,
                    ConfigurationJsonContext.Default.ProductResponse,
                    201);
            }

            if (subPath.StartsWith("/products/", StringComparison.Ordinal))
            {
                var sku = Uri.UnescapeDataString(subPath["/products/".Length..]);
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.Products.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var product = Products.Get(sku);
                    return product is null
                        ? Refuse(404, "Product · not found")
                        : CfResponse.Json(product, ConfigurationJsonContext.Default.ProductResponse);
                }
                if (method == "PUT")
                {
                    var denied = Require(session, "Configuration.Products.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    ProductUpdateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ConfigurationJsonContext.Default.ProductUpdateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Product · unreadable");
                    }
                    var updated = Products.Update(sku, payload);
                    return CfResponse.Json(updated, ConfigurationJsonContext.Default.ProductResponse);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath is "/price-lists" or "/price-lists/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.PriceLists.Read");
                    return denied ?? CfResponse.Json(
                        PriceLists.List(QueryParameter(request, "as_of")),
                        ConfigurationJsonContext.Default.PriceListResponse);
                }
                var deniedWrite = Require(session, "Configuration.PriceLists.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                PriceListCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ConfigurationJsonContext.Default.PriceListCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Price list · unreadable");
                }
                var created = PriceLists.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    ConfigurationJsonContext.Default.PriceListItemResponse,
                    201);
            }

            if (subPath is "/tax-rates" or "/tax-rates/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.TaxRates.Read");
                    return denied ?? CfResponse.Json(
                        TaxRates.List(QueryParameter(request, "as_of")),
                        ConfigurationJsonContext.Default.TaxRateListResponse);
                }
                var deniedWrite = Require(session, "Configuration.TaxRates.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                TaxRateCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ConfigurationJsonContext.Default.TaxRateCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Tax rate · unreadable");
                }
                var created = TaxRates.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    ConfigurationJsonContext.Default.TaxRateResponse,
                    201);
            }

            if (subPath.StartsWith("/tax-rates/", StringComparison.Ordinal))
            {
                var rest = subPath["/tax-rates/".Length..];
                if (rest.EndsWith("/close", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Configuration.TaxRates.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var rawId = rest[..^"/close".Length];
                    if (!long.TryParse(rawId, out var closeId))
                    {
                        return Refuse(404, "Tax rate · not found");
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    TaxRateCloseRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ConfigurationJsonContext.Default.TaxRateCloseRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Tax rate · unreadable");
                    }
                    var closed = TaxRates.Close(closeId, payload);
                    return CfResponse.Json(closed, ConfigurationJsonContext.Default.TaxRateResponse);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Configuration.TaxRates.Read");
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                if (!long.TryParse(rest, out var rateId))
                {
                    return Refuse(404, "Tax rate · not found");
                }
                var rate = TaxRates.Get(rateId, QueryParameter(request, "as_of"));
                return rate is null
                    ? Refuse(404, "Tax rate · not found")
                    : CfResponse.Json(rate, ConfigurationJsonContext.Default.TaxRateResponse);
            }

            if (subPath is "/credit-terms" or "/credit-terms/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.CreditTerms.Read");
                    return denied ?? CfResponse.Json(
                        CreditTerms.List(
                            QueryParameter(request, "customer"),
                            QueryParameter(request, "as_of")),
                        ConfigurationJsonContext.Default.CreditTermsListResponse);
                }
                var deniedWrite = Require(session, "Configuration.CreditTerms.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                CreditTermsCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ConfigurationJsonContext.Default.CreditTermsCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Credit terms · unreadable");
                }
                var created = CreditTerms.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    ConfigurationJsonContext.Default.CreditTermsResponse,
                    201);
            }

            if (subPath is "/rate-cards" or "/rate-cards/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Configuration.RateCards.Read");
                    return denied ?? CfResponse.Json(
                        RateCards.List(QueryParameter(request, "as_of")),
                        RateCardJsonContext.Default.RateCardListResponse);
                }
                var deniedWrite = Require(session, "Configuration.RateCards.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                RateCardCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        RateCardJsonContext.Default.RateCardCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Rate card · unreadable");
                }
                var created = RateCards.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    RateCardJsonContext.Default.RateCardResponse,
                    201);
            }

            return Refuse(404, "Configuration · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleDispatchMastersAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/rider/today" or "/rider/today/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedToday = Require(session, "Rider.Today.Read");
                return deniedToday ?? CfResponse.Json(
                    RiderHandset.GetToday(
                        session.User.Login,
                        QueryParameter(request, "date")),
                    RiderHandsetJsonContext.Default.RiderTodayResponse);
            }

            if (subPath is "/rider/sync" or "/rider/sync/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedSync = Require(session, "Rider.Stops.Write");
                if (deniedSync is not null)
                {
                    return deniedSync;
                }
                var syncBody = await request.TextAsync() ?? string.Empty;
                RiderSyncRequest? syncPayload;
                try
                {
                    syncPayload = JsonSerializer.Deserialize(
                        syncBody,
                        RiderHandsetJsonContext.Default.RiderSyncRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Sync · unreadable");
                }
                return CfResponse.Json(
                    RiderHandset.Sync(
                        session.User.Login,
                        session.User.Name,
                        syncPayload),
                    RiderHandsetJsonContext.Default.RiderSyncResponse);
            }

            if (subPath is "/rider/devices" or "/rider/devices/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRegister = Require(session, "Rider.Stops.Write");
                if (deniedRegister is not null)
                {
                    return deniedRegister;
                }
                var registerBody = await request.TextAsync() ?? string.Empty;
                RiderDeviceRegisterRequest? registerPayload;
                try
                {
                    registerPayload = JsonSerializer.Deserialize(
                        registerBody,
                        RiderHandsetJsonContext.Default.RiderDeviceRegisterRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Device · unreadable");
                }
                return CfResponse.Json(
                    RiderHandset.RegisterDevice(session.User.Login, registerPayload),
                    RiderHandsetJsonContext.Default.RiderDeviceResponse,
                    201);
            }

            if (subPath.StartsWith("/rider/devices/", StringComparison.Ordinal)
                && subPath.EndsWith("/wiped", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWiped = Require(session, "Rider.Stops.Write");
                if (deniedWiped is not null)
                {
                    return deniedWiped;
                }
                var deviceId = Uri.UnescapeDataString(
                    subPath["/rider/devices/".Length..^"/wiped".Length].Trim('/'));
                return CfResponse.Json(
                    RiderHandset.AcknowledgeWipe(session.User.Login, deviceId),
                    RiderHandsetJsonContext.Default.RiderDeviceResponse);
            }

            if (subPath.StartsWith("/rider/stops/", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedStop = Require(session, "Rider.Stops.Write");
                if (deniedStop is not null)
                {
                    return deniedStop;
                }
                var stopId = Uri.UnescapeDataString(
                    subPath["/rider/stops/".Length..].Trim('/'));
                var body = await request.TextAsync() ?? string.Empty;
                RiderStopCaptureRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        RiderHandsetJsonContext.Default.RiderStopCaptureRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Stop · unreadable");
                }
                var captured = RiderHandset.RecordStop(
                    session.User.Login,
                    session.User.Name,
                    stopId,
                    payload);
                return CfResponse.Json(
                    captured,
                    RiderHandsetJsonContext.Default.RiderStopCaptureResponse,
                    201);
            }

            if (subPath is "/daily" or "/daily/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedDaily = Require(session, "Dispatch.Summary.Read");
                return deniedDaily ?? CfResponse.Json(
                    DispatchOps.GetDaily(QueryParameter(request, "date")),
                    DispatchOpsJsonContext.Default.DailyDispatchResponse);
            }

            if (subPath.StartsWith("/delivery-list/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedList = Require(session, "Production.Batches.Read");
                if (deniedList is not null)
                {
                    return deniedList;
                }
                var batchCode = Uri.UnescapeDataString(subPath["/delivery-list/".Length..]);
                return CfResponse.Json(
                    DispatchOps.GetDeliveryList(batchCode, session.User.Name),
                    DispatchOpsJsonContext.Default.DeliveryListResponse);
            }

            if (subPath is "/load-outs" or "/load-outs/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var deniedRead = Require(session, "Dispatch.LoadOut.Read");
                    return deniedRead ?? CfResponse.Json(
                        LoadOuts.List(QueryParameter(request, "date")),
                        LoadOutJsonContext.Default.LoadOutListResponse);
                }
                var deniedWrite = Require(session, "Dispatch.LoadOut.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                LoadOutCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        LoadOutJsonContext.Default.LoadOutCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Load-out · unreadable");
                }
                var created = LoadOuts.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    LoadOutJsonContext.Default.LoadOutResponse,
                    201);
            }

            if (subPath.StartsWith("/load-outs/", StringComparison.Ordinal))
            {
                var rest = subPath["/load-outs/".Length..];
                if (rest.EndsWith("/confirm", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedConfirm = Require(session, "Dispatch.LoadOut.Write");
                    if (deniedConfirm is not null)
                    {
                        return deniedConfirm;
                    }
                    var confirmTripNo = Uri.UnescapeDataString(rest[..^"/confirm".Length]);
                    var confirmed = LoadOuts.Confirm(confirmTripNo, session.User.Name);
                    return CfResponse.Json(
                        confirmed,
                        LoadOutJsonContext.Default.LoadOutResponse);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedReadOne = Require(session, "Dispatch.LoadOut.Read");
                if (deniedReadOne is not null)
                {
                    return deniedReadOne;
                }
                var tripNo = Uri.UnescapeDataString(rest);
                var loadOut = LoadOuts.Get(tripNo);
                return loadOut is null
                    ? Refuse(404, "Load-out · not found")
                    : CfResponse.Json(
                        loadOut,
                        LoadOutJsonContext.Default.LoadOutResponse);
            }

            if (subPath is "/customers" or "/customers/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    return denied ?? CfResponse.Json(
                        Customers.List(),
                        DispatchJsonContext.Default.CustomerListResponse);
                }
                var deniedWrite = Require(session, "Dispatch.Customers.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                CustomerCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        DispatchJsonContext.Default.CustomerCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Customer · unreadable");
                }
                var created = Customers.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    DispatchJsonContext.Default.CustomerResponse,
                    201);
            }

            if (subPath.StartsWith("/customers/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.LoadOut.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var code = Uri.UnescapeDataString(subPath["/customers/".Length..]);
                var customer = Customers.Get(code);
                return customer is null
                    ? Refuse(404, "Customer · not found")
                    : CfResponse.Json(
                        customer,
                        DispatchJsonContext.Default.CustomerResponse);
            }

            if (subPath is "/vehicles" or "/vehicles/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    return denied ?? CfResponse.Json(
                        Vehicles.List(),
                        DispatchJsonContext.Default.VehicleListResponse);
                }
                var deniedWrite = Require(session, "Dispatch.Vehicles.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                VehicleCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        DispatchJsonContext.Default.VehicleCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Vehicle · unreadable");
                }
                var created = Vehicles.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    DispatchJsonContext.Default.VehicleResponse,
                    201);
            }

            if (subPath.StartsWith("/vehicles/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Dispatch.LoadOut.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var plate = Uri.UnescapeDataString(subPath["/vehicles/".Length..]);
                var vehicle = Vehicles.Get(plate);
                return vehicle is null
                    ? Refuse(404, "Vehicle · not found")
                    : CfResponse.Json(
                        vehicle,
                        DispatchJsonContext.Default.VehicleResponse);
            }

            if (subPath is "/devices" or "/devices/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedDevices = RequireAny(
                    session,
                    "Dispatch.Riders.Write",
                    "Dispatch.LoadOut.Read");
                return deniedDevices ?? CfResponse.Json(
                    RiderHandset.ListDevices(),
                    RiderHandsetJsonContext.Default.RiderDeviceListResponse);
            }

            if (subPath.StartsWith("/devices/", StringComparison.Ordinal)
                && subPath.EndsWith("/revoke", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRevoke = RequireAny(
                    session,
                    "Dispatch.Riders.Write",
                    "Dispatch.LoadOut.Write");
                if (deniedRevoke is not null)
                {
                    return deniedRevoke;
                }
                var deviceId = Uri.UnescapeDataString(
                    subPath["/devices/".Length..^"/revoke".Length].Trim('/'));
                var revokeBody = await request.TextAsync() ?? string.Empty;
                RiderDeviceRevokeRequest? revokePayload = null;
                if (!string.IsNullOrWhiteSpace(revokeBody))
                {
                    try
                    {
                        revokePayload = JsonSerializer.Deserialize(
                            revokeBody,
                            RiderHandsetJsonContext.Default.RiderDeviceRevokeRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Device · unreadable");
                    }
                }
                return CfResponse.Json(
                    RiderHandset.RevokeDevice(
                        deviceId,
                        revokePayload?.Wipe,
                        session.User.Name),
                    RiderHandsetJsonContext.Default.RiderDeviceResponse);
            }

            if (subPath is "/riders" or "/riders/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    return denied ?? CfResponse.Json(
                        Riders.List(),
                        DispatchJsonContext.Default.RiderListResponse);
                }
                var deniedWrite = Require(session, "Dispatch.Riders.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                RiderCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        DispatchJsonContext.Default.RiderCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Rider · unreadable");
                }
                var created = Riders.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    DispatchJsonContext.Default.RiderResponse,
                    201);
            }

            if (subPath.StartsWith("/riders/", StringComparison.Ordinal))
            {
                var rest = subPath["/riders/".Length..];
                if (rest.EndsWith("/account", StringComparison.Ordinal))
                {
                    if (method != "PUT")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Dispatch.Riders.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var code = Uri.UnescapeDataString(rest[..^"/account".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    RiderAccountRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            DispatchJsonContext.Default.RiderAccountRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Rider · unreadable");
                    }
                    var linked = Riders.LinkAccount(code, payload);
                    return CfResponse.Json(
                        linked,
                        DispatchJsonContext.Default.RiderResponse);
                }
                if (rest.EndsWith("/active", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Dispatch.Riders.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var code = Uri.UnescapeDataString(rest[..^"/active".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    RiderActiveRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            DispatchJsonContext.Default.RiderActiveRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Rider · unreadable");
                    }
                    var changed = Riders.SetActive(code, payload);
                    return CfResponse.Json(
                        changed,
                        DispatchJsonContext.Default.RiderResponse);
                }
                if (method is not ("GET" or "PUT"))
                {
                    return Refuse(405, "Method · not available");
                }
                var riderCode = Uri.UnescapeDataString(rest);
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var rider = Riders.Get(riderCode);
                    return rider is null
                        ? Refuse(404, "Rider · not found")
                        : CfResponse.Json(rider, DispatchJsonContext.Default.RiderResponse);
                }
                var deniedUpdate = Require(session, "Dispatch.Riders.Write");
                if (deniedUpdate is not null)
                {
                    return deniedUpdate;
                }
                var updateBody = await request.TextAsync() ?? string.Empty;
                RiderUpdateRequest? updatePayload;
                try
                {
                    updatePayload = JsonSerializer.Deserialize(
                        updateBody,
                        DispatchJsonContext.Default.RiderUpdateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Rider · unreadable");
                }
                var updated = Riders.Update(riderCode, updatePayload);
                return CfResponse.Json(updated, DispatchJsonContext.Default.RiderResponse);
            }

            if (subPath is "/routes" or "/routes/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var denied = Require(session, "Dispatch.LoadOut.Read");
                    return denied ?? CfResponse.Json(
                        Routes.List(),
                        DispatchJsonContext.Default.RouteListResponse);
                }
                var deniedWrite = Require(session, "Dispatch.Routes.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                RouteCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        DispatchJsonContext.Default.RouteCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Route · unreadable");
                }
                var created = Routes.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    DispatchJsonContext.Default.RouteResponse,
                    201);
            }

            if (subPath.StartsWith("/routes/", StringComparison.Ordinal))
            {
                var rest = subPath["/routes/".Length..];
                if (rest.EndsWith("/versions", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Dispatch.Routes.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var name = Uri.UnescapeDataString(rest[..^"/versions".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    RouteVersionCreateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            DispatchJsonContext.Default.RouteVersionCreateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Route · unreadable");
                    }
                    var versioned = Routes.AddVersion(name, payload, session.User.Name);
                    return CfResponse.Json(
                        versioned,
                        DispatchJsonContext.Default.RouteResponse,
                        201);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Dispatch.LoadOut.Read");
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                var routeName = Uri.UnescapeDataString(rest);
                var route = Routes.Get(routeName);
                return route is null
                    ? Refuse(404, "Route · not found")
                    : CfResponse.Json(route, DispatchJsonContext.Default.RouteResponse);
            }

            return Refuse(404, "Dispatch · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleSalesAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/documents" or "/documents/")
            {
                if (method == "GET")
                {
                    var denied = RequireAny(session, SaleReadPermissions);
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        Sales.ListSaleDocuments(
                            QueryParameter(request, "tripNo") ?? QueryParameter(request, "trip"),
                            QueryParameter(request, "customerCode") ?? QueryParameter(request, "customer"),
                            QueryParameter(request, "docType") ?? QueryParameter(request, "type"),
                            QueryParameter(request, "date")),
                        SalesJsonContext.Default.SaleDocumentListResponse);
                }
                if (method == "POST")
                {
                    var denied = RequireAny(
                        session,
                        "Settlement.Trips.Write",
                        "Dispatch.LoadOut.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    SaleDocumentPostRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            SalesJsonContext.Default.SaleDocumentPostRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Sale document · unreadable");
                    }
                    var result = Sales.PostSegment(payload, session.User.Name);
                    return CfResponse.Json(
                        result.Document,
                        SalesJsonContext.Default.SaleDocumentResponse,
                        result.Created ? 201 : 200);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/documents/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = RequireAny(session, SaleReadPermissions);
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/documents/".Length..]);
                return CfResponse.Json(
                    Sales.GetSaleDocument(docNo),
                    SalesJsonContext.Default.SaleDocumentResponse);
            }

            if (subPath is "/credit-notes" or "/credit-notes/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Receivables.CreditNotes.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                CreditNotePostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        SalesJsonContext.Default.CreditNotePostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Credit note · unreadable");
                }
                return CfResponse.Json(
                    Sales.PostCreditNote(payload, session.User.Name),
                    SalesJsonContext.Default.CreditNoteResponse,
                    201);
            }

            if (subPath.StartsWith("/credit-notes/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = RequireAny(session, SaleReadPermissions);
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/credit-notes/".Length..]);
                return CfResponse.Json(
                    Sales.GetCreditNote(docNo),
                    SalesJsonContext.Default.CreditNoteResponse);
            }

            if (subPath is "/payments" or "/payments/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = RequireAny(
                    session,
                    "Receivables.Payments.Write",
                    "Close.DayClose.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                PaymentPostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        SalesJsonContext.Default.PaymentPostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Payment · unreadable");
                }
                return CfResponse.Json(
                    Sales.RecordPayment(payload, session.User.Name),
                    SalesJsonContext.Default.PaymentResponse,
                    201);
            }

            if (subPath.StartsWith("/payments/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = RequireAny(session, SaleReadPermissions);
                if (denied is not null)
                {
                    return denied;
                }
                var paymentNo = Uri.UnescapeDataString(subPath["/payments/".Length..]);
                return CfResponse.Json(
                    Sales.GetPayment(paymentNo),
                    SalesJsonContext.Default.PaymentResponse);
            }

            return Refuse(404, "Sale document · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleReceivablesAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/debtors" or "/debtors/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Receivables.Debtors.Read");
                if (denied is not null)
                {
                    return denied;
                }
                return CfResponse.Json(
                    Receivables.GetDebtors(
                        QueryParameter(request, "asOf") ?? QueryParameter(request, "date"),
                        QueryParameter(request, "filter"),
                        QueryParameter(request, "search") ?? QueryParameter(request, "q")),
                    ReceivablesJsonContext.Default.DebtorsResponse);
            }

            if (subPath.StartsWith("/customers/", StringComparison.Ordinal)
                && subPath.EndsWith("/statement", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = RequireAny(
                    session,
                    "Reporting.Statements.Read",
                    "Receivables.Debtors.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var code = Uri.UnescapeDataString(
                    subPath["/customers/".Length..^"/statement".Length]);
                return CfResponse.Json(
                    Receivables.GetStatement(
                        code,
                        QueryParameter(request, "from"),
                        QueryParameter(request, "to"),
                        session.User.Name),
                    ReceivablesJsonContext.Default.CustomerStatementResponse);
            }

            if (subPath is "/write-offs" or "/write-offs/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Receivables.Debtors.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        Receivables.ListWriteOffs(
                            QueryParameter(request, "customerCode") ?? QueryParameter(request, "customer"),
                            QueryParameter(request, "invoiceDocNo") ?? QueryParameter(request, "invoice")),
                        ReceivablesJsonContext.Default.WriteOffListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Close.DayClose.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    WriteOffPostRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ReceivablesJsonContext.Default.WriteOffPostRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Write-off · unreadable");
                    }
                    return CfResponse.Json(
                        Receivables.PostWriteOff(payload, session.User.Name),
                        ReceivablesJsonContext.Default.WriteOffResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/write-offs/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Receivables.Debtors.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/write-offs/".Length..]);
                return CfResponse.Json(
                    Receivables.GetWriteOff(docNo),
                    ReceivablesJsonContext.Default.WriteOffResponse);
            }

            return Refuse(404, "Receivables · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleMoneyAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/cashbook" or "/cashbook/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                return CfResponse.Json(
                    CashBook.GetCashBook(QueryParameter(request, "date")),
                    CashBookJsonContext.Default.CashBookResponse);
            }

            if (subPath is "/accounts" or "/accounts/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        CashBook.ListAccounts(),
                        CashBookJsonContext.Default.MoneyAccountListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    MoneyAccountOpenRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            CashBookJsonContext.Default.MoneyAccountOpenRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Money account · unreadable");
                    }
                    return CfResponse.Json(
                        CashBook.OpenAccount(payload, session.User.Name),
                        CashBookJsonContext.Default.MoneyAccountResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/accounts/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var code = Uri.UnescapeDataString(subPath["/accounts/".Length..]);
                return CfResponse.Json(
                    CashBook.GetAccount(code),
                    CashBookJsonContext.Default.MoneyAccountResponse);
            }

            if (subPath is "/movements" or "/movements/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        CashBook.ListMovements(
                            QueryParameter(request, "accountCode") ?? QueryParameter(request, "account"),
                            QueryParameter(request, "date")),
                        CashBookJsonContext.Default.MoneyMovementListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    MoneyMovementPostRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            CashBookJsonContext.Default.MoneyMovementPostRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Money movement · unreadable");
                    }
                    return CfResponse.Json(
                        CashBook.PostMovement(payload, session.User.Name),
                        CashBookJsonContext.Default.MoneyMovementResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/movements/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var movementNo = Uri.UnescapeDataString(subPath["/movements/".Length..]);
                return CfResponse.Json(
                    CashBook.GetMovement(movementNo),
                    CashBookJsonContext.Default.MoneyMovementResponse);
            }

            if (subPath is "/transfers" or "/transfers/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        CashBook.ListTransfers(),
                        CashBookJsonContext.Default.MoneyTransferListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    MoneyTransferPostRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            CashBookJsonContext.Default.MoneyTransferPostRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Transfer · unreadable");
                    }
                    return CfResponse.Json(
                        CashBook.PostTransfer(payload, session.User.Name),
                        CashBookJsonContext.Default.MoneyTransferResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/transfers/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var transferNo = Uri.UnescapeDataString(subPath["/transfers/".Length..]);
                return CfResponse.Json(
                    CashBook.GetTransfer(transferNo),
                    CashBookJsonContext.Default.MoneyTransferResponse);
            }

            if (subPath is "/reconciliations/open" or "/reconciliations/open/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                return CfResponse.Json(
                    CashBook.GetOpenReconciliation(
                        QueryParameter(request, "accountCode") ?? QueryParameter(request, "account"),
                        QueryParameter(request, "date")),
                    CashBookJsonContext.Default.MoneyReconciliationResponse);
            }

            if (subPath is "/reconciliations" or "/reconciliations/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Cash.CashBook.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        CashBook.ListReconciliations(
                            QueryParameter(request, "accountCode") ?? QueryParameter(request, "account"),
                            QueryParameter(request, "date")),
                        CashBookJsonContext.Default.MoneyReconciliationListResponse);
                }
                if (method == "POST")
                {
                    var denied = Require(session, "Cash.CashBook.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    MoneyReconciliationPostRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            CashBookJsonContext.Default.MoneyReconciliationPostRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Reconciliation · unreadable");
                    }
                    return CfResponse.Json(
                        CashBook.PostReconciliation(payload, session.User.Name),
                        CashBookJsonContext.Default.MoneyReconciliationResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (subPath.StartsWith("/reconciliations/", StringComparison.Ordinal)
                && subPath.EndsWith("/lock", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var reconciliationNo = Uri.UnescapeDataString(
                    subPath["/reconciliations/".Length..^"/lock".Length]);
                return CfResponse.Json(
                    CashBook.LockReconciliation(reconciliationNo, session.User.Name),
                    CashBookJsonContext.Default.MoneyReconciliationResponse);
            }

            if (subPath.StartsWith("/reconciliations/", StringComparison.Ordinal)
                && subPath.EndsWith("/accept", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.Reconciliation.Accept");
                if (denied is not null)
                {
                    return denied;
                }
                var reconciliationNo = Uri.UnescapeDataString(
                    subPath["/reconciliations/".Length..^"/accept".Length]);
                var body = await request.TextAsync() ?? string.Empty;
                MoneyReconciliationAcceptRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        CashBookJsonContext.Default.MoneyReconciliationAcceptRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Reconciliation · unreadable");
                }
                return CfResponse.Json(
                    CashBook.AcceptReconciliation(
                        reconciliationNo,
                        payload,
                        session.User.Name),
                    CashBookJsonContext.Default.MoneyReconciliationResponse);
            }

            if (subPath.StartsWith("/reconciliations/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Cash.CashBook.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var reconciliationNo = Uri.UnescapeDataString(
                    subPath["/reconciliations/".Length..]);
                return CfResponse.Json(
                    CashBook.GetReconciliation(reconciliationNo),
                    CashBookJsonContext.Default.MoneyReconciliationResponse);
            }

            return Refuse(404, "Cash book · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleApprovalsAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath.Length == 0 || subPath == "/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedList = RequireAny(
                    session,
                    "Approvals.Read",
                    "Dispatch.CreditOverride.Read",
                    "Settlement.Variance.Approve");
                return deniedList ?? CfResponse.Json(
                    Approvals.List(),
                    ApprovalJsonContext.Default.ApprovalsResponse);
            }

            if (subPath.StartsWith("/decisions/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedDecision = RequireAny(
                    session,
                    "Approvals.Read",
                    "Dispatch.CreditOverride.Read",
                    "Settlement.Variance.Approve");
                if (deniedDecision is not null)
                {
                    return deniedDecision;
                }
                var decisionNo = Uri.UnescapeDataString(subPath["/decisions/".Length..]);
                var decision = Approvals.GetDecision(decisionNo);
                return decision is null
                    ? Refuse(404, "Approval · not found")
                    : CfResponse.Json(
                        decision,
                        ApprovalJsonContext.Default.ApprovalDecisionResponse);
            }

            if (subPath.StartsWith("/credit/", StringComparison.Ordinal)
                && subPath.EndsWith("/decision", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedCredit = Require(session, "Dispatch.CreditOverride.Decide");
                if (deniedCredit is not null)
                {
                    return deniedCredit;
                }
                var requestNo = Uri.UnescapeDataString(
                    subPath["/credit/".Length..^"/decision".Length]);
                var body = await request.TextAsync() ?? string.Empty;
                ApprovalCreditDecisionRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ApprovalJsonContext.Default.ApprovalCreditDecisionRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Approval · unreadable");
                }
                return CfResponse.Json(
                    Approvals.DecideCredit(requestNo, payload, session.User.Name),
                    ApprovalJsonContext.Default.ApprovalDecisionResponse,
                    201);
            }

            if (subPath.StartsWith("/variance/", StringComparison.Ordinal)
                && subPath.EndsWith("/resolve", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedVariance = Require(session, "Settlement.Variance.Approve");
                if (deniedVariance is not null)
                {
                    return deniedVariance;
                }
                var tripNo = Uri.UnescapeDataString(
                    subPath["/variance/".Length..^"/resolve".Length]);
                var body = await request.TextAsync() ?? string.Empty;
                VarianceResolutionRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ApprovalJsonContext.Default.VarianceResolutionRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Approval · unreadable");
                }
                return CfResponse.Json(
                    Approvals.ResolveVariance(tripNo, payload, session.User.Name),
                    ApprovalJsonContext.Default.ApprovalDecisionResponse,
                    201);
            }

            return Refuse(404, "Approval · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleSettlementAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (!subPath.StartsWith("/trips/", StringComparison.Ordinal))
            {
                return Refuse(404, "Settlement · not found");
            }

            var rest = subPath["/trips/".Length..];
            if (rest.EndsWith("/post", StringComparison.Ordinal))
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                if (!AccessCrypto.FixedTimeEquals(
                        session.CsrfToken,
                        request.Headers.Get(CsrfHeaderName)))
                {
                    return Refuse(403, "Access · not permitted");
                }
                var deniedWrite = RequireAny(
                    session,
                    "Settlement.Trips.Write",
                    "Dispatch.LoadOut.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var tripNo = Uri.UnescapeDataString(rest[..^"/post".Length]);
                var body = await request.TextAsync() ?? string.Empty;
                TripSettlementPostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        SettlementJsonContext.Default.TripSettlementPostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Settlement · unreadable");
                }
                return CfResponse.Json(
                    Settlements.Post(tripNo, payload, session.User.Name),
                    SettlementJsonContext.Default.TripSettlementResponse,
                    201);
            }

            if (method != "GET")
            {
                return Refuse(405, "Method · not available");
            }
            var deniedRead = RequireAny(
                session,
                "Settlement.Trips.Read",
                "Settlement.Trips.Read.All",
                "Dispatch.LoadOut.Write");
            if (deniedRead is not null)
            {
                return deniedRead;
            }
            var document = Settlements.Get(Uri.UnescapeDataString(rest));
            return CfResponse.Json(
                document,
                SettlementJsonContext.Default.TripSettlementResponse);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleProductionAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            if ((subPath is "/runs" or "/runs/") && method == "GET")
            {
                var fixtureLookup = Access.LookupSession(request.GetCookie(SessionCookieName));
                var date = QueryParameter(request, "date");
                var fixtureRuns = Fixture.GetRuns(date);
                if (fixtureLookup.State != AccessSessionState.Valid || fixtureLookup.Session is null)
                {
                    if (fixtureRuns.Items.Count > 0)
                    {
                        return CfResponse.Json(
                            fixtureRuns,
                            FixtureJsonContext.Default.ProductionRunsResponse);
                    }
                    var state = fixtureLookup.State == AccessSessionState.Expired
                        ? "Session · expired"
                        : "Session · signed out";
                    return Refuse(401, state);
                }
                var denied = Require(fixtureLookup.Session, "Production.Runs.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var live = Production.ListRuns(date, QueryParameter(request, "status"));
                return live.Total > 0
                    ? CfResponse.Json(
                        live,
                        ProductionJsonContext.Default.ProductionRunListResponse)
                    : fixtureRuns.Items.Count > 0
                        ? CfResponse.Json(
                            fixtureRuns,
                            FixtureJsonContext.Default.ProductionRunsResponse)
                        : CfResponse.Json(
                            live,
                            ProductionJsonContext.Default.ProductionRunListResponse);
            }

            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/qa-reasons" or "/qa-reasons/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Production.Batches.Read");
                return deniedRead ?? CfResponse.Json(
                    Production.ListQaReasons(),
                    ProductionJsonContext.Default.QaReasonListResponse);
            }

            if (subPath is "/batches" or "/batches/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedBatches = Require(session, "Production.Batches.Read");
                if (deniedBatches is not null)
                {
                    return deniedBatches;
                }
                var list = Batches.ListBatches(
                    QueryParameter(request, "run"),
                    QueryParameter(request, "product"),
                    QueryParameter(request, "expiring"));
                return CfResponse.Json(
                    list,
                    ProductionJsonContext.Default.BatchListResponse);
            }

            if (subPath.StartsWith("/batches/", StringComparison.Ordinal))
            {
                var rest = subPath["/batches/".Length..];
                if (rest.EndsWith("/allocations", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedAllocation = Require(session, "Production.Runs.Write");
                    if (deniedAllocation is not null)
                    {
                        return deniedAllocation;
                    }
                    var batchCode = Uri.UnescapeDataString(
                        rest[..^"/allocations".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    BatchAllocationCreateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.BatchAllocationCreateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Batch allocation · unreadable");
                    }
                    var allocation = Batches.RecordAllocation(
                        batchCode,
                        payload,
                        session.User.Name);
                    return CfResponse.Json(
                        allocation,
                        ProductionJsonContext.Default.BatchAllocationResponse,
                        201);
                }
                if (rest.EndsWith("/recalls", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedRecall = Require(session, "Production.Releases.Manage");
                    if (deniedRecall is not null)
                    {
                        return deniedRecall;
                    }
                    var batchCode = Uri.UnescapeDataString(
                        rest[..^"/recalls".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    RecallCreateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.RecallCreateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Recall · unreadable");
                    }
                    var recall = Batches.RaiseRecall(
                        batchCode,
                        payload,
                        session.User.Name);
                    await InvalidatePassportAsync(recall.BatchCode);
                    return CfResponse.Json(
                        recall,
                        ProductionJsonContext.Default.RecallResponse,
                        201);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedTrace = Require(session, "Production.Batches.Read");
                if (deniedTrace is not null)
                {
                    return deniedTrace;
                }
                var requestedBatch = Uri.UnescapeDataString(rest);
                var trace = Batches.GetTrace(requestedBatch);
                return CfResponse.Json(
                    trace,
                    ProductionJsonContext.Default.BatchTraceResponse);
            }

            if (subPath.StartsWith("/recalls/", StringComparison.Ordinal))
            {
                var rest = subPath["/recalls/".Length..];
                if (rest.EndsWith("/close", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedClose = Require(session, "Production.Releases.Manage");
                    if (deniedClose is not null)
                    {
                        return deniedClose;
                    }
                    var closeRecallNo = Uri.UnescapeDataString(
                        rest[..^"/close".Length]);
                    return CfResponse.Json(
                        Batches.CloseRecall(closeRecallNo, session.User.Name),
                        ProductionJsonContext.Default.RecallResponse);
                }
                if (rest.EndsWith("/credit", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedCredit = Require(session, "Receivables.CreditNotes.Write");
                    if (deniedCredit is not null)
                    {
                        return deniedCredit;
                    }
                    var creditRecallNo = Uri.UnescapeDataString(
                        rest[..^"/credit".Length]);
                    return CfResponse.Json(
                        Batches.CreditRecall(creditRecallNo, session.User.Name),
                        ProductionJsonContext.Default.RecallResponse);
                }
                if (rest.EndsWith("/notices", StringComparison.Ordinal))
                {
                    var recallNo = Uri.UnescapeDataString(
                        rest[..^"/notices".Length]);
                    if (method == "GET")
                    {
                        var deniedNotices = Require(session, "Production.Batches.Read");
                        if (deniedNotices is not null)
                        {
                            return deniedNotices;
                        }
                        return CfResponse.Json(
                            Batches.GetNotices(recallNo),
                            ProductionJsonContext.Default.RecallNoticesResponse);
                    }
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedNotice = Require(session, "Production.Releases.Manage");
                    if (deniedNotice is not null)
                    {
                        return deniedNotice;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    RecallNoticeRecordRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.RecallNoticeRecordRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Recall notice · unreadable");
                    }
                    var row = Batches.RecordNotice(
                        recallNo,
                        payload,
                        session.User.Name);
                    return CfResponse.Json(
                        row,
                        ProductionJsonContext.Default.RecallNoticeRowResponse,
                        201);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRecallRead = Require(session, "Production.Batches.Read");
                if (deniedRecallRead is not null)
                {
                    return deniedRecallRead;
                }
                var requestedRecall = Uri.UnescapeDataString(rest);
                return CfResponse.Json(
                    Batches.GetRecall(requestedRecall),
                    ProductionJsonContext.Default.RecallResponse);
            }

            if (subPath is "/qc-specs" or "/qc-specs/")
            {
                if (method is not ("GET" or "POST"))
                {
                    return Refuse(405, "Method · not available");
                }
                if (method == "GET")
                {
                    var deniedRead = Require(session, "Production.Batches.Read");
                    return deniedRead ?? CfResponse.Json(
                        QcSpecs.List(QueryParameter(request, "product")),
                        ProductionJsonContext.Default.QcSpecListResponse);
                }
                var deniedWrite = Require(session, "Production.Releases.Manage");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                QcSpecCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ProductionJsonContext.Default.QcSpecCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "QC spec · unreadable");
                }
                var created = QcSpecs.Create(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    ProductionJsonContext.Default.QcSpecResponse,
                    201);
            }

            if (subPath.StartsWith("/qc-specs/", StringComparison.Ordinal))
            {
                var rest = subPath["/qc-specs/".Length..];
                if (rest.EndsWith("/corrections", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedWrite = Require(session, "Production.Releases.Manage");
                    if (deniedWrite is not null)
                    {
                        return deniedWrite;
                    }
                    var idText = Uri.UnescapeDataString(
                        rest[..^"/corrections".Length]);
                    if (!long.TryParse(idText, out var specId))
                    {
                        return Refuse(404, "QC spec · not found");
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    QcSpecCorrectionRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.QcSpecCorrectionRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "QC spec · unreadable");
                    }
                    var corrected = QcSpecs.Correct(specId, payload, session.User.Name);
                    return CfResponse.Json(
                        corrected,
                        ProductionJsonContext.Default.QcSpecResponse);
                }
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Production.Batches.Read");
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                var requestedId = Uri.UnescapeDataString(rest);
                if (!long.TryParse(requestedId, out var requestedSpecId))
                {
                    return Refuse(404, "QC spec · not found");
                }
                var spec = QcSpecs.Get(requestedSpecId);
                return spec is null
                    ? Refuse(404, "QC spec · not found")
                    : CfResponse.Json(
                        spec,
                        ProductionJsonContext.Default.QcSpecResponse);
            }

            if (subPath is "/film-norm" or "/film-norm/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Production.Runs.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var norm = Production.GetFilmNorm(QueryParameter(request, "as_of"));
                return norm is null
                    ? Refuse(404, "Run · film norm not configured")
                    : CfResponse.Json(norm, ProductionJsonContext.Default.FilmNormResponse);
            }

            if (subPath is "/reject-reasons" or "/reject-reasons/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Production.Runs.Read");
                return deniedRead ?? CfResponse.Json(
                    Production.ListRejectReasons(),
                    ProductionJsonContext.Default.RejectReasonListResponse);
            }

            if (subPath.StartsWith("/reject-reasons/", StringComparison.Ordinal))
            {
                if (method != "PUT")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = Require(session, "Production.Runs.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var code = Uri.UnescapeDataString(subPath["/reject-reasons/".Length..]);
                var body = await request.TextAsync() ?? string.Empty;
                RejectReasonRelabelRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ProductionJsonContext.Default.RejectReasonRelabelRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Reject reason · unreadable");
                }
                var saved = Production.RelabelRejectReason(code, payload, session.User.Name);
                return CfResponse.Json(
                    saved,
                    ProductionJsonContext.Default.RejectReasonResponse);
            }

            if (subPath is "/runs" or "/runs/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Production.Runs.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                ProductionRunCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        ProductionJsonContext.Default.ProductionRunCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Run · unreadable");
                }
                var created = Production.CreateRun(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    ProductionJsonContext.Default.ProductionRunResponse,
                    201);
            }

            if (subPath.StartsWith("/runs/", StringComparison.Ordinal))
            {
                var rest = subPath["/runs/".Length..];
                foreach (var decision in new[] { "release", "hold", "reject" })
                {
                    var suffix = "/" + decision;
                    if (!rest.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var runNo = Uri.UnescapeDataString(rest[..^suffix.Length]);
                    if (method == "GET" && decision == "release")
                    {
                        var deniedReleaseRead = Require(session, "Production.Batches.Read");
                        if (deniedReleaseRead is not null)
                        {
                            return deniedReleaseRead;
                        }
                        var latest = Production.GetLatestQaDecision(runNo);
                        return latest is null
                            ? Refuse(404, "QA decision · not found")
                            : CfResponse.Json(
                                latest,
                                ProductionJsonContext.Default.QaDecisionResponse);
                    }
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var deniedWrite = Require(session, "Production.Releases.Manage");
                    if (deniedWrite is not null)
                    {
                        return deniedWrite;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    QaDecisionRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.QaDecisionRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, $"QA {decision} · unreadable");
                    }
                    var result = decision switch
                    {
                        "release" => Production.ReleaseRun(runNo, payload, session.User.Name),
                        "hold" => Production.HoldRun(runNo, payload, session.User.Name),
                        _ => Production.RejectRun(runNo, payload, session.User.Name),
                    };
                    if (decision == "release")
                    {
                        await InvalidatePassportAsync(
                            Batches.FindBatchCodeForRun(runNo));
                    }
                    return CfResponse.Json(
                        result,
                        ProductionJsonContext.Default.QaDecisionResponse,
                        201);
                }
                if (rest.EndsWith("/cost-lines/from-issues", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Production.Runs.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var runNo = Uri.UnescapeDataString(
                        rest[..^"/cost-lines/from-issues".Length]);
                    var priced = Production.CostFromIssues(runNo, session.User.Name);
                    return CfResponse.Json(
                        priced,
                        ProductionJsonContext.Default.ProductionRunResponse);
                }
                if (rest.EndsWith("/cost-lines", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Production.Runs.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var runNo = Uri.UnescapeDataString(rest[..^"/cost-lines".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    RunCostLineCreateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.RunCostLineCreateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Run cost · unreadable");
                    }
                    var added = Production.AddCostLine(runNo, payload, session.User.Name);
                    return CfResponse.Json(
                        added,
                        ProductionJsonContext.Default.RunCostLineResponse,
                        201);
                }
                if (rest.EndsWith("/issues", StringComparison.Ordinal))
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Production.Runs.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var runNo = Uri.UnescapeDataString(rest[..^"/issues".Length]);
                    var body = await request.TextAsync() ?? string.Empty;
                    MaterialIssueCreateRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(
                            body,
                            ProductionJsonContext.Default.MaterialIssueCreateRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Material issue · unreadable");
                    }
                    var issue = Production.RecordMaterialIssue(runNo, payload, session.User.Name);
                    return CfResponse.Json(
                        issue,
                        ProductionJsonContext.Default.MaterialIssueResponse,
                        201);
                }

                foreach (var stage in new[] { "treated", "filled", "sealed", "packed", "submit" })
                {
                    var suffix = "/" + stage;
                    if (!rest.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var permission = stage == "submit"
                        ? "Production.Runs.Submit"
                        : "Production.Runs.Write";
                    var denied = Require(session, permission);
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var runNo = Uri.UnescapeDataString(rest[..^suffix.Length]);
                    var target = stage == "submit" ? "qa_hold" : stage;
                    var moved = Production.AdvanceRun(runNo, target, session.User.Name);
                    return CfResponse.Json(
                        moved,
                        ProductionJsonContext.Default.ProductionRunResponse);
                }

                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = Require(session, "Production.Runs.Read");
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                var requestedRun = Uri.UnescapeDataString(rest);
                var run = Production.GetRun(requestedRun);
                return run is null
                    ? Refuse(404, "Run · not found")
                    : CfResponse.Json(
                        run,
                        ProductionJsonContext.Default.ProductionRunResponse);
            }

            return Refuse(404, "Production · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleStockAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/position" or "/position/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.Position.Read");
                return denied ?? CfResponse.Json(
                    Stock.GetPosition(QueryParameter(request, "date")),
                    StockJsonContext.Default.StockPositionResponse);
            }

            if (subPath is "/materials" or "/materials/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.Position.Read");
                return denied ?? CfResponse.Json(
                    Stock.GetMaterialDay(QueryParameter(request, "date")),
                    StockJsonContext.Default.MaterialDayResponse);
            }

            if (subPath is "/goods-received" or "/goods-received/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Stock.GoodsReceived.Read");
                    return denied ?? CfResponse.Json(
                        Stock.ListGoodsReceived(QueryParameter(request, "date")),
                        StockJsonContext.Default.GoodsReceivedListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = Require(session, "Stock.GoodsReceived.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                GoodsReceivedCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        StockJsonContext.Default.GoodsReceivedCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Goods received · unreadable");
                }
                var created = Stock.RecordGoodsReceived(payload, session.User.Name);
                return CfResponse.Json(
                    created,
                    StockJsonContext.Default.GoodsReceivedResponse,
                    201);
            }

            if (subPath.StartsWith("/goods-received/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.GoodsReceived.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/goods-received/".Length..]);
                return CfResponse.Json(
                    Stock.GetGoodsReceived(docNo),
                    StockJsonContext.Default.GoodsReceivedResponse);
            }

            if (subPath is "/material-issues" or "/material-issues/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.MaterialIssues.Read");
                return denied ?? CfResponse.Json(
                    Stock.ListMaterialIssues(QueryParameter(request, "run")),
                    StockJsonContext.Default.MaterialIssueListResponse);
            }

            if (subPath.StartsWith("/material-issues/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.MaterialIssues.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/material-issues/".Length..]);
                return CfResponse.Json(
                    Stock.GetMaterialIssue(docNo),
                    StockJsonContext.Default.MaterialIssueResponse);
            }

            if (subPath is "/counts" or "/counts/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Stock.Position.Read");
                    return denied ?? CfResponse.Json(
                        Stock.ListStockCounts(QueryParameter(request, "date")),
                        StockJsonContext.Default.StockCountListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(
                    session,
                    "Stock.Counts.Write",
                    "Stock.GoodsReceived.Write",
                    "Stock.MaterialIssues.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                StockCountCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        StockJsonContext.Default.StockCountCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Stock count · unreadable");
                }
                return CfResponse.Json(
                    Stock.RecordStockCount(payload, session.User.Name),
                    StockJsonContext.Default.StockCountResponse,
                    201);
            }

            if (subPath.StartsWith("/counts/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Stock.Position.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var docNo = Uri.UnescapeDataString(subPath["/counts/".Length..]);
                return CfResponse.Json(
                    Stock.GetStockCount(docNo),
                    StockJsonContext.Default.StockCountResponse);
            }

            if (subPath is "/transfers" or "/transfers/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Stock.Position.Read");
                    return denied ?? CfResponse.Json(
                        Stock.ListTransfers(QueryParameter(request, "date")),
                        StockJsonContext.Default.StockTransferListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(
                    session,
                    "Stock.Transfers.Write",
                    "Stock.GoodsReceived.Write",
                    "Stock.MaterialIssues.Write");
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                StockTransferCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        StockJsonContext.Default.StockTransferCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Stock transfer · unreadable");
                }
                return CfResponse.Json(
                    Stock.RecordTransfer(payload, session.User.Name),
                    StockJsonContext.Default.StockTransferResponse,
                    201);
            }

            return Refuse(404, "Stock · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandlePayablesAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            string[] readPermissions =
            {
                "Reporting.Payables.Read",
                "Receivables.Debtors.Read",
                "Stock.GoodsReceived.Read",
            };
            string[] writePermissions =
            {
                "Payables.Bills.Write",
                "Receivables.CreditNotes.Write",
            };

            if (subPath is "/suppliers" or "/suppliers/")
            {
                if (method == "GET")
                {
                    var deniedRead = RequireAny(session, readPermissions);
                    return deniedRead ?? CfResponse.Json(
                        Stock.ListSuppliers(),
                        StockJsonContext.Default.SupplierListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(session, writePermissions);
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                SupplierCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        StockJsonContext.Default.SupplierCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Supplier · unreadable");
                }
                return CfResponse.Json(
                    Stock.CreateSupplier(payload, session.User.Name),
                    StockJsonContext.Default.SupplierResponse,
                    201);
            }

            if (subPath is "/register" or "/register/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(session, readPermissions);
                return deniedRead ?? CfResponse.Json(
                    Payables.GetRegister(
                        QueryParameter(request, "asOf") ?? QueryParameter(request, "date")),
                    PayablesJsonContext.Default.PayablesRegisterResponse);
            }

            if (subPath is "/bills/outstanding" or "/bills/outstanding/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(session, readPermissions);
                return deniedRead ?? CfResponse.Json(
                    Payables.GetChoice(
                        QueryParameter(request, "asOf") ?? QueryParameter(request, "date")),
                    PayablesJsonContext.Default.PayablesRegisterResponse);
            }

            if (subPath is "/payouts" or "/payouts/")
            {
                if (method == "GET")
                {
                    var deniedRead = RequireAny(session, readPermissions);
                    return deniedRead ?? CfResponse.Json(
                        Payables.ListPayouts(),
                        PayablesJsonContext.Default.PayoutListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(session, writePermissions);
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                PayoutPostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        PayablesJsonContext.Default.PayoutPostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Payout · unreadable");
                }
                return CfResponse.Json(
                    Payables.PostPayout(payload, session.User.Name),
                    PayablesJsonContext.Default.PayoutResponse,
                    201);
            }

            if (subPath.StartsWith("/payouts/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(session, readPermissions);
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                var voucherNo = Uri.UnescapeDataString(subPath["/payouts/".Length..]);
                return CfResponse.Json(
                    Payables.GetPayout(voucherNo),
                    PayablesJsonContext.Default.PayoutResponse);
            }

            if (subPath is "/bills" or "/bills/")
            {
                if (method == "GET")
                {
                    var deniedRead = RequireAny(session, readPermissions);
                    return deniedRead ?? CfResponse.Json(
                        Stock.ListBills(QueryParameter(request, "supplier")),
                        StockJsonContext.Default.SupplierBillListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(session, writePermissions);
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                SupplierBillCreateRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        StockJsonContext.Default.SupplierBillCreateRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Supplier bill · unreadable");
                }
                return CfResponse.Json(
                    Stock.RecordBill(payload, session.User.Name),
                    StockJsonContext.Default.SupplierBillResponse,
                    201);
            }

            if (subPath.StartsWith("/bills/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(session, readPermissions);
                if (deniedRead is not null)
                {
                    return deniedRead;
                }
                var docNo = Uri.UnescapeDataString(subPath["/bills/".Length..]);
                return CfResponse.Json(
                    Stock.GetBillDocument(docNo),
                    StockJsonContext.Default.SupplierBillDocumentResponse);
            }

            return Refuse(404, "Payables · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleTaxAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/return" or "/return/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Reporting.TaxReturn.Read");
                if (denied is not null)
                {
                    return denied;
                }
                return CfResponse.Json(
                    TaxReturn.GetReturn(
                        QueryParameter(request, "period"),
                        QueryParameter(request, "from"),
                        QueryParameter(request, "to")),
                    TaxReturnJsonContext.Default.TaxReturnResponse);
            }

            if (subPath is "/register" or "/register/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Reporting.TaxReturn.Read");
                if (denied is not null)
                {
                    return denied;
                }
                return CfResponse.Json(
                    TaxReturn.GetRegister(
                        QueryParameter(request, "period"),
                        QueryParameter(request, "from"),
                        QueryParameter(request, "to")),
                    TaxReturnJsonContext.Default.TaxRegisterResponse);
            }

            if (subPath is "/filings" or "/filings/")
            {
                if (method == "GET")
                {
                    var denied = Require(session, "Reporting.TaxReturn.Read");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    return CfResponse.Json(
                        TaxReturn.ListFilings(),
                        TaxReturnJsonContext.Default.TaxFilingListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                return await FileTaxReturnAsync(request, session);
            }

            if (subPath is "/return/file" or "/return/file/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                return await FileTaxReturnAsync(request, session);
            }

            if (subPath.StartsWith("/filings/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Reporting.TaxReturn.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var filingNo = Uri.UnescapeDataString(subPath["/filings/".Length..]);
                return CfResponse.Json(
                    TaxReturn.GetFiling(filingNo),
                    TaxReturnJsonContext.Default.TaxFilingResponse);
            }

            return Refuse(404, "Tax return · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> FileTaxReturnAsync(CfRequest request, AccessSessionInfo session)
    {
        var denied = Require(session, "Reporting.TaxReturn.File");
        if (denied is not null)
        {
            return denied;
        }
        var body = await request.TextAsync() ?? string.Empty;
        TaxFilingRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize(
                body,
                TaxReturnJsonContext.Default.TaxFilingRequest);
        }
        catch (JsonException)
        {
            return Refuse(400, "Tax return · unreadable");
        }
        return CfResponse.Json(
            TaxReturn.FileReturn(payload, session.User.Name),
            TaxReturnJsonContext.Default.TaxFilingResponse,
            201);
    }

    private async Task<CfResponse> HandleCloseAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            string? legacyDate = null;
            const string dayClosePrefix = "/close/day-close/";
            if (subPath.StartsWith(dayClosePrefix, StringComparison.Ordinal))
            {
                var rest = subPath[dayClosePrefix.Length..].Trim('/');
                if (rest.Length > 0 && !rest.Contains('/'))
                {
                    legacyDate = Uri.UnescapeDataString(rest);
                }
            }
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (legacyDate is not null && method == "GET"
                && (lookup.State != AccessSessionState.Valid || lookup.Session is null))
            {
                var legacy = Fixture.GetDayClose(legacyDate);
                return legacy is null
                    ? Refuse(404, "Fixture · not loaded")
                    : CfResponse.Json(legacy, FixtureJsonContext.Default.DayCloseResponse);
            }
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            if (subPath is "/close/day-close" or "/close/day-close/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Read");
                return denied ?? CfResponse.Json(
                    Close.ListDayCloses(),
                    CloseJsonContext.Default.DayCloseListResponse);
            }

            if (subPath.StartsWith("/close/day/", StringComparison.Ordinal))
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var date = Uri.UnescapeDataString(subPath["/close/day/".Length..].Trim('/'));
                return CfResponse.Json(
                    Close.GetDayClose(date),
                    CloseJsonContext.Default.DayCloseReportResponse);
            }

            if (subPath.StartsWith(dayClosePrefix, StringComparison.Ordinal))
            {
                var rest = subPath[dayClosePrefix.Length..].Trim('/');
                var slash = rest.IndexOf('/');
                var date = Uri.UnescapeDataString(slash < 0 ? rest : rest[..slash]);
                var action = slash < 0 ? string.Empty : rest[(slash + 1)..].Trim('/');
                if (action.Length == 0)
                {
                    if (method != "GET")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Close.DayClose.Read");
                    return denied ?? CfResponse.Json(
                        Close.GetDayClose(date),
                        CloseJsonContext.Default.DayCloseReportResponse);
                }
                if (action == "proof")
                {
                    if (method != "GET")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Close.DayClose.Read");
                    return denied ?? CfResponse.Json(
                        Close.GetDayProof(date),
                        CloseJsonContext.Default.DayCloseProofResponse);
                }
                if (action == "close")
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Close.DayClose.Write");
                    return denied ?? CfResponse.Json(
                        Close.CloseDay(date, session.User.Name),
                        CloseJsonContext.Default.DayCloseReportResponse);
                }
                if (action == "reopen")
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = Require(session, "Close.DayClose.Write");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var body = await request.TextAsync() ?? string.Empty;
                    CloseReasonRequest? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize(body,
                            CloseJsonContext.Default.CloseReasonRequest);
                    }
                    catch (JsonException)
                    {
                        return Refuse(400, "Day close · unreadable");
                    }
                    return CfResponse.Json(
                        Close.ReopenDay(date, payload?.Reason, session.User.Name),
                        CloseJsonContext.Default.DayCloseReportResponse);
                }
                if (action == "signatures" && method == "GET")
                {
                    var denied = Require(session, "Close.DayClose.Read");
                    return denied ?? CfResponse.Json(
                        Close.GetReportSignatures("day_close_pack", date, null),
                        CloseJsonContext.Default.ReportSignaturesResponse);
                }
                if (action is "signatures/prepare" or "signatures/approve")
                {
                    if (method != "POST")
                    {
                        return Refuse(405, "Method · not available");
                    }
                    var denied = action.EndsWith("/prepare", StringComparison.Ordinal)
                        ? RequireAny(session, "Reporting.ReportSignatures.Prepare",
                            "Reporting.TrialBalance.Read")
                        : Require(session, "Reporting.ReportSignatures.Approve");
                    if (denied is not null)
                    {
                        return denied;
                    }
                    var result = action.EndsWith("/prepare", StringComparison.Ordinal)
                        ? Close.PrepareReportSignature("day_close_pack", date, null, session.User.Name)
                        : Close.ApproveReportSignature("day_close_pack", date, null, session.User.Name);
                    return CfResponse.Json(result, CloseJsonContext.Default.ReportSignaturesResponse);
                }
                return Refuse(404, "Close · not found");
            }

            if (subPath is "/close/periods" or "/close/periods/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Read");
                return denied ?? CfResponse.Json(
                    Close.ListPeriods(),
                    CloseJsonContext.Default.PeriodCloseListResponse);
            }

            if (subPath is "/close/period" or "/close/period/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Read");
                return denied ?? CfResponse.Json(
                    Close.GetPeriodClose(QueryParameter(request, "month")),
                    CloseJsonContext.Default.PeriodCloseResponse);
            }

            if (subPath is "/close/period/close" or "/close/period/close/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Write");
                return denied ?? CfResponse.Json(
                    Close.ClosePeriod(QueryParameter(request, "month"), session.User.Name),
                    CloseJsonContext.Default.PeriodCloseResponse);
            }

            if (subPath is "/close/period/reopen" or "/close/period/reopen/")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Write");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                CloseReasonRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(body,
                        CloseJsonContext.Default.CloseReasonRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Period close · unreadable");
                }
                return CfResponse.Json(
                    Close.ReopenPeriod(QueryParameter(request, "month"), payload?.Reason, session.User.Name),
                    CloseJsonContext.Default.PeriodCloseResponse);
            }

            if (subPath is "/close/signatures" or "/close/signatures/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var denied = Require(session, "Close.DayClose.Read");
                return denied ?? CfResponse.Json(
                    Close.GetReportSignatures(
                        QueryParameter(request, "kind"),
                        QueryParameter(request, "date"),
                        QueryParameter(request, "month")),
                    CloseJsonContext.Default.ReportSignaturesResponse);
            }

            if (subPath is "/close/signatures/prepare" or "/close/signatures/approve")
            {
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var prepare = subPath.EndsWith("/prepare", StringComparison.Ordinal);
                var denied = prepare
                    ? RequireAny(session, "Reporting.ReportSignatures.Prepare",
                        "Reporting.TrialBalance.Read")
                    : Require(session, "Reporting.ReportSignatures.Approve");
                if (denied is not null)
                {
                    return denied;
                }
                var body = await request.TextAsync() ?? string.Empty;
                ReportSignatureRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(body,
                        CloseJsonContext.Default.ReportSignatureRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Report signature · unreadable");
                }
                var result = prepare
                    ? Close.PrepareReportSignature(payload?.Kind, payload?.Date, payload?.Month,
                        session.User.Name)
                    : Close.ApproveReportSignature(payload?.Kind, payload?.Date, payload?.Month,
                        session.User.Name);
                return CfResponse.Json(result, CloseJsonContext.Default.ReportSignaturesResponse);
            }

            return Refuse(404, "Close · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleReportingAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
        if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
        {
            var state = lookup.State == AccessSessionState.Expired
                ? "Session · expired"
                : "Session · signed out";
            var refused = Refuse(401, state);
            if (lookup.State == AccessSessionState.Expired)
            {
                refused.DeleteCookie(SessionCookieName);
            }
            return refused;
        }
        if (method != "GET")
        {
            return Refuse(405, "Method · not available");
        }
        var session = lookup.Session;
        try
        {
            if (subPath is "/overview" or "/overview/" or "/owner" or "/owner/")
            {
                var denied = Require(session, "Overview.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetOwnerOverview(QueryParameter(request, "date")),
                    ReportingJsonContext.Default.OwnerMoneyViewReportResponse);
            }

            if (subPath is "/reports" or "/reports/")
            {
                var denied = Require(session, "Reporting.Reports.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetCatalogue(
                        QueryParameter(request, "date") ?? QueryParameter(request, "asOf")),
                    ReportingJsonContext.Default.ReportsCatalogueResponse);
            }

            if (subPath.StartsWith("/reports/customer-statement", StringComparison.Ordinal))
            {
                var denied = Require(session, "Reporting.Reports.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var customer = subPath["/reports/customer-statement".Length..].Trim('/');
                if (customer.Length > 0)
                {
                    customer = Uri.UnescapeDataString(customer);
                }
                else
                {
                    customer = QueryParameter(request, "customer");
                }
                var from = QueryParameter(request, "from");
                var to = QueryParameter(request, "to") ?? QueryParameter(request, "asOf");
                var document = Reporting.GetCustomerStatementDocument(
                    customer, from, to, session.User.Name);
                return RenderReportDocument(request, document);
            }

            if (subPath.StartsWith("/reports/day-close-pack", StringComparison.Ordinal))
            {
                var denied = Require(session, "Reporting.Reports.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var date = subPath["/reports/day-close-pack".Length..].Trim('/');
                date = date.Length > 0
                    ? Uri.UnescapeDataString(date)
                    : QueryParameter(request, "date") ?? QueryParameter(request, "from");
                var document = Reporting.GetDayClosePackDocument(date);
                return RenderReportDocument(request, document);
            }

            if (subPath is "/reports/trial-balance" or "/reports/trial-balance/")
            {
                var denied = Require(session, "Reporting.Reports.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var document = Reporting.GetTrialBalanceDocument(
                    QueryParameter(request, "date"), QueryParameter(request, "month"));
                return RenderReportDocument(request, document);
            }

            if (subPath is "/reports/cost-trend" or "/reports/cost-trend/")
            {
                var denied = Require(session, "Reporting.Reports.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetCostTrend(
                        QueryParameter(request, "from"), QueryParameter(request, "to")),
                    ReportingJsonContext.Default.CostTrendResponse);
            }

            if (subPath is "/reports/route-margin" or "/reports/route-margin/")
            {
                var denied = Require(session, "Reporting.Reports.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetRouteMargin(
                        QueryParameter(request, "from"), QueryParameter(request, "to")),
                    ReportingJsonContext.Default.RouteMarginResponse);
            }

            if (subPath is "/reports/open-variances" or "/reports/open-variances/")
            {
                var denied = Require(session, "Reporting.Reports.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetOpenVarianceDashboard(
                        QueryParameter(request, "asOf") ?? QueryParameter(request, "to")),
                    ReportingJsonContext.Default.OpenVarianceDashboardResponse);
            }

            if (subPath.StartsWith("/reports/documents/", StringComparison.Ordinal))
            {
                var denied = Require(session, "Reporting.Reports.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var kind = Uri.UnescapeDataString(subPath["/reports/documents/".Length..].Trim('/'));
                var document = Reporting.FindDocument(
                    kind,
                    QueryParameter(request, "customer"),
                    QueryParameter(request, "from"),
                    QueryParameter(request, "to") ?? QueryParameter(request, "asOf"),
                    QueryParameter(request, "date"),
                    QueryParameter(request, "month"),
                    session.User.Name);
                return document is null
                    ? Refuse(404, "Report · document not found")
                    : RenderReportDocument(request, document);
            }

            if (subPath is "/ledger" or "/ledger/" or "/ledger/accounts" or "/ledger/accounts/")
            {
                var denied = Require(session, "Reporting.Ledger.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var account = QueryParameter(request, "account")
                    ?? QueryParameter(request, "code");
                if (subPath.EndsWith("/ledger", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(account))
                {
                    return CfResponse.Json(
                        Reporting.GetLedgerAccount(account,
                            QueryParameter(request, "from"), QueryParameter(request, "to")),
                        ReportingJsonContext.Default.LedgerAccountResponse);
                }
                return CfResponse.Json(
                    Reporting.ListLedgerAccounts(
                        QueryParameter(request, "asOf")
                        ?? QueryParameter(request, "to")
                        ?? QueryParameter(request, "date")),
                    ReportingJsonContext.Default.LedgerAccountListResponse);
            }

            if (subPath.StartsWith("/ledger/accounts/", StringComparison.Ordinal))
            {
                var denied = Require(session, "Reporting.Ledger.Read");
                if (denied is not null)
                {
                    return denied;
                }
                var code = Uri.UnescapeDataString(subPath["/ledger/accounts/".Length..].Trim('/'));
                return CfResponse.Json(
                    Reporting.GetLedgerAccount(code,
                        QueryParameter(request, "from"), QueryParameter(request, "to")),
                    ReportingJsonContext.Default.LedgerAccountResponse);
            }

            if (subPath is "/trial-balance" or "/trial-balance/")
            {
                var denied = Require(session, "Reporting.TrialBalance.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetTrialBalance(
                        QueryParameter(request, "date"), QueryParameter(request, "month")),
                    ReportingJsonContext.Default.TrialBalanceResponse);
            }

            if (subPath is "/statements" or "/statements/")
            {
                var denied = Require(session, "Reporting.Statements.Read");
                return denied ?? CfResponse.Json(
                    Reporting.GetStatements(
                        QueryParameter(request, "date"), QueryParameter(request, "month")),
                    ReportingJsonContext.Default.StatementsResponse);
            }

            return Refuse(404, "Report · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private CfResponse RenderReportDocument(CfRequest request, ReportDocumentResponse document)
    {
        var format = (QueryParameter(request, "format") ?? "json").Trim().ToLowerInvariant();
        if (format is "" or "json")
        {
            return CfResponse.Json(document, ReportingJsonContext.Default.ReportDocumentResponse);
        }
        var headers = new CfHeaders();
        var baseName = document.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? document.FileName[..^4]
            : document.FileName;
        if (format == "html")
        {
            headers.Set("content-disposition", $"attachment; filename=\"{baseName}.html\"");
            headers.Set("cache-control", "no-store");
            return CfResponse.Html(ReportDocumentRenderer.RenderHtml(document), 200, headers);
        }
        if (format == "csv")
        {
            headers.Set("content-disposition", $"attachment; filename=\"{baseName}.csv\"");
            headers.Set("cache-control", "no-store");
            return CfResponse.Text(ReportDocumentRenderer.RenderCsv(document), 200,
                "text/csv; charset=utf-8", headers);
        }
        if (format == "pdf")
        {
            headers.Set("content-disposition", $"attachment; filename=\"{baseName}.pdf\"");
            headers.Set("cache-control", "no-store");
            return CfResponse.Bytes(ReportDocumentRenderer.RenderPdf(document), 200,
                "application/pdf", headers);
        }
        throw new ConfigurationRefusalException(422, "Report · format invalid");
    }

    private async Task<CfResponse> HandleAuditAsync(CfRequest request, string path)
    {
        var method = request.Method.ToUpperInvariant();
        var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
        if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
        {
            var state = lookup.State == AccessSessionState.Expired
                ? "Session · expired"
                : "Session · signed out";
            var refused = Refuse(401, state);
            if (lookup.State == AccessSessionState.Expired)
            {
                refused.DeleteCookie(SessionCookieName);
            }
            return refused;
        }
        if (method != "GET")
        {
            return Refuse(405, "Method · not available");
        }
        var isExport = path.EndsWith("/audit/export", StringComparison.Ordinal);
        if (!(path.EndsWith("/audit", StringComparison.Ordinal)
              || path.EndsWith("/audit/", StringComparison.Ordinal)
              || path.EndsWith("/audit/trail", StringComparison.Ordinal)
              || isExport))
        {
            return Refuse(404, "Audit trail · not found");
        }
        var denied = Require(lookup.Session, "Reporting.Ledger.Read");
        if (denied is not null)
        {
            return denied;
        }
        try
        {
            if (isExport)
            {
                return HandleAuditExport(request);
            }
            int? limit = null;
            var rawLimit = QueryParameter(request, "limit");
            if (!string.IsNullOrWhiteSpace(rawLimit))
            {
                if (!int.TryParse(rawLimit, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                    || parsed <= 0)
                {
                    return Refuse(422, "Audit trail · limit invalid");
                }
                limit = parsed;
            }
            return CfResponse.Json(
                Close.GetAuditTrail(
                    QueryParameter(request, "from"),
                    QueryParameter(request, "to"),
                    limit),
                CloseJsonContext.Default.AuditTrailResponse);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private CfResponse HandleAuditExport(CfRequest request)
    {
        var format = (QueryParameter(request, "format") ?? "json").Trim().ToLowerInvariant();
        if (format is not ("json" or "csv"))
        {
            return Refuse(422, "Audit export · format invalid");
        }
        var export = Close.ExportAudit(
            TenantId,
            QueryParameter(request, "from"),
            QueryParameter(request, "to"));
        if (format == "csv")
        {
            var headers = new CfHeaders();
            headers.Set("content-disposition", "attachment; filename=\"AUD-0001.csv\"");
            headers.Set("cache-control", "no-store");
            headers.Set("x-audit-checksum", export.Checksum);
            headers.Set("x-audit-rows", export.RowCount.ToString(CultureInfo.InvariantCulture));
            return CfResponse.Text(
                AuditExportCsv.Render(export.Rows),
                200,
                "text/csv; charset=utf-8",
                headers);
        }
        return CfResponse.Json(export, BackupJsonContext.Default.AuditExportResponse);
    }

    private async Task<CfResponse> ExportBackupAsync(CfRequest request)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            if (method != "GET")
            {
                return Refuse(405, "Method · not available");
            }
            var denied = RequireAny(
                lookup.Session,
                "Overview.Read",
                "Reporting.Ledger.Read",
                "Close.DayClose.Read");
            if (denied is not null)
            {
                return denied;
            }
            var headers = new CfHeaders();
            headers.Set("cache-control", "no-store");
            headers.Set(
                "content-disposition",
                $"attachment; filename=\"{TenantId}-export.json\"");
            return CfResponse.Json(
                Transfer.Export(),
                BackupJsonContext.Default.TenantExportPackage,
                200,
                headers);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> ImportBackupAsync(CfRequest request)
    {
        var body = await request.TextAsync() ?? string.Empty;
        TenantExportPackage? package;
        try
        {
            package = JsonSerializer.Deserialize(
                body,
                BackupJsonContext.Default.TenantExportPackage);
        }
        catch (JsonException)
        {
            return Refuse(400, "Backup · unreadable");
        }
        try
        {
            var result = Transfer.Import(package);
            return CfResponse.Json(
                result,
                BackupJsonContext.Default.TenantImportResult,
                201);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleRetentionPurgeAsync(CfRequest request)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }
            var session = lookup.Session;
            if (method != "POST")
            {
                return Refuse(405, "Method · not available");
            }
            if (!AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }
            var denied = Require(session, "Configuration.Retention.Write");
            if (denied is not null)
            {
                return denied;
            }
            return CfResponse.Json(
                Retention.CheckPurge(),
                BackupJsonContext.Default.RetentionPurgeResponse);
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> HandleUtilitiesAsync(CfRequest request, string subPath)
    {
        var method = request.Method.ToUpperInvariant();
        try
        {
            var lookup = Access.LookupSession(request.GetCookie(SessionCookieName));
            if (lookup.State != AccessSessionState.Valid || lookup.Session is null)
            {
                var state = lookup.State == AccessSessionState.Expired
                    ? "Session · expired"
                    : "Session · signed out";
                var refused = Refuse(401, state);
                if (lookup.State == AccessSessionState.Expired)
                {
                    refused.DeleteCookie(SessionCookieName);
                }
                return refused;
            }

            var session = lookup.Session;
            if (IsMutation(method) && !AccessCrypto.FixedTimeEquals(
                    session.CsrfToken,
                    request.Headers.Get(CsrfHeaderName)))
            {
                return Refuse(403, "Access · not permitted");
            }

            string[] readPermissions =
            {
                "Reporting.Payables.Read",
                "Receivables.Debtors.Read",
                "Stock.GoodsReceived.Read",
            };
            string[] writePermissions =
            {
                "Payables.Bills.Write",
                "Receivables.CreditNotes.Write",
            };

            if (subPath is "" or "/")
            {
                if (method != "GET")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedRead = RequireAny(session, readPermissions);
                return deniedRead ?? CfResponse.Json(
                    Payables.GetUtilityMonth(
                        QueryParameter(request, "month"),
                        QueryParameter(request, "asOf") ?? QueryParameter(request, "date"),
                        QueryParameter(request, "from"),
                        QueryParameter(request, "to")),
                    PayablesJsonContext.Default.UtilityMonthResponse);
            }

            if (subPath is "/schedules" or "/schedules/")
            {
                if (method == "GET")
                {
                    var deniedRead = RequireAny(session, readPermissions);
                    return deniedRead ?? CfResponse.Json(
                        Payables.ListSchedules(),
                        PayablesJsonContext.Default.UtilityScheduleListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(session, writePermissions);
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                UtilitySchedulePostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        PayablesJsonContext.Default.UtilitySchedulePostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Utility schedule · unreadable");
                }
                return CfResponse.Json(
                    Payables.PostSchedule(payload, session.User.Name),
                    PayablesJsonContext.Default.UtilityScheduleResponse,
                    201);
            }

            if (subPath is "/accruals" or "/accruals/")
            {
                if (method == "GET")
                {
                    var deniedRead = RequireAny(session, readPermissions);
                    return deniedRead ?? CfResponse.Json(
                        Payables.ListAccruals(),
                        PayablesJsonContext.Default.UtilityAccrualListResponse);
                }
                if (method != "POST")
                {
                    return Refuse(405, "Method · not available");
                }
                var deniedWrite = RequireAny(session, writePermissions);
                if (deniedWrite is not null)
                {
                    return deniedWrite;
                }
                var body = await request.TextAsync() ?? string.Empty;
                UtilityAccrualPostRequest? payload;
                try
                {
                    payload = JsonSerializer.Deserialize(
                        body,
                        PayablesJsonContext.Default.UtilityAccrualPostRequest);
                }
                catch (JsonException)
                {
                    return Refuse(400, "Utility accrual · unreadable");
                }
                return CfResponse.Json(
                    Payables.PostAccrual(payload, session.User.Name),
                    PayablesJsonContext.Default.UtilityAccrualResponse,
                    201);
            }

            return Refuse(404, "Utilities · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private async Task<CfResponse> LoadFixtureAsync(CfRequest request)
    {
        try
        {
            var body = await request.TextAsync();
            var result = Fixture.Load(body ?? string.Empty);
            return CfResponse.Json(result, FixtureJsonContext.Default.FixtureLoadResponse);
        }
        catch (FixtureRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private static string? QueryParameter(CfRequest request, string name)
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

    private async Task<CfResponse> AppendQueuedEventAsync(TenantStore store, CfRequest request)
    {
        var envelope = await request.JsonAsync(TenantJsonContext.Default.TenantEventEnvelope);
        if (envelope is null || string.IsNullOrWhiteSpace(envelope.Kind))
        {
            return CfResponse.BadRequest("Event · unreadable");
        }

        if (!string.Equals(envelope.Tenant, TenantId, StringComparison.Ordinal))
        {
            return CfResponse.Error("Event · tenant mismatch", 409);
        }

        var row = store.AppendAuditEvent(envelope.Kind, envelope.Payload ?? string.Empty);
        return CfResponse.Json(row, TenantJsonContext.Default.AuditEventRow, 201);
    }

    private CfResponse OpenWebSocket(CfRequest request)
    {
        var upgrade = request.Headers.Get("Upgrade");
        if (!string.Equals(upgrade, "websocket", StringComparison.OrdinalIgnoreCase))
        {
            return CfResponse.Error("Expected Upgrade: websocket", 426);
        }

        var pair = CfWebSocketPair.Create();
        State.AcceptWebSocket(pair.Server, new[] { "tenant" });
        return CfResponse.WebSocketUpgrade(pair.Client);
    }

    private static bool EndsWith(string path, string suffix)
        => path.EndsWith(suffix, StringComparison.Ordinal);

    private static bool Is(string method, string expected)
        => string.Equals(method, expected, StringComparison.OrdinalIgnoreCase);
}
