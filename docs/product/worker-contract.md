# Chiga worker contract — W0-02/W0-03/W0-04/W0-05/W1-01/W1-02/W1-03/W1-04/W2-01/W2-02/W2-03/W2-04/W2-05/W2-06/W2-07/W3-01/W3-02/W3-03/W3-04/W3-05/W4-01/W4-02/W4-03/W4-04/W4-05/W4-06/W5-01/W5-02/W6-01/W6-02/W6-03/W6-04/W6-05/W6-10

**Stack:** SharpFlare 0.2.1 on .NET 10 (`net10.0-netwasm`), Wrangler 4.176.0
(`workerd` locally), FigCraft 0.20.0.
**Solution:** `Chiga.slnx` — `src/Chiga.Core` (`net10.0` domain), 
`src/Chiga.Worker` (SharpFlare worker), `tests/Chiga.Tests` (xUnit +
`Microsoft.Data.Sqlite` 10.0.16).

## Bindings (`src/Chiga.Worker/wrangler.jsonc`)

| Binding | Kind | Config |
| --- | --- | --- |
| `TENANTS` | Durable Object | class `TenantDurableObject`, SQLite migration `v1` (`new_sqlite_classes`) |
| `PLATFORM` | Durable Object | class `PlatformDurableObject`, SQLite migration `v2` (`new_sqlite_classes`); singleton `platform`; holds the platform ledgers — `platform_approvals`, `platform_audit`, `platform_lifecycle_events` (BO-01, CHIGA-D-156) |
| `BACKUPS` | R2 bucket | `chiga-backups`; backups at `tenants/<tenant>/backup.json`, telemetry snapshots at `ops/telemetry/<tenant>.json`, cron heartbeat at `ops/cron-heartbeat.json` |
| `EVENTS` | Queue producer + consumer | queue `chiga-events`; max batch 10, timeout 1s |
| `PASSPORTS` | KV namespace | `chiga-passports`; public passport cache keys `passport:v1:<tenant>:<batchCode>`, TTL 300 s (W6-01) |
| `OPS` | KV namespace | `chiga-ops`; tenant registry `ops:tenant:<tenant>` written on onboarding, read by the cron fanout and the watchdog (W6-02); the value is a `TenantRegistryRecord { name, plan, suspended, suspendedReason, suspendedAt, suspendedBy, updatedAt, updatedBy, pendingSync, lifecycle, lifecycleSince, lifecycleReason, lifecycleInvoice, graceEndsOn, closeOn, createdAt, ownerName, ownerEmail }` JSON — the platform tenant list and detail read it instead of calling each tenant DO (CHIGA-D-151), and platform `edit` writes it in the Worker and queues a `tenant.admin.sync` `TenantEventEnvelope` (`pendingSync` holds the merged `TenantAdminUpdateRequest` still to apply) instead of waiting on a tenant DO (CHIGA-D-152); lifecycle moves are applied in the tenant store and the registry is refreshed from its answer (CHIGA-D-156); a legacy `"1"` value reads as a fallback row, and a record without `lifecycle` reads `suspended` when its suspension flag is set and `active` otherwise |
| `ASSETS` | Static Assets | directory `./public`, `not_found_handling: "single-page-application"`, selective `run_worker_first` = the `ShellPolicy` bypass prefixes only (`/api`, `/health`, `/passport` and `/*`; CHIGA-D-157/159). Static files are asset-first, every client route answers `index.html` from the single-page-application fallback, and `public/_redirects` proxies `/index.html` to `/` with a 200 — no page load invokes the Worker; `public/_headers` carries the `ShellPolicy` headers, cache policy (exact icon rules) and content types |
| triggers | Cron | `0 6 * * *` |
| WebSocket | Worker/DO fetch | `GET /api/v1/tenants/:tenant/connect` with `Upgrade: websocket` |

## Tenant Durable Object

One object per tenant via `env.GetDurableObject("TENANTS").GetByName(tenant)`.
Its SQLite database is the tenant boundary; no query crosses tenants.

Migrations (`TenantMigrations`, applied in order, recorded in
`schema_migrations`):

1. `0001 tenant_meta` — `tenant_meta(key, value, updated_at)`
2. `0002 audit_events` — `audit_events(id, kind, payload, created_at)`
3. `0003 backup_checks` — `backup_checks(id, kind, object_key, checked_at, ok)`
4. `0004 access` — `access_users`, `access_roles`, `access_role_grants`,
   `access_user_roles`, `access_sessions` (plus `idx_access_sessions_token`)
5. `0005 fixture_day` — `fixture_days`, `fixture_runs`, `fixture_trips`,
   `fixture_debtors` (the accepted Ashaiman Tuesday day and its acceptance
   surfaces)
6. `0006 configuration` — `configuration_settings` (key, effective_from,
   value, authority, created_at, updated_at), `configuration_retention_policies`
   (id, record_class, period_months, effective_from, authority, note, set_by,
   created_at) plus `idx_retention_class`, `configuration_product_lines`,
   `configuration_products`, `configuration_price_items`, `money_accounts`
7. `0007 pricing_tax_credit` — `configuration_price_actors` (created_by per
   `configuration_price_items` row), `configuration_tax_rates`,
   `configuration_tax_rate_parts`, `configuration_credit_terms` plus
   `idx_price_items_window`, `idx_tax_rates_line` and
   `idx_credit_terms_customer`
8. `0008 dispatch_masters` — `dispatch_customers`, `dispatch_vehicles`,
   `dispatch_riders`, `dispatch_routes`, `dispatch_route_versions`,
   `dispatch_route_stops`, `dispatch_trip_snapshots`,
   `dispatch_trip_snapshot_stops` plus `idx_route_stops_customer` and
   `idx_trip_snapshots_rider`
9. `0009 production_runs` — `production_runs`, `production_run_transitions`,
   `production_material_issues`, `production_material_issue_lines` plus
   `idx_production_runs_date`, `idx_production_transitions_run` and
   `idx_material_issues_run`
10. `0010 production_costing` — `configuration_rate_cards`,
    `production_run_cost_lines`, `production_reject_reasons`,
    `production_run_rejects` plus `idx_rate_cards_code`,
    `idx_run_cost_lines_run` and `idx_run_rejects_run`
11. `0011 qa_release` — `production_qc_specs`, `production_qc_spec_tests`,
    `production_qa_decisions`, `production_qa_checks` plus
    `idx_qc_spec_tests_code`, `idx_qa_decisions_run` and
    `idx_qa_checks_decision`
12. `0012 batch_traceability` — `production_batches`,
    `production_batch_allocations`, `production_recalls`,
    `production_recall_notices` plus `idx_batches_expiry`,
    `idx_batch_allocations_batch`, `idx_batch_allocations_stop`,
    `idx_recalls_batch` and `idx_recall_notices_recall`/
    `idx_recall_notices_stop`; backfills released runs into batches
13. `0013 recall_credits` — `production_recall_credits` (one row per settled
    stop, document number, kind, settled bags, gross/tax/refund/loss at cost,
    currency, business date, poster) plus `idx_recall_credits_recall`,
    unique `idx_recall_credits_stop_kind` and append-only triggers on credits
    and recall notices
14. `0014 material_ledger` — `payables_suppliers`, `stock_goods_received`,
    `stock_goods_received_lines`, `stock_movements`, `payables_supplier_bills`
    and `payables_supplier_bill_lines` plus goods-received/movement/supplier
    bill indexes and append-only triggers on stock movements
15. `0015 stock_count_transfer` — `stock_counts`, `stock_count_lines` and
    `stock_transfers` plus `idx_stock_counts_date`,
    `idx_stock_count_lines_doc`, `idx_stock_transfers_date` and append-only
    triggers on all three tables
16. `0016 load_out` — `dispatch_load_outs`, `dispatch_load_out_stops`,
    `dispatch_load_out_batches` and `dispatch_credit_requests` plus
    load-out date/customer/request indexes and append-only triggers on batch
    allocations and credit requests
17. `0017 trip_settlement` — `trip_settlements`, `trip_settlement_stops` and
    `trip_settlement_batches` plus date/trip indexes and append-only triggers on
    all three tables (the locked posted settlement document)
18. `0018 approvals` — `approval_decisions` (append-only decision with unique
    subject per kind) plus `idx_approval_decisions_subject`,
    `idx_approval_decisions_kind` and append-only triggers on decisions
19. `0019 sale_documents` — `sale_documents`, `sale_document_lines`,
    `sale_document_batches`, `credit_notes`, `customer_payments` and
    `payment_allocations` plus document/customer/batch/invoice/payment indexes
    and append-only triggers on all six tables
20. `0020 cash_book` — `money_movements`, `money_transfers`,
    `money_reconciliations`, `money_reconciliation_locks` and
    `money_reconciliation_acceptances` plus account/date/transfer/reconciliation
    indexes, a unique movement source index and append-only triggers on all five
    tables
21. `0021 receivables` — `receivable_write_offs` (append-only, snapshotting
    invoice/customer/outstanding/debtors before/after, reason/note and actor) plus
    invoice/customer indexes, append-only triggers and
    `customer_payments.writeoff_minor`
22. `0022 payables_utilities` — `payables_payouts` (append-only payout with
    bill/supplier snapshot, account/name/kind, amount/discount, before/after
    bill/payables/cash, business date, reference/note, poster/time),
    `utility_schedules` (append-only schedule register), `utility_accruals`
    (append-only service-period accrual with source bill/quantity/unit/amount),
    `utility_accrual_reversals` (append-only reversal with bill/actual/difference)
    and `utility_difference_docs` (append-only difference document), plus indexes
    and append-only triggers on all five
23. `0023 tax_return` — `tax_filings` (append-only filing snapshot with unique
    `period_key`, period dates, basis/currency, return value/base and output/
    input/claimable/withholding/net totals, line count, note and filed by/time)
    plus `idx_tax_filings_period` and append-only triggers on the filing lock
24. `0024 close_audit` — `day_closes` (per-date status/attempt/as-of/closer/
    snapshot/reopen fields), append-only `day_close_attempts` (business date,
    attempt, closer/time, bags and money identities, snapshot JSON),
    append-only `day_close_reopens` (reason, reopener/time), `period_snapshots`
    (period key, start/end, status, revision, mapping version, currency,
    debit/credit/difference, receivables, documents/blockers JSON, closer/
    reopener audit), append-only `period_reopens`, append-only
    `report_signatures` (unique kind/period/role signature with prepared/
    approved actors and times) and append-only `audit_trail`, plus indexes and
    no-update/no-delete triggers on the append-only log tables
25. `0025 rider_handset` — append-only `dispatch_rider_stop_events` keyed by
    `client_event_id` (device, trip/stop/customer snapshots, kind, payment_mode,
    bags, amount_minor, reason, note, status, request_no, local_seq, occurred_at,
    received_at, received_by) plus `idx_rider_stop_events_trip_stop`,
    `idx_rider_stop_events_status` and no-update/no-delete triggers
26. `0026 rider_sync` — `dispatch_rider_devices` (`device_id` primary key,
    rider code/name, label, platform, app_version, status, registered/last seen,
    revoked at/by, wipe requested at/by, wiped_at) and append-only
    `dispatch_rider_stop_suggestions` (client_event_id primary key, device/trip/
    stop/customer snapshots, kind/mode/bags/amount, reason, note, local_seq,
    occurred_at, winner snapshot, status, received_at/by) plus rider/status and
    trip-stop/status indexes and no-update/no-delete triggers
27. `0027 ops_alerts` — `ops_alerts` (`alert_key` unique,`kind`, `subject`,
    `basis`, `due_on`, `state` `open`/`resolved`, `raised_at`, `updated_at`,
    `resolved_at`, `resolved_by`) plus `idx_ops_alerts_state_due` and
    `idx_ops_alerts_kind`
28. `0028 production_telemetry` — append-only `production_telemetry_events`
    (`event_id` primary key, `machine`, `channel`, `sequence`, `reading`,
    `unit`, `run_no`, `occurred_at`, `received_at`, `received_by`) with unique
    stream index `(machine, channel, sequence)`, run/channel index and
    no-update/no-delete triggers; append-only
    `production_telemetry_rejections` (event/machine/channel/sequence/reading/
    unit/run, `reason`, `rejected_at`) plus reason/time index and triggers
29. `0029 ops_request_errors` — `ops_request_errors` (`day`, `route`, `status`,
    `count`, `last_at`, `last_ref`, primary key `(day, route, status)`) plus
    `idx_ops_request_errors_day`; counts only — no body, person or amount

The runner is idempotent and uses no explicit `BEGIN`/`COMMIT`: the SharpFlare
Durable Object SQLite API refuses transaction control statements, so every
migration is written to be safe to retry after a partial attempt. Health counts
schema-owned tables only: `schema_migrations` + 3 base + 5 access + 4 fixture + 6
configuration + 4 pricing/tax/credit + 8 dispatch + 4 production + 4 production
costing + 4 QA release + 4 batch traceability + 1 recall credits + 6 material
ledger + 3 stock count/transfer + 4 load-out + 3 trip settlement + 1 approval
decisions + 6 sale documents/credit notes/payments + 5 cash book tables + 1
receivable write-offs table + 5 payables payout/utility schedule/accrual/
reversal/difference tables + 1 tax filings table + 7 close/audit tables + 1
rider stop events table + 2 rider sync tables + 1 ops alerts table + 2
production telemetry tables = **96** (host `_cf_KV` is excluded).

### Shop state gate and lifecycle (BO-02 · CHIGA-D-156)

Tenant meta `tenant.lifecycle` holds one of `active`, `grace`, `restricted`,
`suspended`, `canceled`, `closed` (plus `.since`, `.reason`, `.invoice`,
`.grace_ends`, `.close_on`; `tenant.suspended` stays as the mirror, `1` only
while suspended; `tenant.created_at` and `tenant.owner.user_id/name/email`
are written at onboarding). Rows written before the lifecycle read as
`suspended` when `tenant.suspended` is `1` and `active` otherwise.

The DO's state gate runs before routing: `/health`, `/internal/*` and the
public passport (`/public/passport/<batch>`) are never refused by state;
`closed` refuses the tenant API with `403 Shop · closed`; `restricted`,
`suspended` and `canceled` refuse mutations only (`403 Shop · restricted`,
`Shop · suspended`, `Shop · canceled`), so reads and `backup/export` stay
open. `POST /internal/platform/lifecycle` takes a `TenantLifecycleRequest`
(`lifecycle`, `reasonCode`, `invoiceNo`, `graceEndsOn`, `closeOn`, `note`,
`actor`), validates the transition table and the reason code
(`invoice_overdue`, `abuse`, `legal`, `security`, `owner_request`), writes
the meta, the mirror and the shop `audit_trail` row (`Platform admin`,
`Shop state`, detail such as `Suspended · invoice_overdue · bill SB-0001 ·
payment overdue`), and answers `TenantAdminResponse`; refusals
`Shop state · unreadable`, `Shop state · actor required`,
`Shop state · already in state`, `Shop state · transition refused`,
`Shop state · reason required`. `GET /internal/status` (signed-in shop user)
backs `GET /api/v1/tenants/:tenant/status`.

## HTTP surface

| Method + path | Behaviour |
| --- | --- |
| `GET /health` | worker liveness: `{ "status": "ok", "service": "chiga-worker" }` |
| `GET /api/v1/tenants/:tenant/health` | `TenantHealthResponse`: tenant, name, object, state, schema `{applied, pending, latest, current}`, storage `{sqliteBytes, tables}`, backup `{lastKey, lastBackupAt, restoreVerifiedAt, restoreOk}`, checkedAt |
| `PUT /api/v1/tenants/:tenant/meta/:key` | stores a tenant-local meta value (request body is the text value) |
| `GET /api/v1/tenants/:tenant/meta/:key` | reads a tenant-local meta value or `404 Meta · not found` |
| `POST /api/v1/tenants/:tenant/backup` | platform operator session + CSRF (`x-csrf-token`); exports the full format 2 package (all 96 owned tables, row count, SHA-256 checksum), writes `BACKUPS/tenants/<tenant>/backup.json`, records a `backup_checks` row; anonymous `401 Platform · signed out`, missing CSRF `403 Platform · not permitted` |
| `POST /api/v1/tenants/:tenant/restore` | platform operator session + CSRF; reads that R2 object, validates format 2 (tenant/schema/tables/columns/rows/checksum) and replaces all owned tables in place, preserving `backup_checks`; records a restore check and returns `Ok:false` result -> `409 Restore · verification failed`; legacy format 1 snapshots restore meta/audit only; `404 Backup · not found` when absent |
| `GET /api/v1/tenants/:tenant/opening` | session + `Configuration.Settings.Read`; returns `OpeningSummaryResponse` (go-live date, locked state, opening documents with evidence, count and total) |
| `POST /api/v1/tenants/:tenant/opening/customer-debt` | session + CSRF + `Configuration.Settings.Write`; dated evidence-backed customer opening debt as an `opening_invoice` document (not a live invoice); returns `OpeningDocumentResponse` |
| `POST /api/v1/tenants/:tenant/opening/supplier-balance` | session + CSRF + `Configuration.Settings.Write`; dated evidence-backed supplier opening balance as an `OB-SUP` bill (`reference = OPENING`); returns `OpeningDocumentResponse` |
| `POST /api/v1/tenants/:tenant/opening/cash` | session + CSRF + `Configuration.Settings.Write`; dated evidence-backed opening cash/MoMo/bank movement (`kind = opening`), optionally opening the account; returns `OpeningDocumentResponse` |
| `POST /api/v1/tenants/:tenant/opening/finished-goods` | session + CSRF + `Configuration.Settings.Write`; dated evidence-backed finished-goods opening batch (no production run); returns `OpeningDocumentResponse` |
| `POST /api/v1/tenants/:tenant/opening/lock` | session + CSRF + `Configuration.Settings.Write`; body `OpeningLockRequest { evidence }` (required — blank `422 Opening · evidence required`, unreadable `400 Opening · unreadable`); locks go-live after at least one opening document (`422 Opening · empty`) and writes the evidence into the `opening_lock` audit detail; later postings/reopens before go-live return `409 Opening · period locked`, further opening docs or lock `409 Opening · already locked`; returns `OpeningSummaryResponse` |
| `POST /api/v1/tenants/:tenant/events` | enqueues a `TenantEventEnvelope` to `EVENTS`; returns `202` |
| `GET /api/v1/tenants/:tenant/events` | lists the tenant's `audit_events` (the queue consumer writes them) |
| `GET /api/v1/tenants/:tenant/connect` | WebSocket upgrade handled by the tenant DO; text frames echo as `tenant:<tenant>:<text>` |
| `GET /api/v1/tenants/:tenant/branding` | anonymous branding `{tenant, name}`; `name` is `tenant_meta.name` or `Chiga` when unset |
| `POST /api/v1/tenants/:tenant/fixture/load` | loads the canonical Ashaiman Tuesday fixture body into the tenant DO; validates both day identities, debtors tie, cost denominators and dispatch sums before writing; `200 FixtureLoadResponse`; `400 Fixture · unreadable` / `Fixture · not recognised`; `422 Fixture · does not tie`; gated at the Worker by `CHIGA_FIXTURE_LOAD=true` (`404 Fixture · not available`); idempotent per business date; sets `tenant_meta.name` from the fixture organisation and appends a `fixture` audit event |
| `GET /api/v1/tenants/:tenant/close/day-close/:date` | Legacy fixture day-close read (`404 Fixture · not loaded` without fixture); the strict live route is `GET /api/v1/tenants/:tenant/close/day/:date` |
| `GET /api/v1/tenants/:tenant/dispatch/summary?date=` | `DispatchSummaryResponse` — trips, vehiclesActive, stops planned/served/skipped, bags loaded/delivered/returned, per-trip rows; `404 Fixture · not loaded` |
| `GET /api/v1/tenants/:tenant/production/runs[?date=&status=]` | `Production.Runs.Read` for live runs; returns `ProductionRunListResponse` (`items`, `total`, `produced`, `rejected`, `goodBags`, `totalCostMinor`) with computed CPGB/film fields. When no live runs exist and the W0-05 fixture day is loaded, returns the legacy `ProductionRunsResponse` so the acceptance fixture route stays readable |
| `POST /api/v1/tenants/:tenant/production/runs` | `Production.Runs.Write` + CSRF; body `{ runNo, batchCode, businessDate, machine, shift, operator, productSku, waterSource, waterDrawnLitres, bagsProduced, bagsRejected, rejects[] }`; `201 ProductionRunResponse`; run number and batch unique; rejected bags require reason-coded lines summing to `bagsRejected` |
| `GET /api/v1/tenants/:tenant/production/runs/:runNo` | `Production.Runs.Read`; one run with issues, cost lines, rejects, transitions, good bags, cost per good bag, film g/bag and norm flag; `404 Run · not found` |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/issues` | `Production.Runs.Write` + CSRF; body `{ docNo, fromLocation, toLocation, businessDate, issuedBy, lines[] }`; `201 MaterialIssueResponse`; refuses `422 Run · submitted` after QA hold |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines` | `Production.Runs.Write` + CSRF; body `{ kind, rateCardCode, quantity, unit, rateMinor, currency }`; `201 RunCostLineResponse`; rate-card kinds resolve the card in force on the run business date; allocation kinds (`periodic_fee`, `other`) use the supplied unit rate; stocked kinds require `cost-lines/from-issues`; closed run `422 Run · submitted` |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines/from-issues` | `Production.Runs.Write` + CSRF; maps consumed material issue lines for `film`, `salt`, `chlorine`, `cartridge` into `source: issue` cost lines; idempotent by issue doc + line sequence; returns `200 ProductionRunResponse` with recomputed cost; closed run `422 Run · submitted` |
| `GET /api/v1/tenants/:tenant/production/reject-reasons` | `Production.Runs.Read`; returns `{ items, total, countAsLoss }` for the four fixed codes in fixed order, lazy-seeding defaults; `401` anonymous |
| `PUT /api/v1/tenants/:tenant/production/reject-reasons/:code` | `Production.Runs.Write` + CSRF; body `{ label, countsAsLoss }`; `200 RejectReasonResponse`; unknown code `404 Reject reason · not found`; label max 200 |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/{treated,filled,sealed,packed}` | `Production.Runs.Write` + CSRF; appends the next six-state transition; invalid jump `422 Run · stage transition invalid`; `200 ProductionRunResponse` |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/submit` | `Production.Runs.Submit` + CSRF; only `packed → qa_hold`; sets `submittedAt`; `200 ProductionRunResponse` |
| `GET /api/v1/tenants/:tenant/production/film-norm[?as_of=yyyy-MM-dd]` | `Production.Runs.Read`; returns `FilmNormResponse` from the effective-dated `production.film.grams_per_bag` and `production.film.tolerance.percent` settings; `404 Run · film norm not configured` |
| `GET /api/v1/tenants/:tenant/production/qa-reasons` | `Production.Batches.Read`; returns the five hold/reject QA reason codes and labels in fixed order (`seal_leak`, `underfill`, `turbidity`, `coliform`, `weight`), with the first two reading the shop's W2-02 reject labels |
| `GET`/`POST /api/v1/tenants/:tenant/production/qc-specs[?product=sku]` | `Production.Batches.Read` for list; `Production.Releases.Manage` + CSRF for create; body `{ productSku, code, name, tests[] }`; `201 QcSpecResponse`; one spec per product (`409 QC spec · exists`); malformed `400 QC spec · unreadable` |
| `GET /api/v1/tenants/:tenant/production/qc-specs/:id` | `Production.Batches.Read`; one QC spec with ordered tests or `404 QC spec · not found` |
| `POST /api/v1/tenants/:tenant/production/qc-specs/:id/corrections` | `Production.Releases.Manage` + CSRF; body `{ tests[], note }`; replaces the whole test set and returns `200 QcSpecResponse`; missing note `422 QC spec · correction note required` |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/release` | `Production.Releases.Manage` + CSRF; body `{ sampleRef, sampleTakenAt, qcSpecCode, checks[] }`; every gate must pass with a reading and every culture test must be queued; stamps expiry; `201 QaDecisionResponse`; closed run/status `422 QA release · status invalid` |
| `GET /api/v1/tenants/:tenant/production/runs/:runNo/release` | `Production.Batches.Read`; latest QA decision for the run or `404 QA decision · not found`; `404 Run · not found` if the run is missing |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/hold` | `Production.Releases.Manage` + CSRF; body `{ sampleRef, sampleTakenAt, qcSpecCode, reasonCode, checks[] }`; `201 QaDecisionResponse` with `result/status: held`; reason required and known |
| `POST /api/v1/tenants/:tenant/production/runs/:runNo/reject` | `Production.Releases.Manage` + CSRF; same decision body with a required reason; terminal `201 QaDecisionResponse` with `result/status: rejected` |
| `GET /api/v1/tenants/:tenant/production/batches[?run=&product=&expiring=]` | `Production.Batches.Read`; batches ordered by expiry then code (FEFO), with `recalled`/`recallNo` derived from the recall table; `422 Batch · date invalid` for a malformed `expiring` |
| `GET /api/v1/tenants/:tenant/production/batches/:batchCode` | `Production.Batches.Read`; batch trace with run/snapshot identity, disposition custody partition, stop rows, totals, checks and the recall document when raised; `404 Batch · not found` |
| `POST /api/v1/tenants/:tenant/production/batches/:batchCode/allocations` | `Production.Runs.Write` + CSRF; body `{ kind, bags, tripNo, stopSeq, customerCode, vehiclePlate, riderName, documents, valueMinor, occurredOn }`; `201 BatchAllocationResponse`; kinds `delivered`/`unsold_return`/`on_vehicle`/`wasted`; stock-style refusals `Batch allocation · …`; refuses after a recall (`422 Batch allocation · recalled`) or while the run is not released |
| `POST /api/v1/tenants/:tenant/production/batches/:batchCode/recalls` | `Production.Releases.Manage` + CSRF; body `{ reason }`; snapshots the custody partition and batch cost; returns `201 RecallResponse` with `RC-0001`-style number and value checks; one recall per batch (`409 Recall · already raised`); `422 Recall · batch not released` unless the run is released |
| `GET /api/v1/tenants/:tenant/production/recalls/:recallNo` | `Production.Batches.Read`; one recall document with close fields and `money` when credited, or `404 Recall · not found` |
| `POST /api/v1/tenants/:tenant/production/recalls/:recallNo/close` | `Production.Releases.Manage` + CSRF; no body; refuses `422 Recall close · actor required`, `422 Recall close · notice pending` while any stop is unanswered, `422 Recall close · bags unaccounted` while `returned + writtenOff ≠ delivered`, and `409 Recall close · already closed`; stamps `closedAt`/`closedBy` and returns `200 RecallResponse` |
| `POST /api/v1/tenants/:tenant/production/recalls/:recallNo/credit` | `Receivables.CreditNotes.Write` + CSRF; no body; requires a closed recall (`409 Recall credit · recall not closed`), one run per recall (`409 Recall credit · already credited`), at least one settled stop (`422 Recall credit · nothing to credit`), and allocation documents/value; posts append-only credit-note/refund rows and returns `200 RecallResponse` with `money` rows and checks |
| `GET`/`POST /api/v1/tenants/:tenant/production/recalls/:recallNo/notices` | `Production.Batches.Read` for the register; `Production.Releases.Manage` + CSRF for an act (`{ stopId, outcome, bags, note }`); outcomes `told`, `unreachable`, `returned`, `written_off`; `201 RecallNoticeRowResponse`; refusals `Recall notice · …`, including `recall closed` after closure |
| `GET /api/v1/tenants/:tenant/stock/position[?date=]` | `Stock.Position.Read`; `StockPositionResponse` lanes, rows, totals, physical custody and checks; zero-quantity lots with history remain visible; `422 Stock · date invalid` |
| `GET /api/v1/tenants/:tenant/stock/materials[?date=]` | `Stock.Position.Read`; `MaterialDayResponse` opening/received/issued/on-hand quantities and signed minor values, store-only rows, movement count and check |
| `GET`/`POST /api/v1/tenants/:tenant/stock/goods-received[?date=]` | `Stock.GoodsReceived.Read` / `Stock.GoodsReceived.Write` + CSRF; `POST` body `{ docNo, businessDate, supplierCode, deliveryNote, billRef, receivedBy, location, currency, note, lines[] }`; `201 GoodsReceivedResponse`; store location `depot`/`quarantine`; malformed `400 Goods received · unreadable` |
| `GET`/`POST /api/v1/tenants/:tenant/stock/counts[?date=]` | read `Stock.Position.Read`; write `Stock.Counts.Write` / `Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write` + CSRF; `POST` body `{ docNo, businessDate, countedBy, location, note, lines[] }`; `201 StockCountResponse` with book/counted/variance lines, totals and two checks; malformed `400 Stock count · unreadable` |
| `GET /api/v1/tenants/:tenant/stock/counts/:docNo` | `Stock.Position.Read`; one append-only count document with line variance, totals and count/position checks, or `404 Stock count · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/stock/transfers[?date=]` | read `Stock.Position.Read`; write `Stock.Transfers.Write` / `Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write` + CSRF; `POST` body `{ businessDate, itemKind, item, lot, fromLocation, toLocation, quantity, reason }`; `201 StockTransferResponse` with before/after custody, unchanged total and paired movements; malformed `400 Stock transfer · unreadable` |
| `GET /api/v1/tenants/:tenant/stock/goods-received/:docNo` | `Stock.GoodsReceived.Read`; goods-received document with line value checks, optional delivery value = bill-ref check and per-lot balance check; `404 Goods received · not found` |
| `GET /api/v1/tenants/:tenant/stock/material-issues[?run=]` | `Stock.MaterialIssues.Read`; `MaterialIssueListResponse` items, totals and total value |
| `GET /api/v1/tenants/:tenant/stock/material-issues/:docNo` | `Stock.MaterialIssues.Read`; `MaterialIssueResponse` with lines, totals and `Check · issued = consumed + returned + wip`; `404 Stock issue · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/payables/suppliers` | read bridge (`Reporting.Payables.Read` / `Receivables.Debtors.Read` / `Stock.GoodsReceived.Read`) / write bridge (`Payables.Bills.Write` / `Receivables.CreditNotes.Write`) + CSRF; `POST` body `{ code, name, type }`; `201 SupplierResponse`; duplicate `409 Supplier · code exists`; malformed `400 Supplier · unreadable` |
| `GET`/`POST /api/v1/tenants/:tenant/payables/bills[?supplier=]` | read/write bridge; `POST` body `{ docNo, supplierCode, supplierInvoiceNo, goodsReceivedDocNo, description, issuedDate, dueDate, basis, serviceFrom, serviceTo, currency, reference, note, lines[] }`; `201 SupplierBillResponse`; status `open` (reads derive `open`/`partially_paid`/`paid` from append-only payouts); malformed `400 Supplier bill · unreadable` |
| `GET /api/v1/tenants/:tenant/payables/bills/:docNo` | read bridge; `SupplierBillDocumentResponse` bill, per-lot evidence (`received`, `issued`, `onHand`, `unitCostMinor`, `billedQuantity`, `balances`, `coveredByBill`) and `Check · issued + on hand = received`; `404 Supplier bill · not found` |
| `GET /api/v1/tenants/:tenant/payables/bills/outstanding[?asOf=&date=]` | payables read bridge; same open-bill projection as `17 Payables` with `choiceSubtitle` (`9 bills · 6,906.60 due` on 1 Dec); invalid date `422 Payables · date invalid` |
| `GET /api/v1/tenants/:tenant/payables/register[?asOf=&date=]` | payables read bridge; derived payables register from bills issued on/before as-of less payouts by business date — `billsCount`, `totalMinor`, `pastDueMinor`, `billedMinor`, `unbilledMinor`, `payablesMinor`, `ledgerAccount2100Minor`, `checkDifferenceMinor`, `statusLine`, `banner`, `rows[]` with ageing/balance and `checks[]` (`Check · bills = 2100`, owner/bill-count/aging ties) |
| `GET`/`POST /api/v1/tenants/:tenant/payables/payouts` | read payables bridge; write bridge (`Payables.Bills.Write` / `Receivables.CreditNotes.Write`) + CSRF; `POST` body `{ billDocNo, amountMinor?, discountMinor?, accountCode, businessDate, voucherNo?, reference?, note? }`; validates open bill/account/amount/date/period, posts one append-only payout + one cash-book movement and returns `201 PayoutResponse` (`PV-0007` first) with `billOpenBefore/After`, `payablesBefore/After`, `cashBefore/After`, `submitLine: On submit · 2100 −2,304.00 · 1100 −2,304.00` and checks; malformed `400 Payout · unreadable`; repeat paid bill `409 Payout · already paid`; over amount `422 Payout · exceeds bill`; duplicate voucher `409 Payout · already posted`; locked period `409 Cash book · period locked` |
| `GET /api/v1/tenants/:tenant/payables/payouts/:voucherNo` | payables read bridge; append-only payout document with bill due, open/paid/allocated amounts, before/after payables and cash, cash-book movement link and checks; `404 Payout · not found` |
| `GET /api/v1/tenants/:tenant/tax/return[?period=&from=&to=]` | `Reporting.TaxReturn.Read`; `TaxReturnResponse` — period name/label, basis, status, ordered return lines with separate part amounts, input tax, regime parts, position, three checks and optional filing; `422 Tax return · period invalid` |
| `GET /api/v1/tenants/:tenant/tax/register[?period=&from=&to=]` | `Reporting.TaxReturn.Read`; `TaxRegisterResponse` — document families with counts/bags/values/parts, family totals, register tax, return output tax and three tie checks; `422 Tax return · period invalid` |
| `GET /api/v1/tenants/:tenant/tax/filings` | `Reporting.TaxReturn.Read`; `TaxFilingListResponse` of append-only filings |
| `GET /api/v1/tenants/:tenant/tax/filings/:filingNo` | `Reporting.TaxReturn.Read`; one `TaxFilingResponse` or `404 Tax filing · not found` |
| `POST /api/v1/tenants/:tenant/tax/filings` | `Reporting.TaxReturn.File` + CSRF; body `{ period?, from?, to?, note? }`; computes the return from posted documents and appends `TF-0001`-style filing; `201 TaxFilingResponse`; malformed `400 Tax return · unreadable`; missing period `422 Tax return · period required`; repeated period `409 Tax return · already filed`; alias `POST /tax/return/file` |
| `GET /api/v1/tenants/:tenant/utilities[?month=&asOf=&date=&from=&to=]` | payables read bridge; derived utility service-month view — status line, subtitle, lanes (`Utilities`, `Water supply`, `Electricity`, `Difference`, `Missing`, `Water · per bag`), rows with statuses `Paid`/`Received`/`Accrued`/`Missing`/`Expected`, totals, accruals and checks; invalid month/date `422 Utilities · …` |
| `GET`/`POST /api/v1/tenants/:tenant/utilities/schedules` | read payables bridge; write bridge + CSRF; `POST` body `{ supplierCode, accountRef, costKind, nextDue, frequency, state }`; kinds `water`/`electricity`/`raw_water` (`pumping` maps to `raw_water`), frequencies `monthly`/`quarterly`/`annual`, states `active`/`paused`; returns `201 UtilityScheduleResponse` (`US-0001` first, `submitLine`, `nextDueLabel`); malformed `400 Utility schedule · unreadable`; field refusals `422 Utility schedule · …` |
| `GET`/`POST /api/v1/tenants/:tenant/utilities/accruals` | read payables bridge; write bridge + CSRF; `POST` body `{ supplierCode, accountRef?, costKind, periodStart, periodEnd }`; derives amount from the latest prior supplier utility bill (`basis: last_bill`, `sourceBillDoc`, `sourceQuantity`/`sourceUnit`, `sourceAmountMinor`), writes append-only `UA-0001`-style accrual; duplicate open same supplier/kind/period `409 Utility accrual · already raised`; no prior bill `404 Utility accrual · no source bill`; malformed `400 Utility accrual · unreadable` |
| `GET /api/v1/tenants/:tenant/settlement/trips?date=` | legacy W0-05 fixture `SettlementTripsResponse` — settled trip summaries with money identity, variance reason, approver and note; `404 Fixture · not loaded` |
| `GET /api/v1/tenants/:tenant/settlement/trips/:tripNo` | read bridge (`Settlement.Trips.Read` / `Settlement.Trips.Read.All` / `Dispatch.LoadOut.Write`); posted `TripSettlementResponse` with stop outcomes, cash/MoMo/credit/unsold, signed variance, batch snapshots and three checks; missing `404 Settlement · not found`, unposted `404 Settlement · not posted` |
| `POST /api/v1/tenants/:tenant/settlement/trips/:tripNo/post` | write bridge (`Settlement.Trips.Write` / `Dispatch.LoadOut.Write`) + CSRF; body `{ stops[], varianceReason?, varianceNote? }`; validates outcomes, credit snapshot and batch allocations, computes signed variance and locks the posted document (`201 TripSettlementResponse`); malformed `400 Settlement · unreadable`; repeat `409 Settlement · already posted` |
| `GET /api/v1/tenants/:tenant/sales/documents[?tripNo=&customerCode=&docType=&date=]` | sale read bridge (`Settlement.Trips.Read*` / `Dispatch.LoadOut.Write` / `Production.Batches.Read` / `Receivables.*`); returns `SaleDocumentListResponse` with document summaries, receipt/invoice counts, bags, value and two tie-out checks; bad date `422 Sale document · date invalid`, bad type `422 Sale document · type invalid` |
| `GET /api/v1/tenants/:tenant/sales/documents/:docNo` | sale read bridge; `SaleDocumentResponse` with lines and per-batch allocations, money/tax/cost fields, receipt/invoice/credit-note/payment links, batch codes and checks; `404 Sale document · not found` |
| `POST /api/v1/tenants/:tenant/sales/documents` | write bridge (`Settlement.Trips.Write` / `Dispatch.LoadOut.Write`) + CSRF; body `{ tripNo, stopSeq, docType }` (`sale_receipt` or `invoice`); returns `200` with the first existing document on repeat, or `201` when a posted settlement's missing segment is created; malformed `400 Sale document · unreadable`; unposted settlement `422 Sale document · settlement not posted`; no such sale segment `422 Sale document · not a sale` |
| `GET /api/v1/tenants/:tenant/credit-notes/:docNo` | sale read bridge; append-only `CreditNoteResponse` with invoice/balance links, open and other debtor figures, payment doc numbers and three frame checks; `404 Credit note · not found` |
| `POST /api/v1/tenants/:tenant/credit-notes` | `Receivables.CreditNotes.Write` + CSRF; body `{ invoiceDocNo, bags, businessDate, reason?, note? }`; derives amount from bags × invoice unit price against an existing credit invoice, refuses bags/amount beyond the invoice; malformed `400 Credit note · unreadable`; missing invoice `422 Credit note · invoice required`; unknown invoice `404 Invoice · not found`; repeat-safe append-only `CN-0001`-style number (`201`) |
| `GET /api/v1/tenants/:tenant/payments/:paymentNo` | sale read bridge; append-only `PaymentResponse` with open-invoice and debtor before/after snapshots, allocations, invoice/credit-note links and checks; `404 Payment · not found` |
| `POST /api/v1/tenants/:tenant/payments` | read-write bridge (`Receivables.Payments.Write` / owner `Close.DayClose.Write`) + CSRF; body `{ customerCode, amountMinor, method, accountCode?, reference?, businessDate?, note? }`; validates customer, method `cash`/`momo`, matching money account, MoMo reference and open cash-book period, allocates oldest-due invoices first, leaves any remainder unapplied, posts a `PAY-*` `money_movements` row and returns `201` `PaymentResponse`; malformed `400 Payment · unreadable`; locked period `409 Cash book · period locked` |
| `GET /api/v1/tenants/:tenant/receivables/debtors[?asOf=&date=&filter=&search=&q=]` | `Receivables.Debtors.Read`; derived per-customer debtors register with balance, credit, five aging buckets, oldest due, limit, available, route, last payment, chips counts, total/credit labels, owner-view tie and checks; invalid filter `422 Debtors · filter invalid`; invalid date `422 Debtors · date invalid` |
| `GET /api/v1/tenants/:tenant/receivables/customers/:code/statement[?from=&to=]` | `Reporting.Statements.Read` or `Receivables.Debtors.Read`; period statement with opening/invoiced/paid/credited/written-off/credit-balance/closing, invoice rows, aging, write-off links, payment instruction, prepared-by/footer and checks; unknown customer `404 Customer · not found`; bad period `422 Statement · period invalid` |
| `GET`/`POST /api/v1/tenants/:tenant/receivables/write-offs[?customerCode=&invoiceDocNo=]` | read `Receivables.Debtors.Read`; write owner `Close.DayClose.Write` + CSRF; `POST` body `{ invoiceDocNo, amountMinor, businessDate, reason, note? }`; validates against invoice outstanding, stores append-only `WO-0001`-style write-off with before/after snapshots, returns `201 WriteOffResponse`; malformed `400 Write-off · unreadable`; exceeds invoice `422 Write-off · exceeds invoice`; missing reason `422 Write-off · reason required` |
| `GET /api/v1/tenants/:tenant/receivables/write-offs/:docNo` | `Receivables.Debtors.Read`; one append-only write-off with invoice/debtors before/after, zero cash moved and checks; `404 Write-off · not found` |
| `GET /api/v1/tenants/:tenant/cashbook?date=` | `Cash.CashBook.Read`; `CashBookResponse` — account rows with opening/in/out/closing/confirmed/variance/reconciled-by, totals, today's movements, money-in-today, wallet float and tie-out checks; `422 Cash book · date invalid` |
| `GET`/`POST /api/v1/tenants/:tenant/money/accounts` | read `Cash.CashBook.Read`; write `Cash.CashBook.Write` + CSRF; `POST` body `{ code, name, kind, msisdn?, floatTargetMinor, currency }`; `201 MoneyAccountResponse`; duplicate `409 Money account · already open`; malformed `400 Money account · unreadable` |
| `GET /api/v1/tenants/:tenant/money/accounts/:code` | `Cash.CashBook.Read`; one account with derived balance or `404 Money account · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/money/movements[?accountCode=&date=]` | read `Cash.CashBook.Read`; write `Cash.CashBook.Write` + CSRF; `POST` body `{ accountCode, reason, direction, businessDate, amountMinor, note? }`; `201 MoneyMovementResponse` with before/after balance and check; locked period `409 Cash book · period locked`; malformed `400 Money movement · unreadable` |
| `GET /api/v1/tenants/:tenant/money/movements/:movementNo` | `Cash.CashBook.Read`; repeatable movement readback or `404 Money movement · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/money/transfers` | read `Cash.CashBook.Read`; write `Cash.CashBook.Write` + CSRF; `POST` body `{ fromAccountCode, toAccountCode, amountMinor, reason, businessDate, note? }`; `201 MoneyTransferResponse` with two opposite legs, before/after balances, unchanged total and three checks; same account `422 Transfer · same account`; locked period `409 Cash book · period locked`; malformed `400 Transfer · unreadable` |
| `GET /api/v1/tenants/:tenant/money/transfers/:transferNo` | `Cash.CashBook.Read`; paired-transfer readback with legs, checks and reconciliation link or `404 Transfer · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/money/reconciliations[?accountCode=&date=]` | read `Cash.CashBook.Read`; write `Cash.CashBook.Write` + CSRF; `POST` body `{ accountCode, periodStart, periodEnd, countedMinor?, statementClosingMinor?, deviceClosingMinor?, statementRef?, note? }`; `201 MoneyReconciliationResponse` open; overlap `409 Reconciliation · period overlaps`; difference without note `422 Reconciliation · note required`; malformed `400 Reconciliation · unreadable` |
| `GET /api/v1/tenants/:tenant/money/reconciliations/open?accountCode=&date=` | `Cash.CashBook.Read`; open wallet period view (`Open · not counted`) with opening line, movement lines, closing float and float target/sweep; returns the covering reconciliation when one exists |
| `GET /api/v1/tenants/:tenant/money/reconciliations/:no` | `Cash.CashBook.Read`; one reconciliation with count/statement/device closes, difference, sweep document, checks, lock and acceptance fields; `404 Reconciliation · not found` |
| `POST /api/v1/tenants/:tenant/money/reconciliations/:no/lock` | `Cash.CashBook.Write` + CSRF; locks the period after a closing observation (`422 Reconciliation · count required`), repeat `409 Reconciliation · already locked`; returns `200 MoneyReconciliationResponse` |
| `POST /api/v1/tenants/:tenant/money/reconciliations/:no/accept` | owner `Cash.Reconciliation.Accept` + CSRF; body `{ reason }`; accepts a locked non-zero difference with a reason, refuses zero difference `422 Reconciliation · no difference`, counter self-acceptance `422 Reconciliation · counter cannot accept`, repeat `409 Reconciliation · already accepted`; returns `200 MoneyReconciliationResponse` |
| `GET /api/v1/tenants/:tenant/approvals` | read bridge (`Approvals.Read` / `Dispatch.CreditOverride.Read` / `Settlement.Variance.Approve`); `ApprovalsResponse` with pending credit overrides and non-zero settlement variances, decided items, totals and `checks[]`; malformed/no body not applicable |
| `GET /api/v1/tenants/:tenant/approvals/decisions/:decisionNo` | read bridge; one append-only `ApprovalDecisionResponse` with title, actor, reason/note, amount and two tie-out checks; `404 Approval · not found` |
| `POST /api/v1/tenants/:tenant/approvals/credit/:requestNo/decision` | `Dispatch.CreditOverride.Decide` + CSRF; body `{ outcome, reason }`; `approve`/`decline`, decline requires a reason, self-approval refused `422 Approval · self approval`; writes `AD-0001`-style decision and projects the load-out; malformed `400 Approval · unreadable`; repeat `409 Approval · already decided` |
| `POST /api/v1/tenants/:tenant/approvals/variance/:tripNo/resolve` | `Settlement.Variance.Approve` + CSRF; body `{ resolution, reason, note }`; `charged`/`written_off`/`resolved`, reason required, note max 500, self-approval refused `422 Approval · self approval`; nonzero variance only `422 Variance · not required`; repeat `409 Variance · already resolved`; writes append-only decision without netting and returns `201 ApprovalDecisionResponse` |
| `GET /api/v1/tenants/:tenant/owner/money-view?date=` | `OwnerMoneyViewResponse` — positions, production + per-run cost, money in, result and blockers; `404 Fixture · not loaded` |
| `POST /api/v1/public/onboarding` | public new-shop setup; reads the platform onboarding settings (CHIGA-D-138) first — `closed` refuses `403 Shop · onboarding closed`, `invite` requires `inviteCode` matching the saved code (`422 Shop · invite code invalid`); validates before any write (`422 Setup · email required` / `Setup · email invalid` for `ownerEmail`); then checks the sign-up email code mailed by `POST /api/v1/public/onboarding/email` (`Email code · required` / `Email code · invalid` / `Email code · expired`), consuming it once and handing it back if the tenant DO refuses so a duplicate shop can be corrected; opens the tenant DO named by the shop code and returns `201 OnboardingResponse` with the owner's email recorded verified (`access.email.<userId>`); a saved `defaultPlan` other than `standard` is applied after creation; malformed `400 Setup · unreadable`; validation refusals `422`; duplicate shop `409 Setup · shop code exists`; `503 Platform · maintenance` while maintenance is on; a `201` clears the abandoned sign-up attempt for the owner email (`CHIGA-D-140`, `CHIGA-D-142`) |
| `POST /api/v1/public/onboarding/email` | public sign-up email code; requires outbound mail (`503 Mail · not available`); body `OnboardingEmailRequest { email, shopName? }`; mails the branded `Chiga · Verify email` template to the normalized address and stores the pending code in `OPS` KV `onboarding:email:<sha256(email)>` (code hash only, 15-minute lifetime, 5 attempts, 3 sends an hour per address); `200 OnboardingEmailResponse { email, masked, expiresInMinutes }`; `422 Email · invalid`; `429 Email · too many codes`; `502 Mail · not sent`; `503 Email · not saved`; a successful send writes the abandoned sign-up attempt in `OPS` KV `signup:attempt:<sha256(email)>` for 30 days (shop name, first seen, last code, send count, follow-up count and the raw address — the platform list returns the masked address only) (`CHIGA-D-140`, `CHIGA-D-142`) |
| `GET /api/v1/public/tenants/:tenant/batches/:batchCode/passport` | public, no session; the read-only `BatchPassportResponse` projection (`shopCode`, `shopName`, `batchCode`, `productName`, `bestBefore`, `bestBeforeLabel`, `status` `released`/`recalled`, `statusLabel`, `releasedLabel`, `recallNo?`, `recallReason?`, `recallRaisedOnLabel?`, `actionLabel?`, `note`, `publicPath`) — no customer, rider, price or ledger field; served from the `PASSPORTS` KV cache (`passport:v1:<tenant>:<batchCode>`, TTL 300 s, header `x-passport-cache: hit` on a hit and `miss` on a re-projection); unknown or blank batch `404 Passport · not found` |
| `GET /passport/:tenant/:batchCode` | public HTML page rendered from the same projection (no script, no sign-in, `200 text/html`, same `x-passport-cache`); unknown batch `404 Passport · not found`; `/passport` bypasses the shell |
| `GET /api/v1/tenants/:tenant/ops/alerts` | session + one of `Overview.Read`, `Close.DayClose.Read`, `Dispatch.LoadOut.Read`, `Production.Batches.Read`; returns `OpsAlertsResponse { asOf, asOfLabel, openCount, clearCount, lastSweptAt, lastSweptLabel, rows, checks }` (`lastSweptAt` is written by the sweep to `tenant_meta`); each row carries `alertKey`, `kind`, `kindLabel` (`Bill due`, `Recall follow-up`, `Revocation expiry`, `Low stock`), `subject`, `basis`, `dueOn`, `state` (`open`/`resolved`), `stateLabel` (`Open`/`Clear`), `raisedAt`, `raisedLabel`, `resolvedAt`, `resolvedBy`; check `Check · N open + M clear = T alerts`; anonymous `401 Session · signed out`, rider `403 Access · not permitted` |
| `POST /api/v1/ops/sessions` | platform operator sign-in; body `PlatformSignInRequest { login, password?, prehash? }`; a named operator in `OPS` (`platform:operator:<login>`, hash `prehash-sha256$…` of the browser-stretched `chiga-platform-prehash:v1:<login>` credential) signs in with `prehash` only — a plain password never verifies a named operator and a disabled operator is refused; with no named operator row the env `PLATFORM_OPERATOR_LOGIN` / `PLATFORM_OPERATOR_PASSWORD` break-glass fallback is checked with the plain password; returns `200 PlatformSessionResponse { login, name, csrfToken, expiresAt }` and sets `__Host-chiga_platform_session` (HttpOnly, Secure, SameSite=Lax, 12 h) whose KV record `platform:session:<sha256(token)>` lives in `OPS`; malformed `400 Platform · unreadable`; wrong credentials `401 Platform · credentials invalid`; `503 Platform · not configured` only when neither the env operator nor any named operator exists (`CHIGA-D-138`) |
| `GET /api/v1/ops/session` | platform operator session read; returns `200 PlatformSessionResponse` for the cookie session or `401 Platform · signed out` |
| `POST /api/v1/ops/sign-out` | platform operator sign-out; CSRF required; deletes the session record and clears the cookie (`204`) or `401 Platform · signed out` / `403 Platform · not permitted` |
| `POST /api/v1/ops/sessions/sign-out-all` | platform operator session + CSRF; deletes every `platform:session:*` record in `OPS` (`204`), so every operator session including the caller's must sign in again (`CHIGA-D-138`) |
| `GET /api/v1/ops/settings` | platform operator session read; `PlatformSettingsResponse { onboardingMode, inviteCode, defaultPlan, plans, maintenance, maintenanceNotice, announcement, tlsHost, tlsExpiresOn, updatedAt, updatedBy }` — defaults `open`, blank invite code, `standard`, `["standard", "pro"]`, maintenance off, blank TLS (env fallback) |
| `PUT /api/v1/ops/settings` | platform operator session + CSRF; body `PlatformSettingsRequest` (every field optional; omitted fields keep their saved value); trims text; validates onboarding mode, invite code (no whitespace, max 64), plan list (1–12 tokens), default plan (must be in the list), invite mode requires a code, single-line notices (max 200), TLS host (no whitespace) and TLS date (`yyyy-MM-dd`); `200 PlatformSettingsResponse` with `updatedAt`/`updatedBy`; refusals `Settings · unreadable`, `Settings · onboarding mode invalid`, `Settings · invite code invalid`, `Settings · plans invalid`, `Settings · plan invalid`, `Settings · notice invalid`, `Settings · host invalid`, `Settings · date invalid`, `Settings · not saved` |
| `GET /api/v1/ops/operators` | platform operator session read; `PlatformOperatorListResponse { count, environmentOperator, operators[] }` ordered by login; row `{ login, name, active, createdAt, updatedAt, updatedBy }` — never the stored hash; `environmentOperator` says the deploy-secret fallback is configured |
| `POST /api/v1/ops/operators` | platform operator session + CSRF; body `PlatformOperatorRequest { login, name, prehash }`; `201 PlatformOperatorRow`; login trimmed/lower-cased, must contain `@` and be 3–80 letters, digits or `@ . _ - +`; prehash must be 64 hex chars (`chiga-platform-prehash:v1:<login>`); refusals `Operator · unreadable`, `Operator · login required`, `Operator · login invalid`, `Operator · name required`, `Operator · password required`, `Operator · exists` (`409`), `Operator · not saved` |
| `PUT /api/v1/ops/operators/:login` | platform operator session + CSRF; body `PlatformOperatorRequest` (`name?`, `prehash?`, `active?`); renames, resets the password or enables/disables; disabling and a password reset revoke that operator's sessions; refuses disabling the last active operator when no env operator is configured (`422 Operator · last one`); `200 PlatformOperatorRow`; `404 Operator · not found`; other refusals as above (`CHIGA-D-138`) |
| `GET /api/v1/public/onboarding-policy` | public, no session; `OnboardingPolicyResponse { mode, inviteRequired }` — `mode` `open` / `invite` / `closed`; the Setup wizard reads it to ask for an invite code or show the closed card |
| `GET /api/v1/public/platform-notice` | public, no session; `PlatformNoticeResponse { maintenance, maintenanceNotice, announcement }` — the shell renders the announcement strip to every signed-in role and the maintenance line while maintenance is on (`CHIGA-D-138`) |
| `GET /api/v1/ops/health` | platform operator session read (no shop session, no amounts or customers); `OpsHealthResponse { state, stateLabel, checkedAt, checkedAtLabel, healthTarget, cron, ssl, tenants, tenantsHealthy, openAlerts, checks, fleet, note }`; four platform checks `Worker` (a real `OPS` KV read probe: `Healthy` or `Failing` with `OPS KV unreachable`), `Cron` (`Current`/`Stale` after 26 h or `Never`), `Health check` (`Passing`/`Failing` across every registered tenant DO), `SSL certificate` (`Valid`/`Expiring` within 30 days/`Expired`/`Unknown`) read from the platform settings `tlsHost`/`tlsExpiresOn` when set, else env `WATCHDOG_TLS_HOST` and `WATCHDOG_TLS_EXPIRES_ON` (`yyyy-MM-dd`); `fleet` carries four fleet checks `Backup` (`N of M fresh`, stale after 26 h), `Sweep` (`N of M swept`, stale after 26 h), `Schema` (`N pending`), `Verification` (`N of M hold` from the daily drill snapshots); overall `healthy` only when the platform and fleet checks all hold; note `External watchdog · health and SSL checks · no ledger writes` |
| `GET /api/v1/ops/errors[?days=7]` | platform operator session read; aggregates every registered tenant's `GET /internal/ops/errors?days=N` (`OpsErrorsResponse { asOf, asOfLabel, days, total, rows, checks }`); `PlatformErrorsResponse { asOf, asOfLabel, days, total, tenants, rows, checks, note }`; row `tenant`, `day`, `route` (first path segment class or `client:<surface>`), `status`, `statusLabel` (`409` or `Client`), `count`, `lastAt`, `lastAtLabel`, `lastRef` (the `x-request-id` or the client kind); check `Check · N rows · M occurrences`; note `Counts only · route class · no body or person`; counts only — no payload, person or amount |
| `GET /api/v1/ops/alerts` | platform operator session read; aggregates every registered tenant's alert rows plus platform `health_check` and `ssl_expiry` rows; `PlatformAlertsResponse { asOf, asOfLabel, openCount, clearCount, schedule, lastSweepAt, lastSweepLabel, nextSweepLabel, rows, checks, note }`; row `kind`, `kindLabel` (`Bill due`, `Recall follow-up`, `Revocation expiry`, `Verification`, `Backup stale`, `Sweep missed`, `Schema pending`, `Health check`, `SSL expiry`), `tenant`, `subject`, `basis`, `state`, `stateLabel`; a daily `verification` row per evaluated snapshot is `Clear` when the drill holds and `Open` when it fails, and `backup_stale`/`sweep_missed`/`schema_pending` rows are open findings from `OpsWatchdog.EvaluateFleet`; check `Check · N open + M clear = T alerts`; note `Queue · EVENTS · no ledger writes from cron`; no `GH¢`, minor amount or customer field |
| `GET /api/v1/ops/tenants/:tenant/verification[?date=yyyy-MM-dd]` | platform operator session read; forwards to the tenant DO's `GET /internal/verification` and runs the day-verification drill — a fixture-loaded day keeps the fixture drill (`CHIGA-D-119`), every other tenant reads its own posted books (`CHIGA-D-129`): `CloseStore.GetDayClose`, a live dispatch summary from load-outs/settlements and `ProductionStore.ListRuns` (blank date = latest day with live activity; an explicit date with no activity → `evaluated: false`); `VerificationResponse { tenant, businessDate, evaluated, checked, failed, skipped, holds, summary, rows, source }` with `source` `fixture` or `live`; each row `{ label, value, expected, state }` with `state` `PASS` / `FAIL` / `n/a`; the same bags-check, money-check, positions/debtors, dispatch and cost-per-good-bag checks as `scripts/assert-day.py` (20 checked on the Ashaiman Tuesday fixture; a live day skips the dispatch check when there is no dispatch); no fixture day → `evaluated: false`, `summary` `no fixture day loaded for this tenant` (fixture path) or `no day loaded for this tenant` / `no live day on <date>` (live path); `404 Tenant · not found`, `503 Tenant · not reachable` |
| `POST /api/v1/public/client-errors` | public, unauthenticated, best-effort beacon; body `ClientErrorRequest { tenant, surface, kind }` (`kind` `exception`/`promise`/`network`/`offline_sync`/`render`); answers `204` in every case; an unregistered tenant is ignored and a per-tenant hourly `OPS` KV cap (`60`) bounds writes; counts as route `client:<surface>`, status `0` (`Client`), `lastRef` = `kind` on the tenant's `ops_request_errors`; no message, stack or person is accepted |
| `GET /api/v1/tenants/:tenant/telemetry[?runNo=]` | session + one of `Production.Runs.Read`, `Production.Batches.Read`, `Overview.Read`, `Close.DayClose.Read`; `TelemetryResponse { asOf, asOfLabel, acceptedCount, duplicateCount, rows, runs, checks, note }`; rows accepted first then duplicate rejections (`eventId`, `machine`, `channel`, `channelLabel`, `sequence`, `reading`, `readingLabel`, `unit`, `runNo`, `state` `accepted`/`duplicate`, `stateLabel` `Accepted`/`Duplicate`, `recordedAt`, `recordedLabel`); `runs[]` carries `runNo`, `batchCode`, `machine`, `bags`, `filmKg`, `filmGramsPerBag`, `filmNormGramsPerBag`, `tolerancePercent`, `deviationPercent`, `normState` (`flagged`/`in_norm`/`no_norm`/`no_reading`), `normStateLabel`, `waterPulses`, `ecgPulses`, `acceptedEvents`; checks `Check · A accepted + D duplicate = T events` and `Check · F kg × 1000 ÷ B bags = G g/bag`; note `Append-only events · duplicate stream rejected` |
| `POST /api/v1/tenants/:tenant/telemetry/events` | session + CSRF + `Production.Runs.Write`; body `TelemetryEventRequest { eventId, machine, channel, sequence, reading, runNo, occurredAt? }`; validates fields and the run's machine before queueing a `production.telemetry` `TenantEventEnvelope` to `EVENTS`; returns `202 TelemetryQueuedResponse { queued:true, eventId, machine, channel, sequence }`; malformed `400 Telemetry · unreadable`; validation refusals `422 Telemetry · event required/too long`, `Telemetry · machine required/too long`, `Telemetry · channel invalid`, `Telemetry · sequence invalid`, `Telemetry · reading required/invalid`, `Telemetry · run required/not found`, `Telemetry · machine mismatch`, `Telemetry · occurred invalid`; a repeat returns `202` and the DO records a duplicate rejection instead of a second event |
| `GET /api/v1/tenants/:tenant/telemetry/connect` | WebSocket upgrade; session + `Production.Runs.Write` (anonymous `401`, rider/owner/QA `403`); each text frame is a `TelemetryEventRequest` JSON and is answered with one `TelemetryIngestResponse { accepted, duplicate, state, stateLabel, error?, eventId, machine, channel, channelLabel, sequence, reading, readingLabel, unit, runNo, filmGramsPerBag, receivedAt }`; a duplicate answers `accepted:false`, `duplicate:true`, `state:"duplicate"`, `error:"Telemetry · duplicate"`; a refusal answers `state:"refused"`, `error` = the refusal state |
| `GET /api/v1/ops/telemetry` | platform operator session read; aggregates every registered tenant's telemetry rows and run derivations from the R2 snapshots (`ops/telemetry/<tenant>.json`, written by each tenant DO after an ingest — no tenant DO call, CHIGA-D-151); `PlatformTelemetryResponse { asOf, asOfLabel, acceptedCount, duplicateCount, rows, derivations, checks, note }`; rows carry `tenant` (`tenant:{tenant}`) plus the tenant row fields and order accepted rows before duplicates by channel frame order (`sealer_count`, `film_kg`, `water_pulse`, `ecg_pulse`); `derivations[]` repeats the run summary with `tenant`; check `Check · A accepted + D duplicate = T events`; note `Append-only events · duplicate stream rejected`; no `GH¢`, minor amount or customer field |
| `GET /api/v1/tenants/:tenant/backup/export` | session + one of `Overview.Read`, `Reporting.Ledger.Read`, `Close.DayClose.Read`; returns `TenantExportPackage` format 2, `content-disposition: attachment; filename="{tenant}-export.json"`, all 97 schema-owned tables with columns and string rows, row count and SHA-256 checksum |
| `POST /api/v1/tenants/:tenant/retention/purge` | session + CSRF + `Configuration.Retention.Write`; `RetentionPurgeResponse` — `409 Retention · not configured` while any class is blank, otherwise `state: "ready"`, `stateLabel: "Ready"`, six class rows with `cutoffDate` (`today − periodMonths`) and `note: "Retention gate · no rows removed"`; no row is deleted |
| `GET /api/v1/tenants/:tenant/audit/export[?format=json|csv&from=&to=]` | `Reporting.Ledger.Read`; default period `2000-01-01`..today; JSON `AuditExportResponse { exportNo: "AUD-0001", tenant, generatedAt, generatedLabel, from, to, rowCount, checksum, rows }`; `format=csv` returns `text/csv; charset=utf-8` attachment `AUD-0001.csv` with `x-audit-checksum` and `x-audit-rows`; unknown format `422 Audit export · format invalid`; bad period `422 Audit export · period invalid` |
| `GET /api/v1/ops/backup` | platform operator session read; aggregates every registered tenant's backup summary; `BackupOverviewResponse { asOf, asOfLabel, tenantCount, backupCount, verifiedCount, auditExportCount, retentionSetCount, blockedCount, rows, note }`; row `tenant` (`tenant:{tenant}`), `snapshotLabel` (`format 2 · 97 tables`), `backupLabel`, `restoreLabel`, `auditExportLabel`, `retentionLabel`, `purgeLabel` (`Allowed`/`Withheld`), `state`/`stateLabel` (`Verified`, `Blocked`, `Unverified`, `No backup`), `checks`; note `Restore preserves both identities · blank retention withholds purge` |
| `POST /api/v1/ops/backup/:tenant/import` | platform operator session + CSRF (`x-csrf-token`) write; body is a `TenantExportPackage` format 2; imports into an empty same-tenant DO only and registers the tenant in `OPS` on success; `TenantImportResult { tenant, sourceTenant, format, tables, rows, importedAt, verified, checks }` with the two fixture-day identity checks; refusals `Backup · unreadable`, `Backup · format invalid`, `Backup · tenant mismatch`, `Backup · newer schema`, `Backup · table missing`, `Backup · table invalid`, `Backup · checksum mismatch`, `Backup · column invalid`, `Backup · row invalid`, `Backup · target not empty`, `Retention · not configured` |
| `GET /api/v1/ops/mail` | platform operator session read; `MailSettingsResponse { mode, ready, source, from, fromSource, saved, updatedAt, updatedBy, lastSend }` — `mode` `resend` / `sink` / `off`, `source` `platform` / `environment` / `sink` / `off`, `fromSource` `platform` / `environment` / `default`; `lastSend` is `null` before the first send, else `{ at, ok, status, detail }` from the newest provider call (`status` is the provider HTTP status, `0` when unreachable; `detail` is its reply, empty when accepted); the provider key is write-only and never returned |
| `PUT /api/v1/ops/mail` | platform operator session + CSRF; body `MailSettingsRequest { from, apiKey? }`; trims both; a blank `apiKey` keeps the saved key (or relies on a deploy `RESEND_API_KEY`); `200 MailSettingsResponse` with `saved: true`, `updatedAt`, `updatedBy`; refusals `Mail · unreadable`, `Mail · sender required`, `Mail · sender invalid`, `Mail · key invalid`, `Mail · key required`, `Mail · not saved`; the key is never echoed (`CHIGA-D-136`) |
| `DELETE /api/v1/ops/mail` | platform operator session + CSRF; removes the saved settings so delivery falls back to deploy variables or the dev sink; `200 MailSettingsResponse`; `Mail · not cleared` |
| `POST /api/v1/ops/mail/test` | platform operator session + CSRF; body `MailTestRequest { to }`; sends one `Chiga · Test email` branded template (`AccessMail.Test`, sender in the body) with the effective settings; `200 MailTestResponse { to, mode, sent: true }`; off `503 Mail · not available`; provider refused `502 Mail · not sent` and recorded in `lastSend`; `Mail · recipient required` / `Mail · recipient invalid` / `Mail · unreadable` |
| `GET /api/v1/ops/signup-attempts` | platform operator session read; lists the abandoned sign-up attempts (`signup:attempt:*` in `OPS` KV, 30 days, newest code first); `SignupAttemptListResponse { count, attempts: SignupAttemptRow[] }` where the row is `{ id (the sha256 of the normalized address), maskedEmail, shopName, stateLabel (Waiting while the last code is under 15 minutes old, else Expired), firstSeenAt, lastCodeAt, codeSends, lastFollowUpAt, followUpCount, canFollowUp }` — the raw address is never returned; `503 Attempts · unreadable` (`CHIGA-D-142`) |
| `POST /api/v1/ops/signup-attempts/:id/follow-up` | platform operator session + CSRF; sends the branded `Chiga · Finish setup` template (`AccessMail.SetupFollowUp`) to the stored address (no link, image or button), records `lastFollowUpAt` and `followUpCount` and returns `200 SignupAttemptRow`; at most one follow-up per attempt per 24 hours (`409 Attempt · followed up`); unknown or malformed id `404 Attempt · not found`; off `503 Mail · not available`; provider refused `502 Mail · not sent`; `503 Attempt · not saved` (`CHIGA-D-142`) |
| `GET /api/v1/tenants/:tenant/configuration/settings` | `Configuration.Settings.Read`; returns `{ items: SettingResponse[] }` ordered by key and effective date |
| `GET /api/v1/tenants/:tenant/configuration/settings/:key[?as_of=yyyy-MM-dd]` | `Configuration.Settings.Read`; row in force at `as_of` (today when omitted); `404 Settings · not found` when none is in force |
| `PUT /api/v1/tenants/:tenant/configuration/settings/:key` | `Configuration.Settings.Write` + CSRF; body `{ value, effectiveFrom }`; `200 SettingResponse`; same key + date corrects the row in place; blank value is valid |
| `GET /api/v1/tenants/:tenant/configuration/retention` | `Configuration.Retention.Read`; returns the six-class register, `importBlocked`, `blockCode` and `classesUnconfigured` |
| `POST /api/v1/tenants/:tenant/configuration/retention` | `Configuration.Retention.Write` + CSRF; body `{ recordClass, periodMonths, effectiveFrom, authority, note }`; appends a policy row and returns `201` register |
| `GET /api/v1/tenants/:tenant/configuration/product-lines` | `Configuration.ProductLines.Read`; returns `{ items, total, inUse }` with each line's grammar, derived sellable volume, derived capacity unit, returnable flag, resolved tax rate and state |
| `POST /api/v1/tenants/:tenant/configuration/product-lines` | `Configuration.ProductLines.Write` + CSRF; body `{ code, atomicUnit, unitsPerSellable, unitVolumeMl, returnable }`; `201 ProductLineResponse`; unknown/duplicate code and grammar refusals |
| `GET /api/v1/tenants/:tenant/configuration/product-lines/:code` | `Configuration.ProductLines.Read`; one line or `404 Product line · not found` |
| `PUT /api/v1/tenants/:tenant/configuration/product-lines/:code` | `Configuration.ProductLines.Write` + CSRF; changes the grammar on the immutable code; `422 Product line · in use` when an existing product's volume would no longer match |
| `GET /api/v1/tenants/:tenant/configuration/products` | `Configuration.Products.Read`; returns `{ items: ProductResponse[] }` ordered by SKU |
| `POST /api/v1/tenants/:tenant/configuration/products` | `Configuration.Products.Write` + CSRF; body `{ lineCode, sku, name, volumeMl, shelfLifeDays, taxRateCode }`; `201 ProductResponse`; duplicate SKU, volume/shelf-life refusals and unknown tax-rate code (`422 Product · tax rate not found`) |
| `GET /api/v1/tenants/:tenant/configuration/products/:sku` | `Configuration.Products.Read`; one product or `404 Product · not found` |
| `PUT /api/v1/tenants/:tenant/configuration/products/:sku` | `Configuration.Products.Write` + CSRF; changes `name`, `volumeMl`, `shelfLifeDays`, `taxRateCode`; SKU and line are immutable; unknown tax-rate code refused |
| `GET /api/v1/tenants/:tenant/configuration/price-lists[?as_of=yyyy-MM-dd]` | `Configuration.PriceLists.Read`; returns `{ items, total, current, scheduled, superseded }` with each effective-dated tiered price row and date-derived status |
| `POST /api/v1/tenants/:tenant/configuration/price-lists` | `Configuration.PriceLists.Write` + CSRF; body `{ sku, customerTier, scope, priceMinor, currency, effectiveFrom, effectiveTo }`; `201 PriceListItemResponse`; overlap refusal `422 Price list · overlaps`; a future price may close the prior open-ended window and append |
| `GET /api/v1/tenants/:tenant/configuration/tax-rates[?as_of=yyyy-MM-dd]` | `Configuration.TaxRates.Read`; returns `{ items, total, parts, inForce }` with each rate's ordered parts, `totalPercent` and date-derived state |
| `POST /api/v1/tenants/:tenant/configuration/tax-rates` | `Configuration.TaxRates.Write` + CSRF; body one rate with ordered parts; `201 TaxRateResponse`; overlap and part validation refusals |
| `GET /api/v1/tenants/:tenant/configuration/tax-rates/:id[?as_of=yyyy-MM-dd]` | `Configuration.TaxRates.Read`; one rate or `404 Tax rate · not found` |
| `POST /api/v1/tenants/:tenant/configuration/tax-rates/:id/close` | `Configuration.TaxRates.Write` + CSRF; body `{ effectiveTo }`; closes the window and returns the updated rate; `404 Tax rate · not found`, `422 Tax rate · window invalid` |
| `GET /api/v1/tenants/:tenant/configuration/credit-terms[?customer=&as_of=yyyy-MM-dd]` | `Configuration.CreditTerms.Read`; history for a customer (newest first), or the row in force per customer when `as_of` is supplied |
| `POST /api/v1/tenants/:tenant/configuration/credit-terms` | `Configuration.CreditTerms.Write` + CSRF; body `{ customer, limitMinor, currency, days, effectiveFrom, note }`; `201 CreditTermsResponse`; same/earlier date correction needs a note (`422 Credit terms · reason required`) |
| `GET /api/v1/tenants/:tenant/configuration/rate-cards[?as_of=yyyy-MM-dd]` | `Configuration.RateCards.Read`; returns `{ items, total }`; with `as_of` returns the in-force card per code; windows per code are inclusive |
| `POST /api/v1/tenants/:tenant/configuration/rate-cards` | `Configuration.RateCards.Write` + CSRF; body `{ code, unit, rateMinor, currency, effectiveFrom, effectiveTo }`; `201 RateCardResponse`; overlap `422 Rate card · overlaps`; `Rate card ·` field refusals |
| `GET`/`POST /api/v1/tenants/:tenant/dispatch/customers` | `Dispatch.LoadOut.Read` / `Dispatch.Customers.Write` + CSRF; `GET` returns `{ items, total, limitsMinor }`; `POST` body `{ code, name, area, phone, type, tier, creditLimitMinor, creditDays }`; `201 CustomerResponse` |
| `GET /api/v1/tenants/:tenant/dispatch/customers/:code` | `Dispatch.LoadOut.Read`; one customer or `404 Customer · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/dispatch/vehicles` | `Dispatch.LoadOut.Read` / `Dispatch.Vehicles.Write` + CSRF; `GET` returns `{ items, total, active }`; `POST` body `{ plate, type, capacityBags }`; `201 VehicleResponse` |
| `GET /api/v1/tenants/:tenant/dispatch/vehicles/:plate` | `Dispatch.LoadOut.Read`; one vehicle or `404 Vehicle · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/dispatch/riders` | `Dispatch.LoadOut.Read` / `Dispatch.Riders.Write` + CSRF; `GET` returns `{ items, total, trips, openVarianceMinor, active }`; `POST` body `{ code, name, phone, accountLogin }`; `201 RiderResponse` |
| `GET`/`PUT /api/v1/tenants/:tenant/dispatch/riders/:code` | `Dispatch.LoadOut.Read` / `Dispatch.Riders.Write` + CSRF; `GET` one rider; `PUT` body `{ name, phone }`; `200 RiderResponse` |
| `PUT /api/v1/tenants/:tenant/dispatch/riders/:code/account` | `Dispatch.Riders.Write` + CSRF; body `{ accountLogin }`; links or clears an existing access user account; `200 RiderResponse` |
| `POST /api/v1/tenants/:tenant/dispatch/riders/:code/active` | `Dispatch.Riders.Write` + CSRF; body `{ active, reason }`; retire requires a reason and clears the account; reactivate clears the reason; `200 RiderResponse` |
| `GET`/`POST /api/v1/tenants/:tenant/dispatch/routes` | `Dispatch.LoadOut.Read` / `Dispatch.Routes.Write` + CSRF; `GET` returns `{ items, total, stops, vehicles, plannedBags }`; `POST` body `{ name, weekday, riderCode, vehiclePlate, effectiveFrom, effectiveTo, stops }` writes route plus version 1; `201 RouteResponse` |
| `GET /api/v1/tenants/:tenant/dispatch/routes/:name` | `Dispatch.LoadOut.Read`; one route with versions newest first or `404 Route · not found` |
| `GET`/`POST /api/v1/tenants/:tenant/dispatch/load-outs[?date=]` | read `Dispatch.LoadOut.Read`; write `Dispatch.LoadOut.Write` + CSRF; `POST` body `{ tripNo, businessDate, routeName, routeVersion?, productSku?, stops[] }`; `201 LoadOutResponse` with trip snapshot, FEFO batch rows, per-stop credit gate and pending requests; malformed `400 Load-out · unreadable` |
| `GET /api/v1/tenants/:tenant/dispatch/load-outs/:tripNo` | `Dispatch.LoadOut.Read`; one load-out document with immutable snapshot fields, stops, batches, credit requests and checks, or `404 Load-out · not found` |
| `POST /api/v1/tenants/:tenant/dispatch/load-outs/:tripNo/confirm` | `Dispatch.LoadOut.Write` + CSRF; confirms a `ready` load-out (`200 LoadOutResponse`, status `loaded`); pending approval `422 Load-out · approval pending`; repeat `409 Load-out · already loaded` |
| `GET /api/v1/tenants/:tenant/dispatch/daily[?date=]` | `Dispatch.Summary.Read`; live daily dispatch over confirmed `loaded` load-outs and batch allocations: trips, vehiclesActive, stops planned/served/skipped, bags loaded/delivered/returned, value/credit/settlement totals, per-trip rows and three tie-out checks; `422 Dispatch · date invalid` for a malformed date |
| `GET /api/v1/tenants/:tenant/dispatch/delivery-list/:batchCode` | `Production.Batches.Read`; batch delivery list with `batchCode`, run, product, expiry, delivered bags, customers, latest `recallNo`/`purpose`, generated actor/time, service-order `rows[]`, `totals` and two tie-out checks; missing batch `404 Batch · not found` |
| `GET /api/v1/tenants/:tenant/dispatch/rider/today[?date=yyyy-MM-dd]` | `Rider.Today.Read`; resolves the active rider linked to the signed-in account through `dispatch_riders.account_login`, picks that rider's latest `loaded` trip for the date (settled last) and returns `RiderTodayResponse` — `shopName`, route/trip header, rider/vehicle, `tripStatus`/`tripOpen`, stop count and progress, stop rows with planned/unit/credit limit/available/recorded/pending labels, the fixed skip reasons (`Shop closed`, `Owner absent`, `Refused delivery`) and cash/MoMo/credit money labels; `422 Rider · not linked`, `422 Rider · inactive`, `422 Rider · date invalid`, `404 Rider · no trip` |
| `POST /api/v1/tenants/:tenant/dispatch/rider/stops/:stopId` | `Rider.Stops.Write` + CSRF; `stopId` is `<tripNo>:<sequence>`; body `RiderStopCaptureRequest { clientEventId, deviceId, localSeq, occurredAt, kind, paymentMode?, bags?, reason?, note? }`; `kind: sale` (`cash`/`momo`/`credit`, bags 1..planned) or `kind: skip` (one of the three canonical reasons); `201 RiderStopCaptureResponse` with result code `recorded`, `skipped` or `credit_approval_pending` (credit above `creditAvailableMinor` records/reuses a pending `dispatch_credit_requests` row with source `rider_offline`, `accepted:false`, `pending:true`, `CR-0001`-style request no, `message: Stop stays open · not counted as served`); same `clientEventId` replays the stored receipt with `duplicate:true`; second event for a captured stop `409 Stop · already recorded`; settled trip `422 Trip · locked`; malformed `400 Stop · unreadable`; refusals `Stop · event required/invalid`, `Stop · device invalid`, `Stop · note too long`, `Stop · not found`, `Stop · not on trip`, `Stop · kind invalid`, `Stop · mode invalid`, `Stop · bags invalid`, `Stop · reason required/invalid` |
| `POST /api/v1/tenants/:tenant/dispatch/rider/sync` | `Rider.Stops.Write` + CSRF; body `RiderSyncRequest { clientVersion, deviceId, deviceLabel?, platform?, appVersion?, events[] }`; supported versions `1.3.0`, `1.4.0`; an unsupported `clientVersion` returns `200` with `clientVersionSupported:false`, `paused:true`, `pauseReason:'version'`, `queueKept:true`, `message:'Update · required'`, `supportedVersions:'1.3.0, 1.4.0'`, no results and no device/event write; a supported sync registers the device `active` and applies each event through `RecordStop`, returning `RiderSyncResponse { clientVersion, clientVersionSupported, supportedVersions, paused, pauseReason, wipe, deviceId, deviceState, queueKept, accepted, duplicate, pending, conflicts, refused, message, results[], today }`; each result carries `accepted`/`duplicate`/`pending`/`conflict`/`refused`, `resultCode` (`recorded`, `skipped`, `credit_approval_pending`, `stop_outcome_conflict`, `device_revoked`, or a refusal code) and `resultLabel`; a second device posting a captured stop keeps the first receipt, appends one append-only suggestion (`status: kept_as_suggestion`, `winnerClientEventId`, `winnerDeviceId`, `winnerRecordedLabel`, `winnerBags`, `winnerPaymentMode`, `winnerAmountMinor`), returns `conflict:true`, code `stop_outcome_conflict`, label `Stop {n} · two devices`, message `Earlier receipt wins · late one kept as a suggestion`, `winnerDeviceId`/`winnerRecordedLabel`/`winnerBags`/`winnerPaymentMode`/`winnerAmountMinor` and replays as `duplicate:true` with no second suggestion; a revoked device returns `deviceState:'revoked'`, `wipe:true` when wipe was requested, `message:'Device · revoked'`, every event refused `device_revoked`, `today:null`; a wiped device returns `deviceState:'wiped'`, `wipe:false`; malformed `400 Sync · unreadable` |
| `POST /api/v1/tenants/:tenant/dispatch/rider/devices` | `Rider.Stops.Write` + CSRF; body `RiderDeviceRegisterRequest { deviceId, label?, platform?, appVersion? }`; `201 RiderDeviceResponse`; re-register updates label/platform/version; revoked or wiped device `422 Device · revoked`; another rider's device `422 Device · not on rider`; missing id `422 Device · id required`; long/invalid id, label, platform or version `422 Device · id invalid`, `Device · label too long`, `Device · platform too long`, `Device · version too long`; malformed `400 Device · unreadable` |
| `POST /api/v1/tenants/:tenant/dispatch/rider/devices/:deviceId/wiped` | `Rider.Stops.Write` + CSRF; the rider acknowledges the wipe on their own handset; `200 RiderDeviceResponse` (`status:'wiped'`, `wipedAt`, `stateLabel:'Wiped'`); idempotent on repeat; active device `409 Device · not revoked`; unknown `404 Device · not found`; another rider's device `422 Device · not on rider` |
| `GET /api/v1/tenants/:tenant/dispatch/devices` | write bridge `Dispatch.Riders.Write` / `Dispatch.LoadOut.Read` (owner and supervisor; QA, accountant, rider `403 Access · not permitted`); returns `RiderDeviceListResponse { items, total, active, revoked, wiped }` ordered active → revoked → wiped, last seen descending; each row `deviceId`, `riderCode`, `riderName`, `label`, `platform`, `appVersion`, `status`, `stateLabel` (`Active`, `Revoked`, `Revoked · wipe on next connection`, `Wiped`), `wipeRequested`, `lastSeenAt`/`lastSeenLabel` (`d MMM HH:mm` or `—`), `revokedAt`, `wipedAt` |
| `POST /api/v1/tenants/:tenant/dispatch/devices/:deviceId/revoke` | write bridge `Dispatch.Riders.Write` / `Dispatch.LoadOut.Write` + CSRF (owner or supervisor); body `{ wipe?: boolean }` (default `true`); sets `status:'revoked'`, `revokedAt`, `revokedBy` and `wipeRequested`/`wipeRequestedAt`/`wipeRequestedBy`; revoking an already revoked device with `wipe:true` sets the pending wipe request; wiped device `409 Device · already wiped`; unknown `404 Device · not found`; malformed `400 Device · unreadable` |
| `POST /api/v1/tenants/:tenant/dispatch/routes/:name/versions` | `Dispatch.Routes.Write` + CSRF; body `{ riderCode, vehiclePlate, effectiveFrom, effectiveTo, stops }`; appends the next version, closing an open prior version the day before; `201 RouteResponse` |
| `POST /api/v1/tenants/:tenant/access/bootstrap` | creates the first owner `{name, login, password}` or `{name, login, prehash}`; `201`; a second call is `409 Access · already set up` |
| `POST /api/v1/tenants/:tenant/access/sessions` | sign-in `{login, password}` or `{login, prehash}` (a shell built before CHIGA-D-133 may also send `legacyPrehash` beside `prehash`); `200 AccessSessionResponse` + `__Host-chiga_session` cookie; wrong credentials `401 Credentials · invalid`; unknown body fields (including `role`) are ignored. `prehash` is the browser-stretched secret (PBKDF2-SHA256, 600,000 iterations, salt `chiga-prehash:v2:<normalized login>`, 64 lowercase hex); a `prehash-sha256$salt$hash` row verifies with one salted SHA-256 and no KDF. The retired salt `nsuosika-prehash:v1:<normalized login>` is accepted only as `legacyPrehash` beside a current `prehash`: a row stored under it verifies and re-stores under the current prehash on that sign-in. A legacy `pbkdf2-sha256$…` row verifies with the password and upgrades to a prehash row when the sign-in carries both |
| `GET /api/v1/tenants/:tenant/access/session` | current session (user, roles, permissions, csrfToken, expiresAt); `401 Session · signed out` / `Session · expired` |
| `POST /api/v1/tenants/:tenant/access/sign-out` | authenticated + CSRF; revokes session, `204`, clears cookie |
| `GET /api/v1/tenants/:tenant/access/catalog` | `RolesRead`; 75-permission catalog with labels/groups |
| `GET /api/v1/tenants/:tenant/access/roles` | `RolesRead`; `{defaultCount, customCount, catalog, roles}` with each role's grants, members and counts |
| `POST /api/v1/tenants/:tenant/access/roles` | `RolesManage`; creates a custom role `{name, description}`; `201`; duplicate `409 Role · exists`; invalid `400 Role · refused` |
| `PUT` / `DELETE /api/v1/tenants/:tenant/access/roles/:role/grants/:permission` | `GrantsManage`; caller must already hold the permission (`403 Access · not permitted`); unknown permission `400 Permission · not found`; missing role `404 Role · not found` |
| `PUT` / `DELETE /api/v1/tenants/:tenant/access/roles/:role/members/:user` | `Identity.Roles.Manage`; assigns/removes a user; `200` role view; missing user/role `404` |
| `GET /api/v1/tenants/:tenant/access/users` | `Identity.Users.Read`; lists users with roles |
| `POST /api/v1/tenants/:tenant/access/users` | `Identity.Users.Manage`; creates a user `{name, login, password}` or `{name, login, prehash}`; `201`; duplicate `409 User · exists` |
| `POST /api/v1/tenants/:tenant/access/users/:user/revoke` | `Identity.Users.Manage`; revokes all that user's sessions; returns `{revoked}` |
| `GET /api/v1/tenants/:tenant/access/email` | authenticated; the signed-in user's own address as `{email, masked, verified, verifiedAt, mailReady, notice}`; `notice` is `Code sent` while a code is pending, else null; `mailReady` is true when Resend is configured or the dev sink is on |
| `POST /api/v1/tenants/:tenant/access/email` | authenticated + CSRF; `{email}` normalizes and stores the address and sends a 6-digit code (15 min, 3 an hour); `200` state; invalid `400 Email · invalid`; over the limit `429 Email · too many codes`; no transport `503 Mail · not available` |
| `POST /api/v1/tenants/:tenant/access/email/verify` | authenticated + CSRF; `{code}`; `200` state with `verified: true` and an audit row `access_email`; wrong `422 Email code · invalid` (five misses clear the code); expired `422 Email code · expired` |
| `POST /api/v1/tenants/:tenant/access/password/forgot` | signed out; `{login}`; `200 {accepted: true}` — for a registered active user with a verified email it mails a 6-digit code (15 min); the hour allows three requests per login and the fourth answers `429 Reset · too many codes` whether or not the login exists, so the throttle never tells logins apart; no transport `503 Mail · not available`; provider refused the reset mail `502 Mail · not sent` (`CHIGA-D-150`) |
| `POST /api/v1/tenants/:tenant/access/password/reset` | signed out; `{login, code, password}` or `{login, code, prehash}`; sets the new credential, revokes every session for the user, clears sign-in lockout, writes an audit row `access_reset`, `200 {reset: true}`; wrong `422 Reset code · invalid`, expired `422 Reset code · expired`, `400 Access · refused` when no credential is sent |
| `GET /api/v1/public/mail-sink` | dev only (`CHIGA_MAIL_SINK=true` and no `RESEND_API_KEY`); newest-first `{mails: [{to, subject, text, html}]}` from the OPS KV sink; `404` otherwise |

`Cron` writes only the R2 heartbeat and no tenant ledger rows. The queue consumer
appends only the addressed tenant's own `audit_events`; any other tenant is
unreachable from that object.

## Access contract (W0-03)

**Permission universe:** `AccessCatalog` declares 75 permissions (9 access, 16
configuration, 50 product/reporting). Five default bundles seed once per tenant
and never overwrite later edits:

| Bundle | Grants | Notes |
| --- | ---: | --- |
| `owner` | 53 | all access and all 16 configuration grants; dispatch master data, approvals, day-close write, reports and report-signature approval; no QA release, ledger/trial-balance/payables/tax-return/report-preparer or operational posting grants |
| `supervisor` | 12 | production, stock, load-out, dispatch summary |
| `qa` | 3 | `Production.Releases.Manage`, `Production.Batches.Read`, `Production.Runs.Read` |
| `accountant` | 12 | cashbook, debtors, payments, credit notes, day close, reports, ledger, trial balance, statements, tax return |
| `rider` | 3 | `Rider.Today.Read`, `Rider.Stops.Write`, `Settlement.Trips.Read` |

A role is data: routes check permission names, never role names. A custom role is
created at runtime; its grants and members are edited through the endpoints
above. Removing a grant from a seeded default persists across requests. Grant
editing is refused when the caller does not already hold the permission.

**Session cookie:** `__Host-chiga_session` — `HttpOnly`, `Secure`,
`SameSite=Lax`, `Path=/`, `Max-Age=43200` (12 hours), no `Domain`. The raw
token is 32 random bytes hex; only its SHA-256 hash is stored in
`access_sessions.token_hash`; the raw token never appears in a JSON response.
Expired or revoked sessions return `401 Session · expired` and clear the
cookie; a missing cookie returns `401 Session · signed out`.

**CSRF:** every authenticated `POST`/`PUT`/`DELETE`/`PATCH` requires
`X-CSRF-Token` equal to the session's random `csrfToken` (fixed-time compare).
A missing or wrong header is `403 Access · not permitted`. Reads do not require
it.

**Passwords:** PBKDF2-SHA256 with a 16-byte random salt and stored format
`pbkdf2-sha256$<iterations>$<salt>$<hash>`. Desktop/default uses 100,000
iterations; the Worker uses 10,000 iterations because managed PBKDF2 in NetWasm
measured about 8.7 s per hash at 100,000; `AccessCrypto.WorkerIterations` is
passed by `TenantDurableObject`. All refusal copy is state words
(`Access · not permitted`, `Credentials · invalid`, `Session · expired`) and is
checked by `scripts/copy-audit.py`.

**Bootstrap:** `POST .../access/bootstrap` creates the only initial owner and is
refused once any user exists. In production this endpoint should be gated by
tenant provisioning; local W0-03 exposes it to prove first-run setup.

**Email verification and reset (CHIGA-D-132):** the address, the pending code
and the reset code live in `tenant_meta` (`access.email.<userId>`,
`access.reset.<sha256(login)>`) as pipe-delimited fields; the forgot-request
hourly window lives beside them in `access.reset_window.<sha256(login)>`
(`windowStart|sentCount`, written for every login so the throttle never tells
logins apart, CHIGA-D-150); a code is stored as
the SHA-256 of `email:<userId>:<code>` or `reset:<userId>:<code>`, never in
clear text. `AccessStore` holds the limits (6-digit code, 15 minutes, 5
attempts, 3 sends an hour per user or login; the fourth forgot request
answers `429 Reset · too many codes`). The Durable Object answers the
four access routes with an internal delivery envelope (`AccessEmailDelivery` /
`AccessPasswordForgotDelivery`) carrying the public state plus the mail; the
Worker sends the mail and returns only the state, so a code never reaches a
client response. `Mailer.Mode` picks `resend` (`RESEND_API_KEY` secret;
`MAIL_FROM` optional, defaults to `Chiga <onboarding@resend.dev>`), `sink`
(`CHIGA_MAIL_SINK=true` in local `wrangler.jsonc` only; messages land in
`OPS` KV under `mail:sink:<ms>:<id>` for `GET /api/v1/public/mail-sink`), or
`off`. Precedence (CHIGA-D-136): a key saved by the platform operator under
`OPS` KV `ops:mail:settings` wins over `RESEND_API_KEY`; the saved sender wins
over `MAIL_FROM`, which wins over the default; then the dev sink, else off.
With mail off, `GET .../access/email` still answers with
`mailReady: false`; the send routes refuse `503 Mail · not available`.
`POST .../access/email` for an address already verified sends no second mail;
a reset revokes every session for the user and clears the sign-in lockout.

**Branded mail templates (CHIGA-D-139):** every outbound message is built by
`AccessMail` as `AccessMailMessage { to, subject, text, html }`: a branded,
table-based HTML template (Chiga wordmark, shop name, heading, the 6-digit code
in a bordered block, expiry note, footer) plus the same content as plain text
for feature-phone and text-only clients. The templates carry no link, image or
button, so a fishing mail cannot copy a branded action, and the code never
appears in the subject line. `Mailer` posts both `text` and `html` to Resend;
the dev sink stores both fields so smokes can assert the template. Verify
(`Chiga · Verify email`), reset (`Chiga · Reset password`) and the platform
test (`Chiga · Test email`, sender in the body) share the same layout; dynamic
text (shop name, login, sender) is HTML-escaped.

**Scope note:** the W0-02 foundation routes (`health`, `backup`, `restore`,
`meta`, `events`, `connect`) and the W0-05 fixture/acceptance routes
(`fixture/load`, `close/day-close`, `dispatch/summary`, the fixture fallback on
`production/runs`, `settlement/trips`, `owner/money-view`) stay on the foundation contract and are
not yet behind a shop session. The three routes that write or serve the demo
fixture (`POST .../fixture/load`, `GET .../dispatch/summary`, `GET
.../settlement/trips`) are additionally gated at the Worker by
`CHIGA_FIXTURE_LOAD=true` and answer `404 Fixture · not available` otherwise;
the local `wrangler.jsonc` sets the variable, the production deploy leaves it
unset (`--var CHIGA_FIXTURE_LOAD:false`). The W6-02/W6-03/W6-04 platform ops routes
(`GET /api/v1/ops/health`, `GET /api/v1/ops/alerts`, `GET /api/v1/ops/errors`,
`GET /api/v1/ops/telemetry`, `GET /api/v1/ops/backup`,
`POST /api/v1/ops/backup/:tenant/import`,
`GET /api/v1/ops/mail`, `PUT /api/v1/ops/mail`, `DELETE /api/v1/ops/mail`,
`POST /api/v1/ops/mail/test`,
`GET /api/v1/ops/signup-attempts`,
`POST /api/v1/ops/signup-attempts/:id/follow-up`,
`GET /api/v1/ops/settings`, `PUT /api/v1/ops/settings`,
`GET /api/v1/ops/operators`, `POST /api/v1/ops/operators`,
`PUT /api/v1/ops/operators/:login`, `POST /api/v1/ops/sessions/sign-out-all`,
`GET /api/v1/ops/tenants/:tenant/verification`) and the
tenant `POST /backup` / `POST /restore` routes are gated by the W6-10 platform
operator session (`__Host-chiga_platform_session`, OPS KV records
`platform:session:<sha256(token)>`, 12 h TTL): anonymous is
`401 Platform · signed out`, a mutation missing `x-csrf-token` is
`403 Platform · not permitted`, wrong credentials is
`401 Platform · credentials invalid` and an unconfigured worker is
`503 Platform · not configured`. Local dev, tests and the container pass
`PLATFORM_OPERATOR_LOGIN=platform@chiga.local`,
`PLATFORM_OPERATOR_PASSWORD=platform-local-2026`,
`PLATFORM_OPERATOR_NAME=Platform Operator`; production must override them.
Named operators stored in `OPS` (`platform:operator:<login>`) sign in with the
browser-stretched prehash (`chiga-platform-prehash:v1:<login>`) and replace the
deploy-secret fallback; the env operator stays a break-glass sign-in until
removed (CHIGA-D-138). While the platform settings switch `maintenance` is on,
every non-read request under `/api/v1/tenants/*` and
`POST /api/v1/public/onboarding` answers `503 Platform · maintenance` before
routing, while reads, the public policy/notice routes and the platform ops
routes stay open so the operator can lift it.
Production may additionally set `RESEND_API_KEY` and `MAIL_FROM` (Worker
secrets); the platform operator can also save the provider key and sender
from the platform `Mail` screen (`PUT /api/v1/ops/mail`), which takes priority
over the deploy variables. Without a saved key or the secrets the send routes
answer `503 Mail · not available` and the dev sink stays off.
Platform reads carry no amount, cost, customer or rider name, and import is the
mutating one (it registers the tenant in `OPS`). Shop access routes above are
session- and permission-gated now. The W1-01 configuration routes are likewise
session-, permission- and CSRF-gated; `POST /api/v1/public/onboarding` is
intentionally anonymous and only succeeds for a tenant with no owner yet.

## Configuration contract (W1-01/W1-02)

### New-shop onboarding

`POST /api/v1/public/onboarding` is the anonymous first-run setup endpoint. It
accepts the four-frame setup body (`shopName`, `shopCode`, `manifestName`,
`paymentInstruction`, `ownerFirstName`, `ownerLastName`, `ownerLogin`,
`ownerEmail`, `emailCode`, `ownerPassword`, `unitsPerBag`, `sachetVolumeMl`,
`shelfLifeDays`, `productSku`, `productName`, `bagPriceMinor`, `currency`,
`cashAccountName`, `momoWalletName`, `momoMsisdn`, `momoFloatTargetMinor`,
optional `inviteCode`).
Before `SetupStore.Validate`, the Worker reads the platform onboarding settings
(CHIGA-D-138): `closed` answers `403 Shop · onboarding closed`; `invite` compares
`inviteCode` (case-insensitive) with the saved code and answers
`422 Shop · invite code invalid` on a mismatch. Validation in
`SetupStore.Validate` runs in the Worker before the DO stub is obtained and then
before `ApplyPending` / any write, so a refused request leaves neither a schema
nor a partial shop behind:

- required text: `shopName` (`Setup · trading name required`), `ownerFirstName`
  (`Setup · first name required`), `ownerLogin` (`Setup · phone or email
  required`), `ownerPassword` (`Setup · password required`), `productSku`
  (`Setup · SKU required`), `productName` (`Setup · product name required`),
  `cashAccountName` (`Setup · cash box required`);
- `shopCode`: trimmed lower-case `^[a-z0-9]+(?:-[a-z0-9]+)*$` (2–64),
  otherwise `Setup · shop code invalid`;
- `currency`: three ASCII letters upper-cased, otherwise `Setup · currency
  invalid`;
- wallet pair: wallet name without number → `Setup · wallet number required`;
  number without name → `Setup · wallet name required`; both blank is the
  cash-only shop;
- numbers: `unitsPerBag > 0` with no overflow (`Setup · units per bag invalid`),
  `sachetVolumeMl > 0` (`Setup · ml per sachet invalid`), `shelfLifeDays > 0`
  (`Setup · shelf life invalid`), `bagPriceMinor > 0` (`Setup · bag price
  invalid`), `momoFloatTargetMinor ≥ 0` (`Setup · float target invalid`);
- sign-up email (CHIGA-D-140): `ownerEmail` is required and normalized like an
  access email (`Setup · email required` when blank, `Setup · email invalid`
  when malformed), and `emailCode` must match the pending code mailed by
  `POST /api/v1/public/onboarding/email` (`Email code · required`,
  `Email code · invalid` after 5 wrong attempts, `Email code · expired` after
  15 minutes); the code is single-use and restored when the tenant DO refuses
  (for example `409 Setup · shop code exists`), and the created owner's address
  is stored as verified (`access.email.<userId>`), so password reset works at
  once;
- malformed JSON → `400 Setup · unreadable`; field length overflow →
  `422 Setup · field too long`.

A valid onboarding bootstraps the owner through `AccessStore.BootstrapOwner`
(owner role and the five default bundles; 53 owner grants including settings and
retention read/write) and records the confirmed sign-up email as verified
through `AccessStore.ConfirmEmail`, seeds effective-today `shop.name`, `shop.manifest_name`
and optional `shop.payment_instruction` settings, sets `tenant_meta.name`, adds
the `sachet`/`bag` product line (`units_per_sellable`, `unit_volume_ml`,
returnable 0), the product (`volume_ml = unitsPerBag × sachetVolumeMl`,
`shelf_life_days`, nullable tax code) and its opening `retail`/`Opening` price
in `configuration_price_items`, creates the `cash` account (float target 0) and
the optional `momo` account (MSISDN + float target), then appends one `setup`
audit event. It returns `201 OnboardingResponse`: `tenantId`, `shopCode`,
`shopName`, `ownerLogin`, `productSku`, `priceList`, `cashAccountCode`,
`momoAccountCode` (`null` when no wallet was supplied). A tenant that already
has an owner refuses a second onboarding with `409 Setup · shop code exists`.

### Public batch passport (W6-01)

`GET /api/v1/public/tenants/:tenant/batches/:batchCode/passport` and the HTML
page `GET /passport/:tenant/:batchCode` are the public, read-only batch status:
`BatchStore.GetPassport` reads only `production_batches` (code, product,
expiry date, release time) and the batch's `production_recalls` row (recall
number, reason, raised date), plus the shop name from `tenant_meta`. The
projection has no customer, rider, price, cost, bag-count or ledger field and
`PassportPage.RenderHtml` escapes every value and emits no script.

`Worker.ServePassportAsync` reads the `PASSPORTS` KV binding at
`PassportCache.Key(tenant, batchCode)` (`passport:v1:<tenant>:<batchCode>`,
TTL `300 s`) and answers with `x-passport-cache: hit`; on a miss it calls the
tenant DO path `/api/v1/tenants/:tenant/public/passport/:batchCode` (which
requires no session), stores the JSON verbatim in KV and answers with
`x-passport-cache: miss`. `TenantDurableObject` deletes the key inside
`InvalidatePassportAsync` after a QA release (the batch released by the run)
and after a recall is raised, so a recall is visible on the next read; a KV
failure never fails the ledger write. `ShellPolicy` treats `/passport` as a
bypass prefix (`no-store`, never the shell document) and the service worker
never caches it.

### Cron reminders and watchdog (W6-02)

`wrangler.jsonc` schedules `0 6 * * *`. `Worker.ScheduledAsync` writes
`ops/cron-heartbeat.json` to `BACKUPS` (`CronHeartbeat { cron, scheduledAt,
ranAt }`) on every trigger, then on the reminder schedule lists the `OPS` KV
prefix `ops:tenant:` and, per registered tenant, sends one `TenantEventEnvelope`
to `EVENTS` (`kind: "ops.reminder.sweep"`) and calls the tenant DO's
`POST /internal/ops/backup` directly for the daily backup. The cron writes no
tenant row; `RegisterTenantAsync` writes the registry key after onboarding
commits and never fails the onboarding response.

`Worker.QueueAsync` routes `ops.reminder.sweep` to the tenant DO's
`POST /internal/ops/sweep` with `OpsSweepRequest { schedule, at }`, telemetry
to `POST /internal/telemetry/events` and every other kind to
`POST /internal/events`. `tenant.admin.sync` is the exception (`CHIGA-D-152`):
the envelope carries no payload — `QueueAsync` reads the registry record,
applies its `pendingSync` change through the DO's
`PUT /internal/platform/tenant` and clears `pendingSync` only when the record
still holds the same change, retrying the message on failure, so an older
message can never overwrite a newer edit. The daily backup is not a queue kind: inside the
SharpFlare queue export a DO call that performs an R2 write leaves the export
pending after the acknowledgement, which stalls every later batch, so the cron
awaits the DO's `POST /internal/ops/backup` itself. That route runs the same
full format 2 export as the operator backup route, writes
`tenants/<tenant>/backup.json` to R2 and records the backup check (no ledger
row is written). The platform `GET /api/v1/ops/backup` row then shows a
backup label ending `· format 2`. The DO's
`OpsStore.Sweep` reads only the tenant's own facts:

- **Bill due** — an open supplier bill (`total_minor` net of `payables_payouts`
  booked on or before the sweep day) due within 30 days or overdue; basis
  `Due d MMM yyyy` or `Overdue · d MMM yyyy`; subject `{docNo} · {supplierCode}`.
- **Recall follow-up** — a non-closed `production_recalls` row whose batch has
  delivered stops with no `told`/`unreachable` notice; basis `{n} stop(s)
  pending`; subject `{recallNo} · {batchCode}`.
- **Revocation expiry** — a `dispatch_rider_devices` row with status `revoked`
  and `wipe_requested = 1` (wipe not yet acknowledged); basis `Wipe pending ·
  d MMM yyyy`; subject `{deviceId}`.

The sweep upserts by `alert_key`, keeps an existing open row (only refreshing
kind/subject/basis/due date), reopens a resolved row if the fact returns, and
marks an open row `resolved` when its candidate disappears. It writes only
`ops_alerts`; no ledger table is touched, so a repeated sweep is idempotent and
keeps `raised_at`. The tenant read `GET /api/v1/tenants/:tenant/ops/alerts`
returns the rows and the check `Check · N open + M clear = T alerts`;
`TenantDurableObject` also exposes the internal `GET /internal/ops/alerts` for
the platform aggregate.

The external watchdog (`OpsWatchdog.Evaluate`) reads the cron heartbeat from
`BACKUPS`, polls `GET /api/v1/tenants/:tenant/health` for every registered
tenant and reads the TLS variables from `WATCHDOG_TLS_HOST` and
`WATCHDOG_TLS_EXPIRES_ON`. Cron is stale after 26 hours (one missed daily run
plus two hours); tenant health passes only when every registered DO reports
`Healthy` and the `OPS` registry read succeeds; an SSL date within 30 days is `Expiring`, a past date `Expired`, and
a missing or unparseable date `Unknown` (which degrades the overall state
rather than faking `Valid`). The `Worker` check is a real `OPS` KV read probe,
not a constant pass. No ops read exposes a `GH¢` amount, customer or rider
name.

`OpsWatchdog.EvaluateFleet` adds the fleet checks and staleness findings
(`CHIGA-D-130`): a tenant whose last backup is missing or older than 26 h is
`backup_stale`; a tenant whose last reminder sweep (`ops.last_sweep_at` in
`tenant_meta`) is missing or older than 26 h is `sweep_missed`; a tenant with
pending migrations is `schema_pending`. The daily cron also runs each tenant's
verification drill for yesterday (`GET /internal/verification?date=<yesterday>`)
and keeps the evaluated result in `OPS` KV at `ops:verification:<tenant>`
(`VerificationSnapshot`); the platform Alerts read adds a `verification` row
per snapshot (open on a failed drill, clear on a held one) and the Health
`Verification` fleet check reports `N of M hold`. A day with no posted
activity is not stored.

Every request gets an `x-request-id` response header (the incoming header
when present, otherwise a generated hex id). `ForwardToTenantAsync` counts a
tenant request whose response is `400+` other than `401`/`403` in that tenant's
`ops_request_errors` (route class = first path segment, status, request id) —
counts only, never the body — and the platform `GET /api/v1/ops/errors`
aggregates them for the Errors screen. Both `wrangler.jsonc` files enable
Cloudflare Workers Logs (`observability.enabled`), so Worker exceptions are
also visible in the dashboard beside the counters.

### Factory-floor telemetry (W6-03)

Three ingestion paths converge on the tenant DO:

1. **WebSocket** `GET /api/v1/tenants/:tenant/telemetry/connect` upgrades a
   supervisor session (`Production.Runs.Write`) to a socket tagged
   `telemetry`; `WebSocketMessageAsync` sends each JSON frame to
   `TelemetryStore.Ingest` and answers with `TelemetryIngestResponse`. Order
   and duplicate checks are synchronous, so a repeat answers
   `Telemetry · duplicate` on the same socket.
2. **Queue** `POST /api/v1/tenants/:tenant/telemetry/events` validates the
   event in the DO (`TelemetryStore.Prepare`), sends a `production.telemetry`
   `TenantEventEnvelope` to `EVENTS` and answers `202`. `Worker.QueueAsync`
   routes that kind to the tenant DO `POST /internal/telemetry/events`, which
   calls `TelemetryStore.Ingest` and answers `201` accepted or `200` for a
   duplicate or refusal (so the queue acks instead of retrying a rejected
   event).
3. **DO** — after an ingest that was accepted or recorded a duplicate, the
   tenant DO writes its read (`TelemetryStore.List`) to R2
   `ops/telemetry/<tenant>.json` (`WriteTelemetrySnapshotAsync`), at most once
   per `CHIGA_TELEMETRY_SNAPSHOT_SECONDS` (default 60; local `wrangler.jsonc`
   sets `0` so every ingest writes); the last write time lives in
   `tenant_meta` `telemetry.snapshot_at` and a failed write never fails the
   ingest. `GET /api/v1/ops/telemetry` aggregates those snapshots (R2 get per
   registered tenant) and never opens a tenant DO — the DO fan-out exceeded
   the Workers Free 10 ms CPU budget (Cloudflare `error code: 1102`, HTTP
   503) (CHIGA-D-151). A tenant with no snapshot yet contributes no rows
   until its next ingest.

Channels are fixed: `sealer_count` (unit `bags`, whole bags), `film_kg` (unit
`kg`, decimal), `water_pulse` and `ecg_pulse` (unit `pulses`, whole counts).
Every event must name an existing `production_runs.run_no` on the same
machine (`422 Telemetry · machine mismatch` otherwise). `event_id` and the
stream key `(machine, channel, sequence)` are unique on
`production_telemetry_events`; a duplicate is never appended to the event
table and is recorded once in append-only `production_telemetry_rejections`
with reason `duplicate`. Both tables carry no-update/no-delete triggers.

Film g/bag is derived on read from accepted events for the run:
`film_kg × 1000 ÷ sealer_count bags`, rounded to two decimals. The run summary
reads the effective-dated film norm and tolerance for the run's business date
and reports `Flagged` when `|deviation| > tolerance`, `In norm` otherwise,
`No reading` until both bags and film arrive, and `No norm` when the shop has
no norm settings. Each accepted ingest response returns the updated
`filmGramsPerBag` for its run. No telemetry read carries a `GH¢` amount,
customer or rider name.

### Backup, export, restore and retention admin (W6-04)

The W0-02 `POST …/backup` and `POST …/restore` routes keep R2 snapshot format
1 (summary data only). W6-04 adds the full-portability path:

1. **Export** — `GET /api/v1/tenants/:tenant/backup/export` opens the DO and
   returns `TenantExportPackage { format: 2, tenant, schemaVersion, takenAt,
   tableCount: 96, rowCount, checksum, tables[] }`. Every schema-owned table is
   serialised with its live PRAGMA column list and string rows in `rowid`
   order; `checksum` is the SHA-256 over the canonical table/column/row text.
   The response is a download (`content-disposition: attachment`).
2. **Import** — `POST /api/v1/ops/backup/:tenant/import` forwards the package to
   `POST /internal/backup/import` on the named tenant DO. Import never merges:
   it requires an empty target (every table except `schema_migrations` has zero
   rows), a matching tenant id, `format: 2`, a schema version not newer than
   the target, the exact table set and column lists, a matching checksum, and
   the package's retention policies fully answered
   (`Retention · not configured` otherwise). Row lists insert in table order;
   `schema_migrations` is not copied. After insert it records a
   `backup_checks(kind='restore', object_key='ops/import/{tenant}')` row and
   reads the fixture day back: both identity checks must hold for
   `verified: true` (`Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags`,
   `Check · 6,155.00 + 85.00 short = 6,240.00 value loaded`). A successful import
   registers the tenant in the `OPS` KV registry.
3. **Retention gate** — `POST /api/v1/tenants/:tenant/retention/purge` returns
   the six record classes with their `cutoffDate` once all classes carry a
   period, and refuses `409 Retention · not configured` while any remains blank.
   The response note is `Retention gate · no rows removed`; the route performs
   no DELETE. The same `RequireImportAllowed()` gate refuses an export whose
   own retention policies are blank.
4. **Audit export** — `GET /api/v1/tenants/:tenant/audit/export` reads the
   append-only trail through `AuditTrailStore.ExportRows` and returns
   `AUD-0001` as JSON (`Reporting.Ledger.Read`) or CSV
   (`recorded_at,recorded_label,actor,object,action,reason,document,kind,source`)
   with `x-audit-checksum` / `x-audit-rows` headers.
5. **Platform summary** — `GET /api/v1/ops/backup` fans `GET /internal/backup`
   across the `OPS` registry and returns the frame's six counts and rows; the
   `Restore check` card fields are carried per row (`snapshotLabel`,
   `purgeLabel`, `checks`). No ops backup read exposes a `GH¢` amount, customer
   or rider name.

The W6-04 smoke (`scripts/smoke-backup-admin.mjs`) proves the full loop on two
local `workerd` instances: export from instance A, stop it, start a fresh
instance with an empty DO B, import the package, then read `/health` and
`/api/v1/ops/backup` on B — schema 29 · 97 tables, both identities verified and
the fresh-object health byte count reported.

### Effective-dated shop settings

Settings are rows keyed by `(key, effective_from)` with `value` and `authority`
(`Owner` for shop identity writes). `GET …/settings/:key?as_of=` returns the row
with the greatest effective date not later than `as_of` (UTC today when omitted);
`GET …/settings` lists every row ordered by key/date. A PUT with the same key and
effective date corrects that row in place; a new date appends a future row
without changing the row in force today; a blank value `""` is a valid setting.
Refusals: `Settings · key required`, `Settings · key too long`, `Settings ·
value required`, `Settings · value too long`, `Settings · effective from
invalid`, `Settings · date invalid`, `Settings · unreadable`, `Settings · not
found`. Both routes require a valid session cookie and the permission named in
the HTTP table; mutations also require `X-CSRF-Token`.

### Retention register and import block

`RetentionStore` declares the six frame record classes in order — `production`
(`Production`), `quality` (`Quality`), `stock` (`Stock`), `sales` (`Sales`),
`money` (`Money`), `identity` (`Identity`) — and maps each key to its
`recordClassLabel`. A fresh tenant has no policy rows: every class reports
`periodMonths: null`, `state: "unconfigured"`, `classesUnconfigured: 6`,
`importBlocked: true` and `blockCode: "retention_unconfigured"`. Policy writes
are append-only rows; the newest by `effectiveFrom` then `id` is the register
answer. `POST …/retention` accepts a blank period (`periodMonths: null`) as a
real recorded row preserving `authority` and `note`; it refuses unknown classes
(`Retention · record class unknown`), `periodMonths ≤ 0` (`Retention · period
invalid`), any positive period below the 72-month statutory floor (`Retention ·
below statutory floor`), malformed dates (`Retention · effective from invalid`),
malformed bodies (`Retention · unreadable`) and shortening an answered period
without a note (`Retention · reason required`). Once all six classes have a
positive period the register reports `importBlocked: false`, `blockCode: null`
and `classesUnconfigured: 0`. `RetentionStore.RequireImportAllowed()` throws
`409 Retention · not configured` while blocked; W6-04 wires it into backup
import and `RetentionStore.CheckPurge()` into `POST …/retention/purge` (both
refuse while blank; see the W6-04 section above).

### Product lines and products (W1-02)

**Line grammar (`ProductLineStore`).** The line is the grammar: `code` (one of
`sachet`, `bottled`, `dispenser19l`), `atomicUnit` (required, max 32),
`unitsPerSellable > 0`, `unitVolumeMl > 0` with no 32-bit overflow, and
`returnable`. `sellableVolumeMl = unitsPerSellable × unitVolumeMl` is derived,
never stored as a separate fact. `capacityUnit` is derived from the line code:
`sachet → bags/hour`, `bottled → bottles/hour`, `dispenser19l → fills/hour`.
The list returns each configured line with `label`, `taxRateCode` resolved from
a product on the line (or null), and `state` (`in use` when a product exists,
otherwise `not configured`), plus `total` and `inUse` counts. The code is
immutable; a grammar change is refused `422 Product line · in use` when any
existing product's `volume_ml` would no longer equal the new sellable volume,
while a rebalanced grammar preserving that volume is accepted. Refusals:
`Product line · unreadable` (400), `Product line · code required`,
`Product line · code invalid`, `Product line · atomic unit required`,
`Product line · atomic unit too long`, `Product line · units invalid`,
`Product line · unit volume invalid`, `Product line · volume overflow`,
`Product line · in use` (422), `Product line · code exists` (409),
`Product line · not found` (404).

**Products (`ProductStore`).** A product has an immutable `sku` (required, max
64), immutable `lineCode`, mutable `name` (required, max 200), `volumeMl`,
`ShelfLifeDays > 0` and optional `taxRateCode` (max 64). `volumeMl` must equal
the owning line's current sellable volume on create and update. Refusals:
`Product · unreadable` (400), `Product · product line required`,
`Product · SKU required`, `Product · SKU too long`, `Product · name required`,
`Product · name too long`, `Product · volume mismatch`, `Product · shelf life
invalid`, `Product · tax rate too long`, `Product · tax rate not found` (422),
`Product · line not found` (404), `Product · SKU exists` (409), `Product · not
found` (404). The product response exposes `sku`, `lineCode`, `lineLabel`,
`name`, `volumeMl`, `shelfLifeDays`, `taxRateCode`. A non-null `taxRateCode`
must exist in the W1-03 tax-rate catalogue (`configuration_tax_rates.code`).
Reads require `Configuration.ProductLines.Read` or
`Configuration.Products.Read`; writes require the matching `.Write` permission
and `X-CSRF-Token`. W1-02 reuses the migration `0006 configuration` tables;
W1-03 adds migration `0007 pricing_tax_credit`; W1-04 adds migration `0008
dispatch_masters`; W2-01 adds migration `0009 production_runs`; W2-02 adds
migration `0010 production_costing`; W2-03 adds migration `0011 qa_release`;
W2-04 adds migration `0012 batch_traceability`, taking the tenant schema to 12
applied · 47 tables; W2-05 adds migration `0013 recall_credits`, taking it to
13 applied · 48 tables; W2-06 adds migration `0014 material_ledger`, taking it
to 14 applied · 54 tables; W2-07 adds migration `0015 stock_count_transfer`,
taking it to 15 applied · 57 tables; W3-01 adds migration `0016 load_out`,
taking it to **16 applied · 61 tables**.

### Price lists, tax rates and credit terms (W1-03)

**Price lists (`PriceListStore`).** `configuration_price_items` is the
effective-dated price record keyed `(sku, customer_tier, scope, effective_from)`
with `effective_to`, `price_minor`, `currency`, `created_at`; migration 0007
adds `configuration_price_actors` for the `created_by` actor of each row.
`customer_tier` is one of `retail`, `distributor`, `institution`. `scope` is
required (max 100), `priceMinor` is required and non-negative, `currency` is
three ASCII letters, dates are `yyyy-MM-dd` and `effectiveTo ≥ effectiveFrom`.
Overlap is refused for the same `sku` + tier + scope when inclusive windows
intersect (`422 Price list · overlaps`); a future price whose start is after an
existing open-ended window's start may close that prior window on the day
before the new start and append its own row. `List(asOf)` returns rows with
`unitLabel` derived from the line grammar (`Bag · 30 × 500 ml`), `usedBy`
(`load-out · sale · credit`) and date-derived `status` (`current`, `scheduled`,
`superseded`), plus counts. Onboarding seeds `retail`/`Opening` at today's
price and records the owner as actor. Refusals: `Price list · unreadable` (400),
`Price list · unit required`, `unit not found` (404), `tier invalid`,
`scope required`, `scope too long`, `price required`, `price invalid`,
`currency invalid`, `effective from invalid`, `effective to invalid`,
`window invalid`, `date invalid`, `overlaps`, `not found` (404). Routes require
`Configuration.PriceLists.Read/Write` and CSRF on POST.

**Tax rates (`TaxRateStore`).** `configuration_tax_rates` holds one effective
rate per row (`code`, `name`, `line_code`, `base`, effective window,
`created_by`, `created_at`); `configuration_tax_rate_parts` holds ordered parts
keyed `(rate_id, seq)` with `name`, `percent` (decimal stored as invariant
text), `amount_type` (`percent`/`fixed_per_unit`), `direction`
(`output`/`input`), `inclusive`, `posting_key`, `base`,
`fixed_amount_minor`/`fixed_amount_currency`. A rate needs at least one part;
sequence numbers are positive and distinct; percent is 0–100; fixed parts carry
a non-negative minor amount + currency and zero percent, percent parts carry no
fixed amount. Each part carries its own base (`line_net`/`ex_factory`), so the
frame's `net` and `ex-factory` parts can live on one rate. Overlapping windows
on the same product line are refused `422 Tax rate · overlaps`; `POST
…/tax-rates/:id/close` ends a window so a replacement can start after it. The
response returns `totalPercent` as the sum of percent parts (a check, never a
blended applied rate) and `state` derived by date (`in force`, `Draft`,
`Superseded`). `TaxRateStore.ComputeTaxMinor` applies each part to the supplied
net base, rounds each percent part individually (half-up) and sums the parts;
fixed parts are multiplied by quantity. Refusals: `Tax rate · unreadable` (400), `code
required`, `code too long`, `name required`, `name too long`, `product line
required`, `product line not found` (404), `base invalid`, `effective from
invalid`, `effective to invalid`, `window invalid`, `date invalid`, `parts
required`, `part required`, `part sequence invalid`, `part sequence duplicate`,
`part name required`, `part name too long`, `percent invalid`, `amount type
invalid`, `direction invalid`, `posting key required`, `posting key too long`,
`part base invalid`, `fixed amount required`, `fixed amount invalid`, `fixed
amount currency invalid`, `fixed conflict`, `percent conflict`, `overlaps`,
`not found` (404). Routes require `Configuration.TaxRates.Read/Write` and CSRF
on mutations.

**Credit terms (`CreditTermsStore`).** `configuration_credit_terms` is
append-only (`id`, `customer`, `limit_minor`, `currency`, `days`, `approved_by`,
`effective_from`, `note`, `created_by`, `created_at`). `POST …/credit-terms`
creates a row from `{ customer, limitMinor, currency, days, effectiveFrom, note
}` with the signed-in user's name as approver/recorder. A row dated after the
latest existing row is a change with no note required; a row dated on or before
the latest existing row is a correction and a blank note is refused `422 Credit
terms · reason required`. `GET …/credit-terms?customer=` returns that customer's
history newest first by `effectiveFrom` then `id`; `?as_of=` returns the latest
row per customer with `effectiveFrom ≤ as_of`. Refusals: `Credit terms ·
unreadable` (400), `customer required`, `customer too long`, `limit required`,
`limit invalid`, `currency invalid`, `days invalid`, `effective from invalid`,
`date invalid`, `note too long`, `approver required`, `approver too long`,
`reason required` (422). Routes require `Configuration.CreditTerms.Read/Write`
and CSRF on POST. W1-03 stores the customer's name as the record key; the
customer/route master (W1-04) and debtors balance (W4) are not duplicated here.

**No hardcoded rates or prices.** Migration 0006/0007 stores every price and
tax part as tenant data; `PricingTaxCreditTests.No_Hardcoded_Prices_Or_Tax_Rates`
proves a custom 987-minor price and a custom 12.5% + 6.25% + 1.25% rate compute
from the rows and scans `src/Chiga.Core/*.cs` for compiled price/tax literals.

### Customers, vehicles, riders and routes (W1-04)

**Migration and tables.** Migration `0008 dispatch_masters` adds eight tables:
`dispatch_customers`, `dispatch_vehicles`, `dispatch_riders`,
`dispatch_routes`, `dispatch_route_versions`, `dispatch_route_stops`,
`dispatch_trip_snapshots`, `dispatch_trip_snapshot_stops`, plus
`idx_route_stops_customer` and `idx_trip_snapshots_rider`. The tenant schema is
**8 applied · 0 pending · 31 tables**. All reads require
`Dispatch.LoadOut.Read`; writes use the resource permission below plus
`X-CSRF-Token`. Anonymous reads return `401 Session · signed out`; a missing or
wrong CSRF header returns `403 Access · not permitted`; malformed bodies return
`400 <Resource> · unreadable`.

**Customers (`CustomerStore`).** A customer has a unique `code` (trimmed, max
24, case-insensitive lookup), `name` (required, max 160), `area` (required, max
120), optional `phone` (max 32), `type` in `Retailer`/`Distributor`/`Institution`,
`tier` in `Retail`/`Distributor`/`Institution` (case-insensitive input stored
canonically), required non-negative `creditLimitMinor` and required
non-negative `creditDays`. `List` returns `items`, `total` and `limitsMinor`
(the sum of limits); `routeName` is derived from the first route whose stops
contain the customer and is `null` before any route uses it. Writes require
`Dispatch.Customers.Write`. Refusals: `Customer · code required`, `code too
long`, `name required`, `name too long`, `area required`, `area too long`,
`phone too long`, `type invalid`, `tier invalid`, `credit limit required`,
`credit limit invalid`, `credit days required`, `credit days invalid` (422),
`code exists` (409), `not found` (404).

**Vehicles (`VehicleStore`).** A vehicle has a unique `plate` (trimmed, max 32,
case-insensitive lookup), `type` (required, max 40) and positive
`capacityBags`. `List` returns `items`, `total` and `active`. Writes require
`Dispatch.Vehicles.Write`. Refusals: `Vehicle · plate required`, `plate too
long`, `type required`, `type too long`, `capacity invalid` (422), `plate
exists` (409), `not found` (404).

**Riders (`RiderStore`).** A rider is a person, not a login: `code` (trimmed,
upper-cased, max 24, unique), `name` (required, max 160), optional `phone` (max
32), optional `accountLogin` (max 256). An account must exist in
`access_users.login` (case-insensitive), one account carries one rider, and a
retired rider cannot link an account. `GET /riders` returns `items`, `total`,
`trips`, `openVarianceMinor`, `active`; `trips` counts
`dispatch_trip_snapshots.rider_code`, and `openVarianceMinor` is `0` until
settlement (W3/W4) rather than a fabricated balance. `POST /riders` hires;
`PUT /riders/:code` corrects name/phone; `PUT /riders/:code/account` links or
clears the account; `POST /riders/:code/active` retires with a required reason
(max 240, clears `accountLogin`) or reactivates (clears `inactiveReason`).
Writes require `Dispatch.Riders.Write`. Refusals: `Rider · code required`,
`code too long`, `code exists` (409), `name required`, `name too long`, `phone
too long`, `account too long`, `account not found` (404), `account taken`
(409), `inactive`, `reason required`, `reason too long`, `already active`,
`already inactive` (422), `not found` (404).

**Routes and ordered stops (`RouteStore`).** A route has a unique `name`
(trimmed, max 120, case-insensitive lookup), `weekday` (`monday`–`sunday`,
stored lower-case), `active`, and append-only versions. Each
`dispatch_route_versions` row carries `version`, `rider_code`,
`vehicle_plate`, `effective_from`, optional `effective_to`, `created_by`,
`created_at`; each `dispatch_route_stops` row carries ordered `seq`,
`customer_code` and non-negative `default_bags`. `POST /routes` validates the
whole first version before writing: active rider, active vehicle, dates
`yyyy-MM-dd` with `effectiveTo ≥ effectiveFrom`, at least one stop, existing
active customers, no duplicate customer in one version. `POST
/routes/:name/versions` appends the next version: a start on or before the
latest version's start is `422 Route · version window invalid`; a start inside
a closed prior window is `422 Route · version overlaps`; if the prior version
is open-ended its `effective_to` is closed to the day before the new start.
`RouteListResponse` returns `items`, `total`, `stops`, `vehicles` (distinct
latest-version vehicle plates) and `plannedBags` (sum of latest-version
`defaultBags`); each `RouteVersionResponse` returns newest first with joined
`riderName`/`vehicleType` and ordered stop `sequence`, `customerCode`,
`customerName`, `defaultBags`. Writes require `Dispatch.Routes.Write`. Refusals:
`Route · name required`, `name too long`, `weekday required`, `weekday
invalid`, `rider required`, `rider not found` (404), `rider inactive`,
`vehicle required`, `vehicle not found` (404), `vehicle inactive`, `effective
from invalid`, `effective to invalid`, `window invalid`, `stops required`,
`stop required`, `stop customer required`, `customer not found` (404),
`customer inactive`, `stop bags invalid`, `stop duplicate`, `version window
invalid`, `version overlaps`, `name exists` (409), `not found` (404).

**Trip snapshots (`TripSnapshotStore`, Core only in W1-04).** A trip snapshot
is the immutable copy a load-out (W3) will make from a route version. `Capture`
validates trip number (required, max 64), business date, route and optional
version, refuses a duplicate trip `409 Trip snapshot · exists` and missing
route/version `404 Trip snapshot · route not found` / `route version not
found`, and copies rider code/name, vehicle plate/type/capacity and ordered
customer code/name/default bags into `dispatch_trip_snapshots` and
`dispatch_trip_snapshot_stops`. Later rider renames or route versions cannot
change an existing snapshot. There is no HTTP endpoint for snapshots in W1-04;
`DispatchMastersTests` proves the immutability contract and `RiderStore` counts
trips from the snapshot table.

**Deferred to the owning slices.** `42 Customers` `On credit`, `Headroom` and
`Oldest due` and the debtors list are W4 receivables; `64 Riders` `Open
variance` is settlement (W3/W4) and `Trips` becomes non-zero at W3 load-out;
`48 Routes` `Open the load sheet · ASH-01` is W3; interactive configuration
screens and forms remain deferred to the configuration UI slice.

### Production runs, film issue and cost per good bag (W2-01)

**Migration and tables.** Migration `0009 production_runs` adds
`production_runs` (run header, batch, product/shelf-life snapshot, expiry,
produced/rejected counts, status, submitted time, timestamps),
`production_run_transitions` (append-only move history),
`production_material_issues` (issue document header) and
`production_material_issue_lines` (ordered material/lot/unit quantities, WIP
and value), plus the date, transition and issue indexes. W2-01 took the tenant
schema to 9 applied · 35 tables; W2-02 migration 0010 adds costing for 10/39;
W2-03 migration 0011 adds QA release for 11/43; W2-04 migration 0012 adds
batch traceability and recalls for 12 applied · 47 tables; W2-05 migration
0013 adds recall credits for 13 applied · 48 tables; W2-06 migration 0014 adds
the material ledger for 14 applied · 54 tables; W2-07 migration 0015 adds
stock counts and transfers for 15 applied · 57 tables; W3-01 migration 0016
adds load-out documents for **16 applied · 0 pending · 61 tables**.
Reads require `Production.Runs.Read`;
recording/issuing/stage moves require `Production.Runs.Write`, submit requires
`Production.Runs.Submit`, and every mutation requires `X-CSRF-Token`. Anonymous
requests return `401 Session · signed out`; a missing or wrong CSRF header
returns `403 Access · not permitted`; malformed bodies return `400 Run ·
unreadable` or `400 Material issue · unreadable`.

**Runs (`ProductionStore`).** `POST /production/runs` validates run number
(required, max 32, unique), batch code (required, max 32, unique), business
date (`yyyy-MM-dd`), machine (max 64), shift (max 32), operator (max 160),
product SKU (must exist in `configuration_products`; snapshots product name and
shelf life), water source (max 64), optional positive `waterDrawnLitres`, and
`bagsProduced ≥ 0`, `bagsRejected ≥ 0`, `bagsRejected ≤ bagsProduced`.
`goodBags = produced − rejected` is derived, never stored, and
`expiryDate = businessDate + shelfLifeDays`. A new run starts `planned` and
appends its initial transition row. Refusals: `Run · run number required`,
`run number too long`, `run number exists` (409), `batch required`, `batch too
long`, `batch exists` (409), `date required`, `date invalid`, `machine
required`, `machine too long`, `shift required`, `shift too long`, `operator
required`, `operator too long`, `product required`, `product too long`,
`product not found` (404), `water source required`, `water source too long`,
`water drawn invalid`, `produced required`, `produced invalid`, `rejected
invalid`, `rejected exceeds produced`, `shelf life invalid`, `not found`
(404).

**Six-state lifecycle.** The run path is `planned → treated → filled → sealed
→ packed → qa_hold`; each move is its own post route and only the immediate
next stage is accepted (`422 Run · stage transition invalid` otherwise). Every
accepted move appends a `production_run_transitions` row and updates the
header status; `qa_hold` sets `submittedAt` and locks further material issues
(`422 Run · submitted`). The response exposes ordered `transitions` with
`sequence`, `fromStatus`, `toStatus`, `movedBy`, `movedAt`. There is no back
move, edit or delete path.

**Material issues (`RecordMaterialIssue`).** An issue is posted against a run
before `qa_hold`, with unique `docNo` (max 32), distinct `fromLocation` and
`toLocation` (max 64), `businessDate`, `issuedBy` (defaults to the signed-in
actor, max 160) and at least one line. Each line carries `material`, `lot`,
`unit`, positive `issuedQuantity`, non-negative `consumedQuantity` and
`returnedQuantity`, and `unitCostMinor` (non-negative; lot cost comes from the
stock ledger in W2-06 and is supplied on the line now). `wipQuantity = issued −
consumed − returned` is derived and enforced non-negative (`Material issue ·
issue identity invalid`); `valueMinor = round(consumed × unitCostMinor)`
half-up once, and the issue totals sum its lines. Refusals: `Material issue ·
unreadable`, `document required`, `document too long`, `document exists`
(409), `from required`, `from too long`, `to required`, `to too long`,
`locations invalid`, `date required`, `date invalid`, `issued by too long`,
`lines required`, `line required`, `material required`, `material too long`,
`lot required`, `lot too long`, `unit required`, `unit too long`, `issued
invalid`, `quantity invalid`, `issue identity invalid`, `unit cost required`,
`unit cost invalid`, `value invalid` (422).

**Film grams per bag and norm.** `filmConsumedKg` sums the consumed quantity of
issue lines whose `material` is `film` (case-insensitive). When film has been
issued and at least one bag was produced, `filmGramsPerBag = filmConsumedKg ×
1000 / bagsProduced` rounded to 3 places; otherwise it is null. The norm and
tolerance are read as of the run's business date from the effective-dated shop
settings `production.film.grams_per_bag` and
`production.film.tolerance.percent` (never compiled). `filmDeviationPercent =
(gramsPerBag − norm) × 100 / norm` rounded to 1 place; `filmFlagged` is true
when the absolute deviation exceeds the tolerance (exactly at tolerance is
inside), and false when no norm or no measurement exists. `GET
/production/film-norm?as_of=` returns `{ gramsPerBag, tolerancePercent }` or
`404 Run · film norm not configured`; an unparseable or negative setting is
`422 Run · film norm invalid`.

**Cost per good bag.** `totalCostMinor` is recomputed on read as the sum of
explicit cost line amounts plus the values of material issue lines not yet
represented by a cost line (the W2-01 issue basis remains valid before
`cost-from-issues`). `costPerGoodBagMinor` is computed on read as
`totalCostMinor / goodBags` (integer minor units) and is `null` when
`goodBags == 0` or there is no issue line and no cost line; the denominator
`goodBags` and `totalCostMinor` always travel with it so an uncosted run cannot
print a free bag. `currency` comes from the tenant's money accounts (or
fixture/price fallback).

**Deferred to the owning slices.** QA release/hold, sample results and the
released state are W2-03; live stock lot custody (on hand/after, lots count) is
W2-06/W2-07. `GET /production/runs` keeps the W0-05 fixture shape as a fallback
only when no live run exists and the fixture day is loaded; once live runs
exist it returns the W2-01 list.

### Run cost lines, rate cards and reject reasons (W2-02)

**Migration and tables.** Migration `0010 production_costing` adds
`configuration_rate_cards` (code + effective window, unit, rate minor,
currency, actor), `production_run_cost_lines` (ordered kind, quantity, unit,
rate, amount, currency, rate-card snapshot, issue link, lot, source, actor),
`production_reject_reasons` (four fixed codes, label, counts-as-loss, actor)
and `production_run_rejects` (ordered per-run code/label snapshot, bags, note,
actor), plus `idx_rate_cards_code`, `idx_run_cost_lines_run` and
`idx_run_rejects_run`. W2-02 took the schema to 10 applied · 39 tables; W2-03
migration 0011 adds QA release for 11/43; W2-04 migration 0012 adds batch
traceability and recalls for 12 applied · 47 tables; W2-05 migration 0013
adds recall credits for 13 applied · 48 tables; W2-06 migration 0014 adds the
material ledger for 14 applied · 54 tables; W2-07 migration 0015 adds stock
counts and transfers for 15 applied · 57 tables; W3-01 migration 0016 adds
load-out documents for **16 applied · 0 pending · 61 tables**.

**Rate cards (`RateCardStore`).** `POST /configuration/rate-cards` requires
`Configuration.RateCards.Write` + CSRF; `GET` requires
`Configuration.RateCards.Read`. A card has `code` (required, max 64,
normalised uppercase), `unit` (required, max 32), non-negative `rateMinor`,
three-letter uppercase `currency`, `effectiveFrom` and optional `effectiveTo`
(`effectiveTo ≥ effectiveFrom`). Windows per code are inclusive on both ends
and may not overlap any existing row for that code (`422 Rate card ·
overlaps`). `GET ?as_of=` returns one in-force card per code; without `as_of`
it returns the full history ordered by code and effective date. Refusals:
`Rate card · unreadable` (400), `code required/too long`, `unit
required/too long`, `rate required/invalid`, `currency invalid`, `effective
from invalid`, `effective to invalid`, `window invalid`, `date invalid`, and
`overlaps` (422). Rate-card configuration has no dedicated design frame in
W2-02 and is contract-only; the W0-03 default grants leave rate-card write
with the owner.

**Typed cost lines (`ProductionStore.AddCostLine`).** `POST
/production/runs/:runNo/cost-lines` requires `Production.Runs.Write` + CSRF and
refuses a missing run (`404 Run · not found`) or submitted run (`422 Run ·
submitted`). Kinds are canonical: stocked `film`, `salt`, `chlorine`,
`cartridge` (refused here with `422 Run cost · issue required`); rate-card
`electricity`, `diesel`, `labour`, `raw_water`, `transport`, `spares`; allocation
`periodic_fee`, `other`. A rate-card line requires `rateCardCode` in force on
the run's business date and snapshots `rateCardCode` and `rateCardFrom`; the
card's `unit`, `rateMinor` and `currency` win, and a supplied mismatching value
is refused (`unit mismatch`, `rate mismatch`, `currency mismatch`). Allocation
lines require `unit`, `rateMinor ≥ 0` and a valid currency (defaulting to the
tenant currency) and refuse a rate-card code (`rate card invalid`). Quantity
must be positive; `amountMinor = round(quantity × rateMinor)` half-up once.
Refusals: `Run cost · unreadable` (400); `kind required/invalid`, `quantity
required/invalid`, `issue required`, `rate card required/not in force/invalid`,
`unit required/too long/mismatch`, `rate required/invalid/mismatch`, `currency
invalid/mismatch`, `amount invalid` (422). The response is `201
RunCostLineResponse` with `sequence`, `kind`, `label`, `quantity`, `unit`,
`rateMinor`, `amountMinor`, `currency`, `rateCardCode`, `rateCardFrom`,
`materialIssueDoc`, `materialIssueSequence`, `lot`, `source`, `createdBy` and
`createdAt`.

**Cost from issues (`CostFromIssues`).** `POST
/production/runs/:runNo/cost-lines/from-issues` requires `Production.Runs.Write`
+ CSRF and refuses unknown (`404 Run · not found`) or submitted (`422 Run ·
submitted`) runs. It reads consumed issue lines with positive consumed quantity,
skips lines already represented by a `(materialIssueDoc, materialIssueSequence)`
cost line, maps material to stocked kind (`film`, `salt`, `chlorine`,
`cartridge`; unknown material `422 Run cost · issue kind invalid`), and inserts
an `issue` cost line carrying quantity, unit, lot, issue unit cost and issue
value. Repeating the call writes no duplicate rows and returns the recomputed
`200 ProductionRunResponse`.

**Reject reasons (`ProductionStore`).** The vocabulary is the four fixed
codes `seal_leak`, `underfill`, `puncture`, `other`, lazy-seeded with labels
`Seal leak`, `Underfill`, `Puncture`, `Other` and `countsAsLoss = true`.
`GET /production/reject-reasons` requires `Production.Runs.Read` and returns
`{ items, total, countAsLoss }` in fixed order. `PUT
/production/reject-reasons/:code` requires `Production.Runs.Write` + CSRF and
updates `label` (required, max 200) and optional `countsAsLoss`; an unknown code
is `404 Reject reason · not found`, malformed body `400 Reject reason ·
unreadable`, label refusals `422 Reject reason · label required/too long`.
Run creation requires reject lines when `bagsRejected > 0` (`422 Run · reject
reason required`), refuses lines on a zero-reject run (`Run · rejects
disagree`), unknown codes (`Run · reject reason unknown`), invalid bags (`Run ·
reject bags invalid`), notes over 200 (`Run · reject note too long`) and line
sums that disagree with `bagsRejected` (`Run · rejects disagree`). Each line
snapshots the label at create time; a later rename changes future runs only.

**Costed run response.** `ProductionRunResponse` adds ordered `costLines` and
`rejects`. `totalCostMinor` sums cost-line amounts plus unpriced issue-line
values; CPGB uses that total over `goodBags`. Film grams per bag still uses
issue line material `film`, never a typed cost line. Append-only rules hold:
no edit/delete route exists for cost lines or rejects.

### QA release checklist, QC specs and hold (W2-03)

**Migration and tables.** Migration `0011 qa_release` adds
`production_qc_specs` (one per product: product SKU/name, code, name,
correction note/time, actor), `production_qc_spec_tests` (ordered code, name,
method, limit, block `gate`/`micro`, incubation hours, unique per spec),
`production_qa_decisions` (append-only run decision: result/status, sample
reference/taken time, spec code/name snapshot, reason code/label, note, expiry
date, decided at/by) and `production_qa_checks` (ordered snapshot of each test's
name, method, limit, block, outcome, reading and culture due time), plus
`idx_qc_spec_tests_code`, `idx_qa_decisions_run` and `idx_qa_checks_decision`.
W2-04 takes the schema to 12/47; W2-03 health evidence was **11 applied · 0
pending · 43 tables**. Reads use
`Production.Batches.Read` for specs/QA reasons/decisions (and
`Production.Runs.Read` for the run); writes use `Production.Releases.Manage` +
CSRF. Anonymous requests return `401 Session · signed out`; a missing or wrong
CSRF header returns `403 Access · not permitted`; production roles that do not
hold the QA grant are refused `403 Access · not permitted`; malformed bodies
return `400 QC spec · unreadable`, `400 QA release · unreadable`,
`400 QA hold · unreadable` or `400 QA reject · unreadable`.

**QC specs (`QcSpecStore`).** One spec per product; `POST /production/qc-specs`
requires `productSku` (existing `configuration_products`, `404 QC spec ·
product not found`), `code` (max 64), `name` (max 200) and at least one test;
a second spec for the same product is `409 QC spec · exists`. Each test carries
`code` (max 64, unique), `name` (max 200), `method` (max 200), `limit` (max
200) and `block` (`gate` or `micro`); `gate` tests must not carry
`incubationHours`, while `micro` tests require a positive integer. At least one
gate is required. Refusals: `QC spec · unreadable` (400), `product required`,
`product too long`, `code required`, `code too long`, `name required`, `name
too long`, `tests required`, `test required`, `test code required`, `test code
too long`, `test name required`, `test name too long`, `test method required`,
`test method too long`, `test limit required`, `test limit too long`, `test
block invalid`, `test duplicate`, `test incubation required`, `test incubation
not allowed`, `gate required`, `correction note required`, `correction note too
long` (422), `product not found` (404), `exists` (409). `POST
/production/qc-specs/:id/corrections` validates `note` (max 500) and the full
replacement `tests[]` before deleting/inserting, keeps product/code/name
immutable, records `correctionNote`/`correctedAt`, and leaves an earlier
signed decision's check words untouched. `GET /production/qc-specs[?product=]`
returns `{ items, total }`; `GET /production/qc-specs/:id` returns one spec or
`404 QC spec · not found`.

**QA reasons and decisions (`ProductionStore`).** The hold/reject vocabulary is
the five fixed codes `seal_leak`, `underfill`, `turbidity`, `coliform`, `weight`;
`GET /production/qa-reasons` returns `{ items, total }` in that order with
labels `Seal leak`, `Underfill`, `Turbidity`, `Coliform`, `Weight below spec`
(the first two read the shop's W2-02 reject labels). QA transitions are
append-only decisions over an existing run; `production_runs.status` becomes
`released`, `held` or `rejected`, and a transition row is appended with the
decision actor/time. `ProductionRunResponse` carries the latest `qaDecision` or
null until QA signs; `GET /production/runs/:runNo/release` returns the latest
decision (`404 QA decision · not found` when none). Release is lawful only from
`qa_hold` or `held`; hold only from `qa_hold` or `released`; reject only from
`qa_hold` or `held`; another status is `422 QA release · status invalid`,
`QA hold · status invalid` or `QA reject · status invalid`.

A decision body carries `sampleRef` (required, max 64), `sampleTakenAt` (required
ISO-8601 timestamp, not in the future: `QA decision · sample taken required`,
`sample taken invalid`, `sample taken in future`), `qcSpecCode` (required, max
32, must equal the product's spec code: `QA decision · spec required`, `spec too
long`, `spec missing`, `spec mismatch`), optional `note` (max 500) and optional
`checks[]` (`code`, `block`, `outcome` `pass`/`fail`/`pending`, `result`). A
decision must name an actor (`QA decision · actor required`/`actor too long`).
For release, an actor matching the run's `operator` is refused `422 QA release ·
self released`; the run must have positive good bags and a cost basis
(`422 QA release · cost required`); the snapshotted product shelf life must be
positive (`422 QA release · expiry invalid`); and `expiryDate = release date +
shelf life days` is stamped on the run and the decision (`release date` is the
store clock's UTC date). Hold/reject keep the run's existing expiry. Release
requires every gate test present, `outcome: pass` and a non-empty `result`
(`QA decision · gate missing`, `gate failed`, `check result required`) and every
culture test present with outcome not `fail` (`micro missing`, `micro failed`);
culture checks receive `dueAt = sampleTakenAt + incubationHours` and do not
require a reading yet. Hold/reject accept optional checks and validate unknown
codes, block mismatches and duplicates (`QA decision · check code required`,
`check unknown`, `check invalid`, `check block mismatch`, `check duplicate`).
Hold and reject require a known reason (`QA hold · reason required`/`reason
invalid`, `QA reject · reason required`/`reason invalid`) and snapshot its
label. Hold/answers return `201 QaDecisionResponse` with `id`, `runNo`,
`result`, `status`, `sampleRef`, `sampleTakenAt`, `qcSpecCode`, `qcSpecName`,
`reasonCode`, `reasonLabel`, `note`, `expiryDate`, `microDueAt`, `microPending`,
`decidedAt`, `decidedBy` and ordered `checks[]` (`sequence`, `code`, `name`,
`method`, `limit`, `block`, `outcome`, `result`, `dueAt`). A refused decision
writes no decision, no transition and no status/expiry change.

**Deferred to the owning slices.** Recording culture readings and micro-failure
recall are W2-04/W2-05; stock custody and transfer of released bags are
W2-06/W2-07; the interactive QC spec and release checklist screens are the UI
slice. W2-03 did not invent a batch table or a second stock ledger; W2-04 adds
the batch snapshot and its custody trace below.

### Batch traceability, recall open and notices (W2-04)

**Migration and tables.** Migration `0012 batch_traceability` adds
`production_batches` (one snapshot per QA-released run: batch code, run,
product, good bags, cost per good bag, currency, expiry, shelf life, release
actor/time, film lot), `production_batch_allocations` (append-only lineage:
kind `delivered`/`unsold_return`/`on_vehicle`/`wasted`, bags, trip/stop,
customer snapshot, vehicle/rider, documents, value, occurred date, actor),
`production_recalls` (recall number, batch/run, reason, status, good bags,
partition snapshot, batch cost/currency, raised on/at/by, close fields) and
`production_recall_notices` (recall number, delivered stop id, outcome
`told`/`unreachable`/`returned`/`written_off`, settled bags, note, actor/time), plus date/stop indexes. The migration backfills batches for runs that
already have a `released` QA decision. Schema at W2-04 was 12 applied · 47
tables; W2-05 adds `0013 recall_credits`, W2-06 adds `0014 material_ledger`,
W2-07 adds `0015 stock_count_transfer` and W3-01 adds `0016 load_out`, so the
schema at W3-01 was **16 applied · 0 pending · 61 tables** (fixture-loaded
Ashaiman SQLite 648 KB; fresh stock/load-out smokes 656 KB).
Reads use `Production.Batches.Read`; allocation writes use
`Production.Runs.Write` + CSRF; recall and notice writes use
`Production.Releases.Manage` + CSRF. Anonymous requests are `401 Session ·
signed out`; a missing/wrong CSRF is `403 Access · not permitted`; production
roles without the QA grant are refused on recall/notice writes and QA/owner
without the run grant on allocations.

**Batch snapshot and trace (`BatchStore`).** `ReleaseRun` creates or refreshes
the batch row from the released run: good bags, CPGB, currency, stamped expiry,
shelf life, release actor/time and the first film lot from the run's material
issues. `GET /production/batches` lists batches by expiry then code (FEFO) with
filters `run`, `product`, `expiring`; `GET /production/batches/:batchCode`
returns the trace. Allocation lineage rows are append-only; `delivered` and
`unsold_return` require a trip, positive stop, existing customer code (name
snapshotted from `dispatch_customers`), and unique stop/kind; `on_vehicle` and
`wasted` need only bags (optional trip/vehicle/rider). A refused allocation
writes nothing: `Batch allocation · unreadable` (400), `kind required`,
`kind invalid`, `bags required`, `bags invalid`, `trip required`, `trip too
long`, `stop required`, `stop invalid`, `customer required`, `customer too
long`, `customer not found`, `vehicle too long`, `rider too long`, `documents
too long`, `value invalid`, `date invalid`, `exceeds good bags`, `actor
required`, `actor too long`, `batch not released`, `recalled` (422), `stop
exists` (409), `Batch · not found` (404). Explicit allocations may not exceed
the batch's good bags.

The trace's disposition partition is computed from the lineage:
`delivered + unsoldReturns + onVehicle + undispatched + wasted = goodBags`,
where `undispatched` is the unallocated remainder; depot custody is
`goodBags − delivered − onVehicle − wasted` (unsold returns + undispatched)
and quarantine is 0 until the stock ledger (W2-06/W2-07). The trace returns
`disposition`, stop `rows` grouped by trip/stop (customer, trip, vehicle, rider,
delivered, returned unsold, documents, value), totals (`stops`, `trips`,
`vehicles`, `documents`, `servedStops`, `skippedStops`, `deliveredBags`,
`returnedBags`, `valueMinor`), the recall document when one exists, and checks
in the frame's words: `Check · 459 + 30 + 0 + 0 + 0 = 489`, `Check · 4 served +
1 skipped = 5 stops`, `Check · 4 documents = 4 served stops` and, when
recalled, `Check · 401 + 58 + 0 = 459 delivered`. Stop-level documents and
values are lineage fields supplied here; sale-document posting is W3-05.
Batch state is derived from the run status and recall, never a second ledger.

**Recall raise (`RaiseRecall`).** QA raises one recall per released batch:
`POST /production/batches/:batchCode/recalls { reason }`; reason required/max
200, actor required/max 256, recall number `RC-0001`-style sequential. The
recall snapshots the disposition partition at raise (`goodBags`, `delivered`,
`depot`, `onVehicle`, `quarantined`, `wasted`), the batch CPGB/currency and
the actor/time. `RecallResponse` carries `recallNo`, `batchCode`,
`batchExpiryDate`, `reason`, `status` (`open`), `goodBags`, `raisedOn`,
`raisedAt`, `raisedBy`, `closedAt`/`closedBy` (null while open; stamped by the W2-05 close), `costPerGoodBagMinor`,
`currency`, `valueMinor`, partition fields, notice summary fields
(`toldStops`, `unreachableStops`, `pendingStops`, `customerReturns`,
`writtenOff`, `withCustomers`), `custody[]` and `checks[]`. Custody rows are
`Delivered to customers` (`notify the stop`, `no`), `In the depot`
(`quarantine`, `yes · zero delta` when positive), `On a vehicle` (`—`, `no`),
`Already quarantined` (`—`, `no`), plus `Wasted` only when non-zero; values
are `bags × batch CPGB`. Checks are `Check · 459 + 30 = 489 good bags` (zero
lanes omitted) and `Check · 489 bags × 5.60 = 2,738.40`; the value identity is
`goodBags × CPGB = valueMinor = sum(custody values)`. Refusals: `Recall ·
unreadable` (400), `reason required`, `reason too long`, `actor required`,
`actor too long`, `batch not released` (422), `already raised` (409), `Batch ·
not found`/`Recall · not found` (404). Raise leaves allocations frozen; later
allocation attempts are `422 Batch allocation · recalled`.

**Notice register and outcomes (`GetNotices`/`RecordNotice`).** The register
is built from the batch's `delivered` allocations (one row per stop, ordered by
trip/stop; skipped stops with no delivery are not in the notice register).
Each row carries `stopId`, trip/stop, customer code/name, phone from the
customer master, delivered bags, `state` (`not yet`, `no phone`, `told`,
`unreachable`, or `returned` when bags came back without a recorded
conversation), `action` (`record the call`/`record the visit`/`—`), recovery
counts, latest note/actor/time. `GET` returns `stops`, `bags`, `told`,
`unreachable`, `pending`, `returnedBags`, `writtenOffBags`, `asOfDate`, rows
and checks: `Check · 17 told + 2 pending = 19 stops` (or with `+ n unreachable`
when present) and `Check · 414 told bags + 45 pending bags = 459 delivered`.
`POST .../notices` records one outcome: `told`/`unreachable` cover **every stop
of that customer in the recall** and forbid bags (`bags not allowed`);
`returned`/`written_off` require positive bags that may not exceed the stop's
remaining delivered bags (`bags required`, `bags invalid`, `bags exceed`).
Refusals are `Recall notice · unreadable` (400), `outcome required`, `outcome
invalid`, `stop required`, `stop unknown`, `bags not allowed`, `bags required`,
`bags invalid`, `bags exceed`, `note too long`, `actor required`, `actor too
long`, `recall closed` (422), `Recall · not found` (404). A refused act writes
no notice row. Returned and written-off bags drive the recall strip
`customerReturns + writtenOff + withCustomers = delivered`; recovery closure
and credits are W2-05 (below).

**Deferred to the owning slices.** Culture readings and micro-failure recall
are W2-04/W2-05; dispatch/sale documents on the stop rows are W3-01/W3-02/
W3-05; stock custody/quarantine ledgers are W2-06/W2-07; interactive screens
are the UI slice. W2-04 adds no second money ledger: batch value and recall
values are the batch's own CPGB applied to bags, and documents/values on
lineage rows are trace metadata only.

### Recall close, customer credit and loss at cost (W2-05)

**Migration and tables.** Migration `0013 recall_credits` adds
`production_recall_credits` (recall number, delivered stop id, trip/stop,
customer snapshot, kind `credit_note`/`refund`, unique document number,
settled bags, gross/tax/refund/loss-at-cost minor, currency, business date,
poster/time) plus `idx_recall_credits_recall`, unique
`idx_recall_credits_stop_kind` and append-only triggers on credits and recall
notices. Schema at W2-05 was 13 applied · 0 pending · 48 tables; W2-06 adds
`0014 material_ledger`, W2-07 adds `0015 stock_count_transfer` and W3-01 adds
`0016 load_out`, so the schema at W3-01 was **16 applied · 0 pending · 61
tables** (fixture-loaded Ashaiman SQLite 648 KB; fresh stock/load-out smokes
656 KB). Close uses `Production.Releases.Manage` + CSRF (QA); credit uses
`Receivables.CreditNotes.Write` + CSRF (accountant). Anonymous is `401 Session
· signed out`; missing CSRF or wrong role is `403 Access · not permitted`.

**Recovery close (`CloseRecall`).** `POST /production/recalls/:recallNo/close`
requires an open recall (`409 Recall close · already closed` after closure),
a non-blank actor (`Recall close · actor required`), no pending stop
(`Recall close · notice pending`), and settled bags equal to delivered bags
(`Recall close · bags unaccounted`), where settled is
`returned + written_off` over the notice register. It stamps
`status = closed`, `closed_at` (store clock) and `closed_by` (signed-in actor)
once. The response reuses `RecallResponse`: `status` is `closed`;
`customerReturns`, `writtenOff` and `withCustomers` are the recovery partition
`401 + 58 + 0 = 459 delivered`; `custody[]` rows now read `notified` and
`quarantined` in their action text; `money` remains null until credited.
Closed recall notices are frozen by the append-only triggers and
`POST .../notices` refuses `422 Recall notice · recall closed`.

**Credit postings (`CreditRecall`).** `POST /production/recalls/:recallNo/credit`
requires a closed recall (`409 Recall credit · recall not closed`), no existing
credit rows (`409 Recall credit · already credited`) and at least one settled
stop (`422 Recall credit · nothing to credit`). Distinct settled stops are
taken in register order; each stop's delivered allocation must name a
document (else `Recall credit · document missing`), carry a positive recorded
value (else `Recall credit · value missing` / `value invalid`) and not exceed
its delivered bags. Gross is the allocation's recorded `valueMinor` (prorated
for a partial stop); a document containing `INV` posts a `credit_note`, other
documents post a `refund`; numbers are `CN-{recallNo}-{stopSeq:00}` and
`RF-{recallNo}-{stopSeq:00}` in register order. Tax inside gross is derived
from the product's effective-dated inclusive tax-rate parts on the recall's
`raisedOn` date (`gross − round(gross × 100 / (100 + inclusivePercent))`, zero
when no inclusive rate applies). Loss at cost is `settledBags × batch CPGB`
(nullable only if a stop's loss is null). Gross, tax, refund, loss and document
number are inserted once per stop per kind; the recall close fields are never
touched. The recall's `raisedOn`, not the posting time, is the credit's
`businessDate`.

**Money response and checks.** `RecallResponse.money` is null until credited;
otherwise `RecallMoneyResponse` carries `documents`, `settledBags` (deduplicated
by stop), `grossMinor`, `taxMinor`, `refundMinor`, `lossAtCostMinor`,
`currency`, `rows[]` (`stopId`, trip/stop, customer snapshot, kind, docNo,
settledBags, gross/tax/refund/loss, businessDate, postedAt, postedBy) and
`checks[]` computed from the rows: `Check · 1 credit note + 1 refund = 2
documents` → `2`; `Check · 1,120.00 credited + 1,450.40 refunded + 0.00
unrecovered = 2,570.40 settled value` → `2,570.40`; and `Check · 459 bags ×
5.60 = 2,570.40 loss at cost` → `2,570.40`. `credited` is the sum of credit-note
gross; `refunded` the sum of refund amounts; `unrecovered = gross − credited −
refunded`. The status stays `closed`; the UI derives the `Credited · 489 bags`
chip from `money != null`.

**Uncredited-recall day-close blocker.** `DayCloseResponse.blockers[]` adds
`DayCloseBlocker(code, label, detail)`. When a recall is `closed`, was raised
on the requested business date, has notice settled bags > 0 and has no
`production_recall_credits` row, day close includes
`recall_credit_missing` / `Recalled bags not credited` /
`"{recallNo} settled {bags} bag(s) with no credit: the revenue is still
recognised on water the factory withdrew."` (multiple recalls joined by ` · `).
Open recalls, recalls that settled nothing, and credited recalls do not block;
`unrecovered` does not add another blocker. The blocker clears when credit is
posted and the recall's business date remains the withdrawal date.

**Deferred to the owning slices.** Sale documents, invoices, receipts and
payment allocations as first-class rows are W3-05/W4; until then credit-note
vs refund is chosen from the allocation's documents lineage and `unrecovered`
is zero. Stock custody/quarantine and stock position are W2-06/W2-07;
interactive recall screens and transitions are the UI slice. No second ledger
is introduced: `production_recall_credits` is an append-only document record
attached to one recall.

### Material ledger, goods received and supplier bills (W2-06)

**Migration and tables.** Migration `0014 material_ledger` adds six tables:
`payables_suppliers` (supplier code key, name, type, active, actor/time),
`stock_goods_received` and `stock_goods_received_lines` (delivery header
snapshots supplier name and lines carry material code/description, lot,
quantity, unit, unit cost, value and currency),
`stock_movements` (append-only movement ledger: `item_kind`, material, lot,
unit, location, signed `delta_quantity`, `on_hand_before`/`on_hand_after`,
reason, `ref_type`/`ref_no`, business date, occurred time, unit cost, currency,
actor/time), and `payables_supplier_bills` / `payables_supplier_bill_lines`
(bill header, supplier snapshot, optional goods-received link, dates, basis,
service period, currency, net/tax/total, status, lines). Indexes cover goods
received dates/doc lines, stock movement dates/lots/references and supplier
bill supplier/lines; triggers `trg_stock_movements_no_update` and
`trg_stock_movements_no_delete` make stock movements append-only. After W2-06
the tenant schema was 14 applied · 54 tables (fixture-loaded Ashaiman SQLite
556 KB; fresh stock smoke 564 KB); W2-07 migration `0015 stock_count_transfer`
took it to 15 applied · 57 tables (fixture-loaded Ashaiman SQLite 592 KB),
and W3-01 migration `0016 load_out` takes it to **16 applied · 0 pending · 61
tables** (fixture-loaded Ashaiman SQLite 648 KB; fresh load-out smoke 656 KB).

**Routes and permission bridge.** Stock routes live under
`/api/v1/tenants/:tenant/stock` and payables routes under
`/api/v1/tenants/:tenant/payables`:

| Route | Permission | Notes |
| --- | --- | --- |
| `GET /stock/position[?date=]` | `Stock.Position.Read` | lanes, rows, totals, custody, checks |
| `GET /stock/materials[?date=]` | `Stock.Position.Read` | material day opening/received/issued/on hand and store-only movement rows |
| `GET /stock/goods-received[?date=]` | `Stock.GoodsReceived.Read` | delivery list with totals |
| `POST /stock/goods-received` | `Stock.GoodsReceived.Write` + CSRF | records delivery, lines and `purchase_in` store movements; `201 GoodsReceivedResponse` |
| `GET /stock/goods-received/:docNo` | `Stock.GoodsReceived.Read` | delivery document and checks |
| `GET /stock/material-issues[?run=]` | `Stock.MaterialIssues.Read` | issue list and totals |
| `GET /stock/material-issues/:docNo` | `Stock.MaterialIssues.Read` | issue document and issue identity check |
| `GET /payables/suppliers` | read bridge | supplier register |
| `POST /payables/suppliers` | write bridge + CSRF | records supplier (`201 SupplierResponse`) |
| `GET /payables/bills[?supplier=]` | read bridge | bill list |
| `POST /payables/bills` | write bridge + CSRF | records bill (`201 SupplierBillResponse`) |
| `GET /payables/bills/:docNo` | read bridge | bill plus per-lot received/issued/on-hand evidence and checks |

The permission bridge exists because the W0-03 default role bundles keep
`Payables.Bills.Write` and `Reporting.Payables.Read` unheld (the owner cannot
grant a permission it does not hold, and default bundle counts stay
53/12/3/12/3). Payables reads accept
`Reporting.Payables.Read` / `Receivables.Debtors.Read` /
`Stock.GoodsReceived.Read`; payables writes accept `Payables.Bills.Write` /
`Receivables.CreditNotes.Write` (accountant). Goods-received writes remain
strictly `Stock.GoodsReceived.Write` (supervisor). Anonymous requests are `401
Session · signed out`; wrong role, missing CSRF and malformed bodies are `403
Access · not permitted` and `400 Goods received · unreadable` / `Supplier ·
unreadable` / `Supplier bill · unreadable`; wrong methods are `405 Method ·
not available`.

**Suppliers and goods received (`StockStore`).** `CreateSupplier` requires
non-blank code (max 32, canonical uppercase, unique `409 Supplier · code
exists`), name (max 160) and type (max 64), returns `active: true`. A goods
receipt requires unique document (max 32), business date, known supplier code
when supplied (`422 Goods received · supplier not found`), delivery note
(max 120), optional bill reference (max 64), received-by actor (max 256),
location `depot` or `quarantine` (default `depot`, else `422 Goods received ·
location invalid`) and at least one line (`materialCode`, `description`, `lot`,
positive quantity, unit, non-negative unit cost, optional currency). Line value
is rounded half-up once and the header total sums lines. Each line posts a
`purchase_in` `stock_movements` row at the store location with running
`on_hand_before`/`on_hand_after`; line checks are `Check · qty unit × unit
cost`, an optional `Check · delivery value = {billRef}` (holds once the linked
bill exists with the same total), and a per-lot `Check · opening + received −
issued unit issued` → `on hand`.

**Material issue integration.** `ProductionStore.RecordMaterialIssue` still
owns the issue write but now asks the stock ledger for the latest receipt lot
cost and on-hand balance at `fromLocation`. When a receipt exists, the supplied
`unitCostMinor` is replaced by the lot's receipt cost and the requested issue
quantity is checked against available store stock (`422 Material issue ·
insufficient stock`, accumulating requests per material+lot inside one
document). Issues with no goods receipt retain the supplied cost so W2-01
fixtures stay valid. After inserting the issue, `StockStore.
PostMaterialIssueMovements` writes store outbound `-issued`, machine inbound
`+issued`, optional machine `-consumed` and `return_to_store` paired legs with
running balances; `GetMaterialDay` and `GetPosition` read only
`location IN ('depot','quarantine')` rows, so store quantity is never counted
twice. `MaterialIssueResponse.checks[]` carries `Check · issued = consumed +
returned + wip` with total kg and `Holds`.

**Material day and stock position.** `GetMaterialDay` computes opening from a
prior store balance plus a prior value and applies `stock_count` movements:
`opening_balance` counts as opening, positive `adjustment_count` as received and
negative `adjustment_count` as issued; received also includes `goods_received`,
issued includes store `material_issue` rows (`-delta`), and on hand = opening +
received − issued, with signed minor values and a check in the form `Check · 0.0
+ 32.0 − 31.0 = 1.0 kg`. Transfer legs (`transfer_out`/`transfer_in`) are both
store legs and net to zero, so the material day excludes them. `GetPosition`
returns four lanes: `raw` (store-location lot net quantity × latest lot unit
cost), `wip` (issue WIP × unit cost), `finished` (released batches less
delivered/on-vehicle/wasted allocations, plus physical custody movements, at
batch CPGB) and `returnables` (configured returnable line count); rows carry
item/lot, best-before, custody, quantity/unit, unit cost and value, with
totals, custody counts and a lane-sum check. Zero-quantity lots with history
remain visible (for example the empty salt shelf after opening count `SC-0001`),
while row basis and lot counts use positive lots only.

**Supplier bills and lot evidence.** `RecordBill` requires unique document
(max 40), supplier (`422 Supplier bill · supplier not found`), optional
linked goods receipt (`422 Supplier bill · goods received not found`) whose
supplier must match (`422 Supplier bill · supplier mismatch`), supplier
invoice, description, issued/due dates (`422 Supplier bill · due before
issue`), basis `actual`/`estimated`, optional service period (`422 Supplier
bill · period inverted`), currency, reference, note and at least one line
(item, cost kind, lot, positive quantity, unit, non-negative unit price and
tax, currency). Net = quantity × unit price rounded half-up once; value = net +
tax; totals sum lines; status `open`. `GetBillDocument` returns the bill, lots
and `Check · issued + on hand = received`; for each billed lot it computes
received = positive store deltas, issued = negative store deltas, on hand =
received − issued, and booleans `balances` (received = issued + on hand) and
`coveredByBill` (billed quantity = issued + on hand). The bill document is
evidence only in W2-06; payables/general-ledger postings are W4-03.

**Deferred to the owning slices / divergences recorded.** `18`'s owner-view
tie wording waits on W4-06; opening count `SC-0001` and the whole-day
`48.0 + 32.0 − 61.5` material-day check are supplied by W2-07 counts; 2100
payables/1310 ledger postings are W4-03; frame `75`'s money account transfer is
W4-01 (not W2-07); forms and links are the UI slice. Runtime
`MaterialDayResponse` exposes the raw bill reference on delivery rows rather
than a due-date label, and goods-received lots carry a lot-scoped balance check
rather than the frame's whole-day film check; both are recorded in parity, not
hidden. No second ledger is created: `stock_movements` is the single append-only
material ledger and supplier bills are document records until W4-03 posts
payables.

### Stock counts, variance and stock transfers (W2-07)

**Migration and tables.** Migration `0015 stock_count_transfer` adds three
tables: `stock_counts` (document number key, business date, `counted_by`,
location, derived scope, note, status, counted time, creator/time),
`stock_count_lines` (document, sequence, item kind/item, lot, unit,
`book_quantity`, `counted_quantity`, derived `variance`, unit cost, value,
currency) and `stock_transfers` (document number, business date, item kind/item,
lot, unit, from/to location, quantity, unit cost, currency, reason,
creator/time). Indexes cover count dates, count lines and transfer dates.
Append-only triggers on all three tables raise `stock counts are append-only`,
`stock count lines are append-only` and `stock transfers are append-only`.
After W2-07 the tenant schema was 15 applied · 57 tables (fixture-loaded
Ashaiman SQLite 592 KB; fresh stock-count smoke 600 KB); W3-01 migration
`0016 load_out` takes it to **16 applied · 0 pending · 61 tables**
(fixture-loaded Ashaiman SQLite 648 KB; fresh load-out smoke 656 KB).

**Routes and permission bridge.** `GET /stock/counts[?date=]`,
`GET /stock/counts/:docNo` and `GET /stock/transfers[?date=]` read with
`Stock.Position.Read`. `POST /stock/counts` accepts
`Stock.Counts.Write` / `Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write`
+ CSRF; `POST /stock/transfers` accepts `Stock.Transfers.Write` /
`Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write` + CSRF. The catalog
stays at 75 permissions and default bundles stay 53/12/3/12/3: supervisor gets
count and transfer writes through held goods-received/material-issue grants,
while owner/accountant can read positions/counts/transfers but cannot write.
Anonymous is `401 Session · signed out`; wrong role or missing CSRF is `403
Access · not permitted`; malformed bodies are `400 Stock count · unreadable` /
`Stock transfer · unreadable`.

**Counts and variance (`StockStore.RecordStockCount`).** A count request carries
unique document (max 32), business date, counted-by (max 256), location
`depot`/`quarantine`, optional note (max 500) and one or more lines with item
kind `material`/`finished`, item, lot/batch, counted quantity (non-negative),
unit, optional unit cost and currency. Material lines inherit the existing lot
cost; a first count at a location supplies cost for the opening
(`Stock count · lot cost required` if absent). Finished lines require a batch
(`Stock count · batch not found`) and use its CPGB. Duplicate item/lot lines
are refused (`Stock count · line duplicate`) as are missing/blank fields with
`Stock count · …` refusals. Book quantity is read from append-only store
movements for material (physical custody for finished batches plus finished
custody movements) before writing. A count with existing history and any
non-zero variance requires a note (`Stock count · reason required`); opening
counts are exempt. Zero variance writes no movement. An opening count writes
one `opening_balance` movement per supplied line; a variance count writes one
`adjustment_count` movement per non-zero line with `ref_type: stock_count`,
`ref_no: docNo`, before/after quantities, lot/batch cost and currency, never
rewriting an earlier count or movement. Response totals count lines, positive
bag lines, batches/lots and variance; checks are `Check · count value = stock
position` when booked value ties counted value, or `Check · counted {counted} ≠
position {position}` with the absolute difference when it does not, and
`Check · counted bags = depot finished goods` against booked depot finished
bags.

**Transfers and custody lanes (`StockStore.RecordTransfer`).** A transfer
carries business date, item kind, item, lot, from/to locations `depot` and
`quarantine` (must differ), positive quantity and reason (max 120). Material
transfers use the lot's existing cost and available store balance; finished
transfers require a batch and use its CPGB with `bags` as the unit. A source
balance below the requested quantity is refused `422 Stock transfer ·
insufficient stock` — stock can never go negative. The accepted transfer gets
the next `ST-0001` document number and writes exactly two append-only
`stock_movements` with the same occurred time, `ref_type: stock_transfer`,
`ref_no` and unit cost: `transfer_out` (`−quantity`) at the source and
`transfer_in` (`+quantity`) at the destination. The response reconstructs
from/to before/after and proves the batch/lot total is unchanged; a list reads
all transfer documents for a date. `GetPosition` derives physical finished
custody from released good bags less delivered/on-vehicle/wasted allocations,
then applies finished custody movements per location: depot and quarantine are
returned as separate lanes, row custody is `depot + quarantine`, and totals use
both; recall disposition (`quarantined_bags`) is not treated as physical
custody. Material day stays unchanged by an internal transfer because both legs
are store legs and net to zero.

**Deferred to the owning slices / divergences recorded.** `44`/`50` define no
separate note field, so the note/reason is request metadata and the frame
actions remain the only controls; `75`'s money account transfer belongs to
W4-01 and is recorded missing/deferred, not fabricated; `18`'s owner-view tie
wording waits on W4-06; interactive count/transfer forms and links are the UI
slice. Legacy issue-only lots with no goods-received or opening-count history
keep supplied issue cost and bypass stock enforcement so W2-01 fixtures remain
valid. No second ledger is created: `stock_movements` is the single append-only
stock ledger and `stock_transfers`/`stock_counts` are document records over it.

### Load-out, route snapshot and credit gate (W3-01)

**Migration and tables.** Migration `0016 load_out` adds four tables:
`dispatch_load_outs` (trip number key, business date, route name/version,
status `pending_approval`/`ready`/`loaded`, planned/credit/cash/blocked totals,
currency, creator and confirm fields), `dispatch_load_out_stops` (ordered stop
snapshot with planned bags, unit price, credit/cash/blocked values, dated
credit limit/days, gate status, pending request number and offline flag),
`dispatch_load_out_batches` (FEFO batch reservation rows with expiry, bags,
unit cost and currency) and `dispatch_credit_requests` (request number,
trip/stop/customer snapshot, limit, already-on-credit bags/value, requested
bags/value, limit-used-after, over-limit, status, source and creator). Indexes
cover load-out dates, stop customers and credit-request status/trip; triggers
make batch allocations and credit requests append-only. The tenant schema is
now **16 applied · 0 pending · 61 tables** (fixture-loaded Ashaiman SQLite
648 KB; fresh load-out smoke 656 KB).

**Routes and permissions.** Reads use `Dispatch.LoadOut.Read`; writes use
`Dispatch.LoadOut.Write` + CSRF. In the default bundles supervisor holds both,
owner holds read plus `Dispatch.CreditOverride.Read`/`Decide`, and owner or
accountant writes get `403 Access · not permitted`; the 75-permission catalog
and default counts 53/12/3/12/3 do not change. Anonymous is `401 Session ·
signed out`; malformed bodies are `400 Load-out · unreadable`; missing load-out
is `404 Load-out · not found`; duplicate trip is `409 Load-out · exists`.

**Route/vehicle snapshot (`LoadOutStore.Create`).** A load-out requires a trip
number (max 64, unique), business date, route name and optional route version.
When no version is supplied it selects the route version whose effective window
contains the business date (highest version first); a missing route or version
is `404 Load-out · route not found` / `404 Load-out · route version not found`.
It captures the immutable route/rider/vehicle/stops through
`TripSnapshotStore.Capture` after all validation; a later route version or
master edit never rewrites the load-out response. Request `stops[]` can
override `plannedBags`, `creditBags`, `creditRequestBags` and `offline` per
route stop; unknown/duplicate stops, negative or impossible bags and requests
are refused `Load-out · …`. If a trip snapshot already exists with matching
date/route/version it is reused; a conflicting snapshot is `409 Load-out ·
trip exists`.

**FEFO batch allocation and price snapshot.** Released, non-recalled batches
are read in `expiry_date, batch_code` order; available bags are `good_bags`
minus existing `production_batch_allocations` and existing
`dispatch_load_out_batches` reservations. The requested product SKU is used
when supplied, otherwise the earliest available batch's SKU; a total planned
quantity above available batch stock is `422 Load-out · batch stock
insufficient`. Each allocated batch row records batch, expiry, bags, unit cost
and currency. Each stop snapshots the in-force price-list row for that SKU and
customer tier (route name or customer area scope preferred, otherwise the
current tier price) and refuses `422 Load-out · price required` when none is in
force; a mix of currencies is `422 Load-out · currency mismatch`.

**Credit gate and reservations.** For each stop the dated credit terms in
force on the business date (fallback: the customer's carried limit and days)
provide the limit snapshot. Prior approved credit on other open load-outs for
the same customer is subtracted first. Planned `creditBags` above remaining
headroom is refused `422 Load-out · credit limit exceeded` before any load-out
or snapshot is written. An extra `creditRequestBags` request within headroom
joins approved credit; an extra request above headroom becomes a pending
request and leaves the load-out `pending_approval` (no partial approval, no
silent increase of the limit). Pending request fields are request number
`CR-0001` onward, limit, already-on-credit bags/value, requested bags/value,
limit-used-after, over-limit, status `pending`, and source `offline` when the
stop request is offline or `load_out` otherwise. A `pending_approval` load-out
cannot be confirmed (`422 Load-out · approval pending`); a `ready` load-out is
confirmed to `loaded` by `POST .../confirm`, and a repeat is `409 Load-out ·
already loaded`. Credit-override decisions are the W3-04 `approval_decisions`
rows: `ReadLoadOut` projects an approved request into cash at the stop and a
declined request to `cash_at_stop`, recomputes totals and turns a cleared
load-out `ready`; the W3-01 request row stays append-only.

**Response and checks.** `LoadOutResponse` returns snapshot route/rider/vehicle
fields, status/confirmable, planned/credit/cash/blocked totals and currency,
`stops[]` with gate values, `batches[]` in FEFO order, `creditRequests[]`, and
`checks[]`: `Check · {planned} planned = {allocated} bags allocated`, `Check ·
{credit} credit + {blocked} blocked + {cash} cash = {planned} bags`, and one
`Check {credit value} + {cash/blocked value} = {planned value} · {bags} bags`
per stop with credit or blocked value (for the frame it is `Check 144.00 +
156.00 = 300.00 · 25 bags`).

**Deferred to the owning slices / divergences recorded.** The owner credit
approval decision that turns blocked bags into cash-at-stop is live via the
W3-04 approval routes (frame `38`); daily dispatch and delivery list are W3-02;
rider offline capture/sync is W5; interactive load-out controls are the UI
slice. The frame `12` table gate
phrases (`13 blocked · 12 approved`, `8 approved · 54.00 left`) are assembled
from the returned gate fields rather than stored as prose. No second stock or
money ledger is created: `dispatch_load_out_batches` is a reservation over the
append-only production batch ledger and `dispatch_credit_requests` is an
approval document.

### Daily dispatch and batch delivery list (W3-02)

No migration is added in W3-02: the live daily view and delivery list read the
W3-01 load-out snapshot tables and the W2-04 append-only
`production_batch_allocations` ledger. The tenant schema stays **16 applied · 0
pending · 61 tables** (fixture-loaded Ashaiman 648 KB; fresh dispatch-day smoke
656 KB).

**Routes and permissions.** `GET /dispatch/daily` requires
`Dispatch.Summary.Read` (owner and supervisor); `GET
/dispatch/delivery-list/:batchCode` requires `Production.Batches.Read` (owner,
supervisor and QA). Anonymous is `401 Session · signed out`; a signed-in role
without the read grant is `403 Access · not permitted`; a malformed daily date
is `422 Dispatch · date invalid`; a missing batch is `404 Batch · not found`.

**Daily dispatch (`DispatchOpsStore.GetDaily`).** The read takes `date`
(`yyyy-MM-dd`, UTC today when omitted) and includes only `loaded` load-outs for
that business date, ordered by trip number. Per trip it returns the immutable
rider/vehicle snapshot, route name/version, load-out status, planned stop
count, served stops (distinct delivered stop sequences), skipped stops
(planned minus served), loaded bags from the load-out, delivered bags and
returned bags from `production_batch_allocations` (`delivered` and
`unsold_return` kinds), loaded value, credit, and placeholder settlement fields
(`cashMinor`, `momoMinor`, `varianceMinor` = 0 until W3-03). Totals sum the
trips; checks are `Check · {served} served + {skipped} skipped = {planned}
stops`, `Check · {delivered} delivered + {returned} returned = {loaded}
loaded` and `Check · {trips} trips · {loaded} bags loaded`.

**Delivery list (`DispatchOpsStore.GetDeliveryList`).** The read resolves the
batch and the latest recall on it, then lists `delivered` allocations with
`bags > 0` for that batch ordered by trip and stop sequence. Each row carries
customer code/name, trip-snapshot route name, trip, vehicle, rider, occurred
date, bags and document reference. Totals count distinct customers, trips,
non-blank vehicles, bags and documents; `purpose` is `Recall · {recallNo}`
when the batch is recalled and `Distribution record` otherwise. Checks are
`Check · {bags} bags listed = {deliveredTotal} delivered` and `Check ·
{documents} documents = {served} served stops`; both are computed independently
from the batch ledger so they can fail.

**Frame evidence and divergences.** Frame `05` daily totals and per-trip stops
and bags (21 planned, 19 served, 2 skipped, 520 loaded, 475 delivered, 45
returned) and frame `63` delivery totals (459 bags to 19 customers, 2 trips, 2
vehicles, 19 documents) are covered by the W3-02 design identities and
`LoadOutTests`/`DispatchOpsTests`. The 16 bags from `B-0412-B` explain the 475
daily delivered versus 459 on the `B-0412-A` delivery list. Frame `63` prints a
generic `Ashaiman/Tema Station` route on every row; the live list returns the
saved snapshot route names (`ASH-01 Ashaiman`, `ASH-02 Afienya`). Settlement
money columns and per-trip `settled`/`variance approved` status are W3-03;
interactive print/open controls are the UI slice. The W0-05 fixture
`/dispatch/summary` route and the 35-check acceptance contract remain intact.

### Trip settlement and signed variance (W3-03)

**Migration and tables.** Migration `0017 trip_settlement` adds
`trip_settlements` (trip key, business date, route/rider/vehicle snapshot,
status, loaded/sold/returned/credit/damaged bags, loaded/cash/momo/credit/
unsold/discount/override/tax/accounted/variance minor amounts, reason and note,
settled actor/time), `trip_settlement_stops` (ordered outcome rows with planned/
delivered/returned bags, outcome, reasons, credit/price/value/variance fields)
and `trip_settlement_batches` (per-stop batch delivered/returned snapshot).
Indexes cover settlement date, stop trip and batch trip; append-only triggers
on all three tables lock the posted document. At W3-03 the tenant schema was
**17 applied · 0 pending · 64 tables** (fixture-loaded Ashaiman SQLite 692 KB;
fresh settlement smoke 700 KB); W3-04 adds migration `0018 approvals` for the
current 18 applied · 0 pending · 65 tables.

**Routes and permission bridge.** `GET /settlement/trips/:tripNo` reads with any
of `Settlement.Trips.Read`, `Settlement.Trips.Read.All` or
`Dispatch.LoadOut.Write`; `POST /settlement/trips/:tripNo/post` writes with
`Settlement.Trips.Write` or the supervisor's `Dispatch.LoadOut.Write` bridge +
CSRF. The 75-permission catalog and 53/12/3/12/3 default bundles stay unchanged:
supervisor posts settlements through the bridge, owner reads all and holds
`Settlement.Variance.Approve` (used by W3-04), while QA/accountant/rider cannot
post. Anonymous is `401 Session · signed out`, missing grant/CSRF is `403 Access
· not permitted`, malformed body is `400 Settlement · unreadable`.

**Posting (`SettlementStore.Post`).** The trip must have a confirmed `loaded`
load-out (`422 Settlement · trip not loaded`) and no posted settlement
(`409 Settlement · already posted`). Every load-out stop must appear exactly
once in `stops[]`; outcome is `served`, `partial` or `skipped` with the
coherence rules `served = planned, returned 0`, `partial = delivered + returned
= planned` and `skipped = delivered 0, returned planned`. Cash, MoMo and credit
must be non-negative and credit must equal the load-out stop's approved credit
snapshot (`422 Settlement · credit mismatch`). When the trip carries explicit append-only
`production_batch_allocations` rows, delivered and returned bags must equal
those rows for that trip/stop (`422 Settlement · allocations disagree`). When no
per-stop allocation rows exist (the normal load-out → settlement flow), the
store derives them FEFO from `dispatch_load_out_batches` in stop order
(delivered first, then unsold returns), refuses `422 Settlement · allocations
disagree` if the load-out pool cannot cover the stop, snapshots them into
`trip_settlement_batches` and inserts the derived `production_batch_allocations`
rows (delivered value = bags × stop unit price; unsold_return value null). Each stop computes `saleValue = delivered × price`,
`unsold = returned × price` and signed `shortfall = cash + momo + credit −
saleValue`; the header variance is the sum (negative cash short, positive cash
over), never netted to zero. Non-zero variance requires a known reason code
(`cash_short`, `cash_over`, `short_delivery`, `unsold`) and a note; zero variance
refuses a stray reason. The header identity `accountedMinor = cash + momo +
credit + unsold` and `accounted − variance = valueLoaded` must tie, otherwise
`422 Settlement · does not tie`.

**Response and checks.** `TripSettlementResponse` returns the snapshot
route/rider/vehicle, status (`settled` for zero variance, `variance pending` for
a signed variance before decision, `variance approved` after resolution),
loaded/sold/returned/credit/damaged and partial/skipped returned bags, unit
price, loaded/cash/momo/credit/unsold/discount/override/tax/accounted/variance
amounts, reason/label/note, `varianceState` (`none`, `pending_approval` or
`approved`), approval decision/actor/time/resolution/reason fields (null until
resolved), `loadBatches[]`,
`stops[]` with batch snapshots and `checks[]`: `Check · {loaded} loaded = {sold}
sold + {returned} returned`, `Check · {cash} + {momo} + {credit} + {unsold} =
{accounted} accounted` and `Check · {accounted} accounted [+ {n} short | − {n} over]
= {valueLoaded} loaded` — the variance is written as its direction on a positive
amount (`+ 85.00 short` when the rider is short, `− 85.00 over` when over) and
dropped when zero (`Check · 3,600.00 accounted = 3,600.00 loaded`), never as
`− (−85.00)`.

**Daily projection and deferrals.** `DispatchOpsStore.GetDaily` projects a
posted settlement's cash, MoMo, credit and signed variance into the daily row
and totals (settled, variance pending or variance approved); unposted trips stay
`loaded` with zero settlement columns. Frame `03` shows `variance approved
18:12` and `approved by Auntie Akos`, live from the W3-04 variance resolution
route; the frame's `SACHET-EXEMPT` tax label is fixture copy while live
`taxCode` comes from the product's configured tax code (empty when unconfigured;
taxMinor 0). Interactive controls are the UI slice.

### Approvals and variance resolution (W3-04)

**Migration and tables.** Migration `0018 approvals` adds append-only
`approval_decisions` (`decision_no` key, `kind` = `credit_override` or
`variance`, `subject`, `outcome`, `reason`, `note`, `amount_minor`,
`decided_by`, `decided_at`), a unique index on `(kind, subject COLLATE
NOCASE)`, a kind index and update/delete triggers. The tenant schema is now
**18 applied · 0 pending · 65 tables** (fixture-loaded Ashaiman SQLite 708 KB;
fresh approvals smoke 716 KB).

**Routes and permission bridge.** `GET /approvals` and
`GET /approvals/decisions/:decisionNo` read with any of `Approvals.Read`,
`Dispatch.CreditOverride.Read` or `Settlement.Variance.Approve`;
`POST /approvals/credit/:requestNo/decision` writes with
`Dispatch.CreditOverride.Decide`; `POST /approvals/variance/:tripNo/resolve`
writes with `Settlement.Variance.Approve`; both are authenticated + CSRF and
stamp the session user's name as actor. The 75-permission catalog and
53/12/3/12/3 default bundles stay unchanged. Anonymous is `401 Session · signed
out`, wrong permission or CSRF is `403 Access · not permitted`, malformed body
is `400 Approval · unreadable`. The owner holds both decide permissions, so the
approval routes need no bundle change; the supervisor holds neither, and a
custom role can be granted either decision permission for separation-of-duties
tests.

**Queue (`ApprovalStore.List`).** Pending items are open `dispatch_credit_requests`
left-joined to credit decisions plus non-zero `trip_settlements` left-joined to
variance decisions; decided items are the latest rows in `approval_decisions`.
Each `ApprovalItemResponse` carries kind/reference/title/detail, asker, state
(`waiting` / `decided`), decision number/actor/time/reason, amount, customer or
trip/rider and request or signed-variance context. Header totals plus checks:
`Check · {pending} waiting + {decided} decided = {items} requests` and
`Check · {held} held request(s) block a load-out`.

**Credit decisions and load-out projection.** `DecideCredit` validates the
request number, accepts `approve`/`decline` (case-insensitive, with `approved`/
`declined` also accepted), requires a reason for decline, caps reason at 300
characters and refuses when the session user is the request's `created_by`
(`422 Approval · self approval`). A second decision is `409 Approval · already
decided`. The decision row stores the requested amount. `LoadOutStore.ReadLoadOut`
reads credit decisions and projects a decided request into the load-out: an
approval turns the blocked bags into cash at the stop (blocked 0, cash amount
and bags for the residual, gate `approved`), a decline does the same except gate
`cash_at_stop`, and the request state becomes `approved`/`declined`; the header
totals recompute from the projected stops and a formerly blocked load-out
becomes `ready` and confirmable. The limit itself is unchanged.

**Variance resolution without netting.** `ResolveVariance` requires an existing
posted settlement (`404 Settlement · not found`), a non-zero signed variance
(`422 Variance · not required`), no existing variance decision (`409 Variance ·
already resolved`), resolution `charged` / `written_off` / `resolved`, a
required reason (≤ 300) and optional note (≤ 500). The session user must differ
from `trip_settlements.settled_by` (`422 Approval · self approval`). The
append-only decision stores the signed variance as `amount_minor`; it never
mutates the settlement or nets the variance. `TripSettlementResponse` exposes
`varianceDecisionNo`, `varianceState` (`approved`), approver/time, resolution
and reason while the signed variance and accounted amount stay unchanged, and
status becomes `variance approved`. `DispatchOpsStore.GetDaily` projects the
same `variance approved` status when a variance decision exists.

**Decision document and checks.** `GET /approvals/decisions/:decisionNo` returns
the stored decision, request/asker details, requested/limit/headroom/over-limit
arithmetic, actor/time, `effect` (`cash at the stop`, `Charged to the rider`,
`Written off`, `Resolved`), and two tie-out checks: credit `Check · {requested}
− {headroom} = {over} over limit` and `Check · limit {limit} unchanged`;
variance `Check · {signed variance} variance unchanged` and `Check · {accounted}
accounted unchanged`. The `21 Approvals`, `52 Approval decision` and `Variance
resolution` frames describe the queue, the decided request and the resolution
choices; interactive screen controls are the UI slice, and no tax is posted by
this slice.

### Sale documents, credit notes and payments (W3-05)

**Migration and tables.** Migration `0019 sale_documents` adds six append-only
tables: `sale_documents` (customer/trip/stop snapshot, doc type, dates,
currency, product, money/tax/variance totals, credit-limit snapshot, poster and
time), `sale_document_lines` (product/quantity/unit price/discount/tax/total),
`sale_document_batches` (line batch code, quantity and batch unit cost),
`credit_notes` (invoice, customer, bags, unit price, credit/discount/tax/total,
reason/note, poster/time), `customer_payments` (customer, method/account/
reference, amount/applied/unapplied, invoice-open/credited/owes/debtor
snapshots, received actor/time) and `payment_allocations` (payment, sequence,
invoice and amount). Unique `(trip_no, stop_seq, doc_type)` enforces one
document per sale segment; document, customer, batch, invoice and payment
indexes plus update/delete triggers lock the documents. The tenant schema is
**19 applied · 0 pending · 71 tables** at W3-05 (fixture-loaded Ashaiman SQLite
800 KB; fresh sale-documents smoke 808 KB; settlement and QA smokes 816 KB).

**Posting one document per sale.** `SettlementStore.Post` calls
`SaleDocumentStore.EnsureForTrip` after writing the locked settlement. For each
delivered stop, the `credit_bags` portion posts a credit `invoice` for
`creditQty × unitPrice` with `dueDate = businessDate + creditDays`, the
load-out stop's `credit_limit_minor` and a `limit_after_minor` snapshot; the
remaining `delivered − creditQty` bags post a `sale_receipt` for
`nonCreditQty × unitPrice` with the stop's actual cash/MoMo tender and a
variance `cash + momo − receipt total`. Zero delivered stops post no document.
The receipt number is `SR-{trip suffix}{seq:02}` (`SR-1201-A02` for stop 2 of
`T-1201-A`); credit invoices continue the shop's invoice book from `INV-0891`.
The stop's settlement batch delivered rows are split deterministically (credit
slices first, remainder to the receipt) into one line per document with
`batch_allocations[]` carrying the batch code, quantity and the batch's own
`cost_per_good_bag_minor`; the slices must sum to the delivered bags, otherwise
`422 Sale document · allocations disagree`. Receipt and invoice responses carry
`costMinor`, `grossMarginMinor`, `batchCodes`, both counterpart doc numbers,
credit-note/payment links on invoices, and checks:
`Check · {qty} bags × {price} = {total}`, `Check · {qty} bags allocated = {qty}
sold|credited`, the receipt tender check (`Check · {cash} + {momo} [+ {n} short |
− {n} over] = {total}`, the variance term dropped when zero), and the invoice
limit and outstanding checks. The fixture day
therefore posts 19 receipts + 2 invoices = 21 documents, 475 bags,
546,000.00 receipts + 24,000.00 invoices = 570,000.00 revenue.

**Repeat lookup and list.** `GET /sales/documents` lists individual documents
with optional `tripNo`, `customerCode`, `docType` and `date` filters, returning
receipt/invoice counts, bags, value and the checks `Check · {r} receipts + {i}
invoices = {total} documents` and `Check · {bags} documented = {expected}
sold`. `POST /sales/documents` takes `{ tripNo, stopSeq, docType }`; if that
sale segment already exists it returns `200` with the **first** stored document
and writes nothing, otherwise it creates the missing segment from the posted
settlement (`201`). `GET /sales/documents/:docNo` is the repeatable lookup and
returns the full line/batch/link document. The read bridge is any of
`Settlement.Trips.Read`, `Settlement.Trips.Read.All`, `Dispatch.LoadOut.Write`,
`Production.Batches.Read`, `Receivables.Debtors.Read`,
`Receivables.Payments.Write` or `Receivables.CreditNotes.Write`; the write
bridge for sale posting is `Settlement.Trips.Write` / `Dispatch.LoadOut.Write`
+ CSRF. `DispatchOpsStore.GetDeliveryList` prefers the live receipt (or
invoice) doc number per delivered stop and falls back to the allocation's
stored `documents` text when no sale document exists yet.

**Credit notes.** `POST /credit-notes` (accountant
`Receivables.CreditNotes.Write` + CSRF) requires an existing `invoice`,
`bags > 0` and a valid `businessDate`; the amount is `bags × the invoice's unit
price`, validated against the invoice bag count and open balance (`422 Credit
note · bags exceed` / `exceeds invoice`). A note stores the customer, invoice,
bags, price, credit, discount 0, tax 0, total, optional reason/note and poster,
with sequential `CN-0001`-style number; triggers reject edits. The response
derives `invoiceInvoicedMinor`, `creditBalanceMinor`, `invoiceLeftOpenMinor`,
`paymentDueMinor`, `receivablesAfterMinor`, `openDebtors*`, `otherDebtors*`,
`cashMovedMinor: 0`, invoice/credit-note/payment links and the three checks:
`Check · {invoiced} − {credited} = {creditBalance}`, `Check · {bags} × {price}
= {total}`, `Check · payment due = {due}` (for the frame: 144.00 − 24.00 =
120.00, 2 × 12.00 = 24.00, payment due 120.00). No cash moves and the invoice is
never edited; its read shows the note in `creditNotes[]` and the reduced
`outstandingMinor`.

**Payments.** `POST /payments` (accountant `Receivables.Payments.Write` or the
owner's `Close.DayClose.Write` bridge + CSRF) validates the customer, positive
amount, method `cash`/`momo`, matching `money_accounts` kind and, for MoMo, a
reference; `businessDate` defaults to today and is validated if supplied. It
reads the customer's open invoices ordered by due date then business date/doc
number, snapshots `invoiceOpenMinor`, `creditedMinor`, `owesBeforeMinor`,
`oldestDueDate`, `openInvoiceCount`, `openInvoiceDocNos` and all-customer
debtors before, applies the amount oldest-first into `payment_allocations`, and
stores `PAY-0001`-style payment with applied/unapplied amounts and
after-debtor snapshot. Any remainder stays unapplied rather than netting a
credit. The response exposes `owesAfterMinor`, allocation rows, invoice and
credit-note links, receivable/cash effect (`1200`/`1110` are chart labels for
W4-06), and four checks: invoice-open − credited = owes before, allocated +
unapplied = paid, owes before − applied = owes after, and debtors before −
applied = debtors after (for the frame: 144.00 − 24.00 = 120.00; 120.00
allocated = 120.00 paid; 120.00 − 120.00 = 0.00; 216.00 debtors − 120.00 =
96.00). The invoice and credit note reflect `PAY-0001` and the remaining
balance on read. W4-01 added the cash book and settlement movement posting;
W4-02 adds the cash-book posting on payments, the debtors register, statements
and write-offs; tax is W4-04, and chart account codes/prefixes are W4-06.

### Cash book, transfers and wallet reconciliation (W4-01)

**Migration and tables.** Migration `0020 cash_book` adds five append-only tables:
`money_movements` (movement number + leg, account snapshot, business date,
kind, direction, amount/delta, before/after balance, currency, reference,
reason/note, counterparty, label, transfer link, source type/source ref,
poster/time), `money_transfers` (transfer number, from/to snapshots, amount,
reason/note, business date, before/after balances, total before/after and
poster/time), `money_reconciliations` (account snapshot, period, opening/in/
out/closing, line count, counted/statement/device closes, observed/difference,
statement ref, note, counter and time), `money_reconciliation_locks` and
`money_reconciliation_acceptances`. Indexes cover account/date, date/posted,
transfer/leg, unique `(source_type, source_ref, account_code)`, transfer date
and account/period; update/delete triggers lock all five tables. At W4-01 the tenant
schema was **20 applied · 0 pending · 76 tables** (fixture-loaded Ashaiman
SQLite 876 KB in backup/tenant smoke; fresh cashbook smoke 884 KB); W4-02
took the schema to **21 applied · 0 pending · 77 tables**.

**Named accounts.** `ONBOARDING` seeds `cash` (`Cash box`) and optionally
`momo` (`MTN MoMo`); `POST /money/accounts` opens more named `cash`, `momo` or
`bank` accounts with a unique code (case-insensitive), name, MoMo MSISDN when
kind is momo, non-negative float target and three-letter currency (`MTN-02` /
`Momo` / `0244000001` for frame 89). Accounts are displayed as `Cash box`,
`MoMo · MTN 0244000001` and `Bank · GCB 0041`; balances are always derived from
`money_movements` (no second balance ledger). `POST /money/movements` posts an
`MV-0001`-style manual in/out adjustment against one account, computes its
before/after balance, returns `On submit · Cash box +50.00 · Adjustment` and
refuses `409 Cash book · period locked` when the business date falls inside a
locked reconciliation.

**Paired transfers.** `POST /money/transfers` validates two distinct accounts,
positive amount, reason and business date, then writes one `TR-0001`-style
header and exactly two `money_movements` legs sharing the transfer number: leg
1 `transfer_out` (−amount) on the from account and leg 2 `transfer_in`
(+amount) on the to account. The response carries `fromBefore/AfterMinor`,
`toBefore/AfterMinor`, `totalBefore/AfterMinor` (unchanged),
`cashMovedMinor: 0`, leg rows and the frame checks
`Check · 1,495.00 − 1,295.00 = 200.00`, `Check · 1,295.00 out = 1,295.00 in`
and `Check · total cash unchanged`. Both accounts' locked periods refuse the
transfer before any row is written. `GET /money/transfers/:transferNo` reads
the paired legs back and links the covering reconciliation when one is locked.

**Period reconciliation and locks.** `GET /money/reconciliations/open` builds
the open period view for one account and date: opening line `CONFIG-01` (or the
prior reconciliation number), each movement line with its reference/in/out/
running balance, `Open · not counted`, closing float, float target/above target
and sweep document (`registered · not drawn` until a transfer exists).
`POST /money/reconciliations` snapshots the period (opening, in, out, closing,
line count) and optional physical count / statement close / device close; a
non-zero difference requires a note (`422 Reconciliation · note required`). Any
new period whose `[period_start, period_end]` overlaps an existing period for
the same account is refused `409 Reconciliation · period overlaps` — so periods
can never overlap. `POST .../lock` requires a closing observation, appends the
lock, and the period then refuses every movement/transfer with
`409 Cash book · period locked` (an open matching period refuses with
`409 Cash book · period open`). A locked non-zero difference can be accepted
once by an owner holding `Cash.Reconciliation.Accept` with a reason; the
counter cannot accept their own count, and the difference is never edited away.

**Cash book and live settlement movements.** `GET /cashbook?date=` returns the
three fixture accounts (Cash box, MoMo · MTN 0244000001, Bank · GCB 0041) with
opening/in/out/closing, confirmed/variance and reconciled-by, today's four
movements `RC-0301`, `RC-0303`, `MM-4471`, `MM-4488`, money in today 5,375.00,
the momo float target 200.00 / closing 1,495.00 / above target 1,295.00 and
`1 of 3 accounts counted`. The fixture loader seeds those accounts, the four
collection movements and the three locked day reconciliations idempotently
(`cash` 3,880.00 with counted 3,880.00; `momo` 1,495.00; `bank` 0.00).
`SettlementStore.Post` also calls `CashBookStore.EnsureFromSettlement` to post
one `RC-` cash movement and one `MM-` momo movement per settled trip, once
(idempotent by `source_type/source_ref/account`). Reads use
`Cash.CashBook.Read`; account/movement/transfer/reconciliation writes use
`Cash.CashBook.Write` + CSRF (accountant bundle); difference acceptance uses
owner `Cash.Reconciliation.Accept`; anonymous is `401 Session · signed out` and
wrong roles/CSRF are `403 Access · not permitted`. Customer payments `PAY-*`
are posted to the cash book by W4-02 (see next section).

### Debtors, payments and customer statements (W4-02)

**Migration and tables.** Migration `0021 receivables` adds the append-only
`receivable_write_offs` table (write-off number, invoice/customer snapshot,
amount, currency, business date, reason/note, outstanding before/after,
debtors before/after, actor and time) with invoice/customer indexes and
update/delete triggers, and adds `customer_payments.writeoff_minor`. The tenant
schema was **21 applied · 0 pending · 77 tables** at W4-02 (fixture-loaded
Ashaiman SQLite 892 KB in backup smoke; fresh receivables smoke 900 KB); W4-03
took the schema to **22 applied · 0 pending · 82 tables**.

**Fixture invoices.** `ReceivablesStore.SeedFixture` idempotently posts the
fixture's `operations.documents` invoices (`INV-0891` Maame 12 bags 144.00 and
`INV-0892` Golden 8 bags 96.00, both dated 1 Dec 2026, due 8 Dec 2026, batch
`B-0412-A` at CPGB 560) into `sale_documents`, lines and batch allocations, so
the receivables register and statement read the same posted documents as the
sale-document contract.

**Debtors register.** `GET /receivables/debtors?asOf=yyyy-MM-dd&filter=all|
overdue|over_limit&search=` derives every row from posted invoices less credit
notes, payment allocations and write-offs as of the date. Each row carries
`balanceMinor`, `creditMinor` (sum of unapplied customer payments — never
netted into the debt), `currentMinor`, `days1To30Minor`, `days31To60Minor`,
`days61To90Minor`, `over90Minor` (due date on/after as-of is Current, then days
past due), `oldestDueDate`/`oldestDueLabel`, `limitMinor`, `availableMinor`,
`route`/`routeName` and `lastPaymentLabel`. The response carries `allCount`,
`overdueCount`, `overLimitCount`, `totalOwedMinor`, `totalCreditMinor`,
`customerOwedCount`, `totalLabel` (`GH¢ 240.00 owed by 2 customers` on the
frame day), `creditsLabel` (`Customer credits · 0.00 · never netted into the
debt`), `matchesOwnerView` (compared with `fixture_days.in_debt_minor` when a
fixture snapshot exists for the as-of date), notes (`Aging · from due date`,
`Excludes · consignment, deposits`, `Pays the oldest bill first`) and three
checks. Credit terms resolve through `CreditTermsStore.GetInForce` over
`dispatch_customers` fallback. Reads use `Receivables.Debtors.Read`; search and
filter are server-side; invalid filter `422 Debtors · filter invalid`.

**Customer statement.** `GET /receivables/customers/:code/statement` (query
`from`, `to`) computes the period roll-forward from posted documents: `openingMinor`
(all invoices before from), `invoicedMinor` (in period), `paidMinor` (applied
payment allocations in period), `creditedMinor` (credit notes in period),
`writtenOffMinor` (write-offs in period), `creditBalanceMinor` (unapplied
payments up to to — shown, never netted), `closingMinor` (outstanding as of
to), invoice rows with period activity or outstanding, aging as of to,
`writeOffs[]`, terms/limit/available, route, `paymentTitle`
(`MTN MoMo · merchant 0244000001`), `paymentHint` (`Quote the invoice number`),
`preparedBy` (`{actor} · {ShortDate(to)}`), `periodLabel` (`1 Dec – 13 Dec
2026`), `asOfLabel` (`As of 13 Dec 2026 · page 1 of 1`), footer trading name
from the effective `shop.name` setting (fallback tenant meta) and four checks
(opening + invoiced − paid − credited − written off = closing; closing = aging
total; credits never netted; invoice rows = summary). Period defaults to the
month of `to` (or today); bad dates return `422 Statement · period invalid`.

**Payments and cash posting.** `SaleDocumentStore.RecordPayment` now calls
`CashBookStore.EnsurePostable` before inserting (locked period refuses `409
Cash book · period locked`; open covering period refuses `409 Cash book ·
period open`) and posts one append-only `money_movements` row after the payment
and allocations: numbered `PAY-0001`-style, kind `receivable_payment`, direction
`in`, the full amount received, before/after balance, reference, reason
`payment`, customer counterparty/label, source `customer_payment` / payment
number. `PaymentResponse.cashEffectMinor` is the full cash received while
`receivableEffectMinor` is the applied portion; unapplied remainder stays in
`customer_payments.unapplied_minor` and shows as customer credit, never as a
reduction of another customer's debt. Credit-note and invoice reads subtract
write-offs (`writeoff_minor` snapshots on payment reads) and invoices expose
`writeOffs[]` links; existing check labels stay unchanged when no write-off
exists and add the write-off leg when one does.

**Write-offs.** `POST /receivables/write-offs` is owner-only
(`Close.DayClose.Write` + CSRF; accountant/supervisor/anonymous refused). It
validates a posted credit invoice, positive amount, date, reason (max 200) and
optional note (max 500), refuses over-outstanding `422 Write-off · exceeds
invoice`, derives `WO-0001`-style number, and inserts the append-only row with
outstanding/debtors before/after snapshots and zero cash moved. Responses carry
`On submit · WO-0001 · INV-0892 · 10.00 · reason`, invoice/debtors checks and
`Check · cash moved = 0.00`; `GET /receivables/write-offs` lists with customer/
invoice filters. Write-offs never edit an invoice, move cash or create a second
ledger; they reduce the derived outstanding in the register, statement, credit
note and invoice reads.

### Payables, payouts, utilities and schedules (W4-03)

**Migration and tables.** Migration `0022 payables_utilities` adds five
append-only tables with update/delete triggers: `payables_payouts` (voucher,
bill/supplier/description snapshot, amount/discount/currency, account
code/name/kind, business date, reference/note, bill-open/payables/cash before
and after, poster/time), `utility_schedules` (supplier snapshot, account ref,
cost kind, next due, frequency, state, creator/time), `utility_accruals`
(accrual number, supplier snapshot, account ref, cost kind, service period,
basis, source bill/quantity/unit/amount, amount/currency, raiser/time),
`utility_accrual_reversals` (accrual, bill document, accrual/actual/difference
amounts, difference document, reverser/time) and `utility_difference_docs`
(document number, accrual/bill links, supplier, kind, period, signed amount,
currency, creator/time). After W4-03 the tenant schema was 22 applied · 0
pending · 82 tables (fixture-loaded Ashaiman SQLite 952 KB in backup smoke;
fresh payables smoke 960 KB); W4-04 migration `0023 tax_return` takes it to
**23 applied · 0 pending · 83 tables** (fixture-loaded Ashaiman 976 KB;
fresh tax smoke 984 KB), and W4-05 migration `0024 close_audit` takes it to
**24 applied · 0 pending · 90 tables** (fixture-loaded Ashaiman 1060 KB; fresh
close smoke 1336 KB).

**Fixture supplier bills.** `PayablesStore.SeedFixture` idempotently seeds eight
suppliers (`SUP-POLY`, `SUP-CHEM`, `SUP-ECG`, `SUP-GOIL`, `SUP-CREW`,
`SUP-HAUL`, `SUP-SPARES`, `SUP-WPA`) and nine supplier bills (`FB-8830` 3,456.00
film opening count, `FB-8841` 2,304.00 film GR-0001, `FB-9001` 30.00 salt,
`FB-8901` 480.00 power with an electricity 300 kWh @1.40 = 420.00 line and a
pumping 500 kWh @0.12 = 60.00 line, `FB-8902` 65.60 diesel, `FB-8903` 360.00
labour, `FB-8904` 120.00 haulage, `FB-8905` 40.00 spares and `FB-8906` 51.00
periodic fee) totalling **6,906.60**, with the frame due dates so `FB-8906` is
51.00 past due on 1 Dec 2026. The canonical fixture supplier for `FB-8841` is
`PolyPack Ghana`; the design frames' `Film Supply Ltd` divergence is recorded in
`CHIGA-D-048`. Supplier bills whose line kinds are utility are given a full
service-month period when the request carried a single day.

**Payables register and tie.** `GET /payables/register?asOf=` derives open
payables from bills issued on/before the date less append-only payouts by
business date; no second payable balance exists. On 1 Dec 2026 it returns
`billsCount: 9`, `totalMinor: 690660`, `pastDueMinor: 5100`, `billedMinor:
690660`, `unbilledMinor: 0`, `payablesMinor: 690660`, `ledgerAccount2100Minor:
690660`, `checkDifferenceMinor: 0`, `statusLine: 6,906.60 · 9 bills · 51.00
past due`, `banner: Nine bills`, and rows sorted due date then bill number with
`ageing` (`current` when due on/after as-of, else `1–30`, `31–60`, `61–90`,
`90+`) and `balanceMinor`. Checks include `Check · bills = 2100` (`0.00`). W2-06
supplier bill reads now derive `paidMinor`, `outstandingMinor` and status
`open`/`partially_paid`/`paid` from the same payouts.

**Payouts.** `POST /payables/payouts` (payables write bridge + CSRF) validates a
bill with open balance, positive amount not exceeding the bill, named account,
business date and open cash-book period before writing. The first voucher is
`PV-0007`. It appends one `payables_payouts` row and calls
`CashBookStore.PostSupplierPayout` to append exactly one `money_movements` row
(movement number = voucher, kind `supplier_payout`, direction `out`, reference
bill number, reason `payout`, label `PV-0007 · PolyPack Ghana`, before/after
cash). Response carries `billOpenBeforeMinor`, `paidMinor`, `discountMinor`,
`allocatedMinor`, `billOpenAfterMinor`, `payablesBefore/AfterMinor`,
`cashBefore/AfterMinor`, `cashMovedMinor`, `submitLine: On submit · 2100
−2,304.00 · 1100 −2,304.00`, and checks including `Check · 1 payout = 1 bill = 1
movement`. Clearing `FB-8841` (2,304.00) moves payables 6,906.60 → 4,602.60 and
cash 3,880.00 → 1,576.00; the bill reads `paid` and leaves the register/choice
list. Refusals: malformed `400 Payout · unreadable`; repeat paid bill `409
Payout · already paid`; over amount `422 Payout · exceeds bill`; duplicate
voucher `409 Payout · already posted`; locked period `409 Cash book · period
locked`; wrong role/CSRF/anonymous `401`/`403`. `GET /payables/payouts` and
`GET /payables/payouts/:voucherNo` read them back.

**Utility schedules.** `POST /utilities/schedules` appends only the schedule
(no bill, accrual or expense) and numbers `US-0001`; it validates supplier,
account ref, kind (`water`, `electricity`, `raw_water`; `pumping` normalises to
`raw_water`), frequency (`monthly`, `quarterly`, `annual`), state (`active`,
`paused`) and next due date, returning `submitLine: On submit · GWCL 04-1182 ·
water · 10 Jan 2027` and `nextDueLabel`. Active schedules drive `Expected` and
closed-period `Missing` rows in the utility month view.

**Accruals, reversals and differences.** `POST /utilities/accruals` derives the
amount from the latest prior supplier utility bill for the supplier/kind
(`basis: last_bill`, `sourceBillDoc`, `sourceQuantity`, `sourceUnit`,
`sourceAmountMinor`), refuses a duplicate open accrual for the same
supplier/kind/period (`409 Utility accrual · already raised`), and appends
`UA-0001`-style rows. When a supplier bill with the same supplier/kind and
service period posts, `StockStore.RecordBill` calls
`PayablesStore.EnsureAccrualReversal`: it appends a reversal row and a separate
`UD-2611-01`-style difference document (`actual − accrual`), never editing or
deleting the accrual. Example: October water `FB-8821` 64.00 raises November
accrual 64.00; November power `FB-8891` 446.00; November water `FB-8921` 68.00
reverses it with difference `+4.00`; utility expense is 446 + 68 = 514.00 and
the checks `accruals 64.00 + bills 514.00 − reversal 64.00 = 514.00` and
`accrual 64.00 + difference 4.00 = 68.00 bill` hold.

**Utility month view.** `GET /utilities?month=yyyy-MM&asOf=` derives the
service-period ledger from utility bill lines, accruals, reversals and active
schedules; statuses are `Paid` (bill paid by payout), `Received`, `Accrued`,
`Missing` (closed period with no bill/accrual) and `Expected` (open period
awaiting schedule). Lanes report `Utilities · {month}`, `Water supply`,
`Electricity`/`Difference`/`Missing`/`Water · per bag` with exact basis
captions. December 2026 (as-of 1 Dec) is `480.00 · 1 bill · 1 expected` with
basis `electricity 420.00 · pumping 60.00`; November 2026 as-of 1 Dec is
`510.00 · 1 bill · 1 accrued`; after FB-8921 it is `514.00 · 2 bills · 1
reversed` with water lane basis `FB-8921 · 17 m³ · issued 10 Jan 2027` and
difference `+4.00 · bill above accrual · UD-2611-01`; with power only and no
water bill/accrual it is `446.00 · 1 bill · 1 missing` with `close blocked` and
basis `bills 446.00 · water missing`. The illustrative `978 bags` per-bag count
on frame 56 is not computed (recorded divergence in `56-utilities.md`).

**Permissions.** Payables/utilities reads accept `Reporting.Payables.Read` or
the documented bridges `Receivables.Debtors.Read` (accountant) and
`Stock.GoodsReceived.Read` (supervisor); writes accept `Payables.Bills.Write` or
`Receivables.CreditNotes.Write` (accountant). Anonymous is `401 Session · signed
out`; wrong role or missing CSRF is `403 Access · not permitted`; QA has no
payables read and receives 403. The 75-permission catalog and default bundle
counts 53/12/3/12/3 are unchanged.

### Tax return, tax register and filing lock (W4-04)

**Migration and tables.** Migration `0023 tax_return` adds one append-only
table: `tax_filings` (filing number key, unique `period_key` filing lock,
period start/end, basis/currency, return value/taxable-base/output-tax,
input/claimable/not-claimable, withholding/net-payable, line count, note,
filed-by/time and created-at) plus `idx_tax_filings_period` and append-only
triggers `trg_tax_filings_no_update` / `trg_tax_filings_no_delete`. The tenant
schema after W4-04 was **23 applied · 0 pending · 83 tables** (fixture-loaded
Ashaiman 976 KB in backup smoke; fresh tax smoke 984 KB); W4-05 migration
`0024 close_audit` takes it to **24 applied · 0 pending · 90 tables**
(fixture-loaded 1060 KB; fresh tax smoke 1068 KB).

**Routes and permission contract.** `GET /tax/return[?period=&from=&to=]`,
`GET /tax/register[?period=&from=&to=]`, `GET /tax/filings` and
`GET /tax/filings/:filingNo` require `Reporting.TaxReturn.Read`.
`POST /tax/filings` (alias `POST /tax/return/file`) requires
`Reporting.TaxReturn.File` + CSRF and body `{ period?, from?, to?, note? }`.
The accountant default bundle holds both permissions; owner, supervisor and
QA are refused `403 Access · not permitted`; anonymous is `401 Session · signed
out`; malformed body is `400 Tax return · unreadable`; bad period is `422 Tax
return · period invalid`; a filing without period/from/to is `422 Tax return ·
period required`; a repeated period is `409 Tax return · already filed`; note
max 500 and actor max 200. The 75-permission catalog and 53/12/3/12/3 default
bundles are unchanged.

**Return from posted documents (`TaxReturnStore`).** A period is a month
(`period=yyyy-MM`, default current month) or an explicit inclusive `from`/`to`
date range. The return reads posted `sale_documents` lines (`sale_receipt` and
`invoice`) plus `credit_notes` as negative adjustments; each product is mapped
through `configuration_products` and its effective-dated tax rate (document
`tax_code`, then product `tax_rate_code`, then the line's rate in force on the
document date). A rate with no positive percent/fixed part is `exempt`
(taxable base `0`); otherwise it is `taxable` with the line value as the common
base. Every configured part is computed separately in sequence order — percent
parts round half-up to the minor unit on the common base, fixed parts multiply
by quantity, and the total is the sum of those parts, never a blended rate.
Lines aggregate by product line/rate/designation; `regime` exposes the
deduped configured parts (positive parts preferred when any exist), their sum
and the sachet/line rate in force; `subtitle` counts configured lines and
exempt/taxable/mixed supplies.

**Input tax and position.** Input tax is the sum of `tax_minor` on
`payables_supplier_bills` whose `issued_date` falls inside the period;
`claimable` equals input only when at least one taxable output line exists,
otherwise `0`, and `notClaimable = input − claimable` (exempt outputs make
input a cost). `withholdingMinor` is `0`; `netPayableMinor = outputTax −
claimableInput`. The input card carries `Check {input} − {claimable} =
{notClaimable}` and a holding boolean. Return checks are `Check · supplies
{value} · taxable base {base}`, `Check · taxable base × the parts = output
tax`, and `Check · register = return` with output value; all hold on a tied
period.

**Register and filing lock.** `GET /tax/register` derives document-family rows
from the same posted-document computation: `Sale receipts · cash` (common
prefix range, e.g. `SR-1201-*`), `Credit invoices` (two or fewer documents
joined by ` · `, e.g. `INV-0891 · INV-0892`) and `Credit notes` only when
present. Count is the number of distinct posted documents, Bags is line
quantity, and parts aggregate family totals. Its checks are `Check · {cashBags}
+ {creditBags} bags = {sold} sold`, `Check · {cashValue} + {creditValue} =
{totalValue}`, and `Check · register tax = return tax`; `tiesToReturn` compares
the register output to the return output. `FileReturn` computes the return,
requires a period, then appends `TF-0001`-style `tax_filings` row; the unique
`period_key` and pre-check refuse a duplicate. Filed return/register responses
show `status: filed`, `statusLabel: Filed · locked`, `position.filedLabel: yes
· locked` and attach `filing`; `tax_filings` update/delete triggers enforce
append-only evidence. `ReceivablesStore.SeedFixture` now also seeds the 19
fixture `operations.saleReceipts` alongside the 2 `operations.documents`
invoices, so the fixture register has 21 documents/475 bags/5,700.00.

**Deferred to the owning slices / divergences recorded.** Interactive links,
buttons and filed-state screens are the UI slice; chart-of-accounts ledger
postings and report documents are W4-06. Frame `39`'s `Open · day 1 of 31` is
a design date snapshot while runtime derives the day from its clock; the
frame's standard regime part labels are configured tenant data, not compiled
rates; frame `41`'s cash family `Count` was corrected from `455` to the 19
posted receipt documents (footer 21) while the bags check stays `455 + 20 = 475
sold`. No second ledger is created: the return and register are derived from
posted documents and only the filing lock row is stored.

### Day close, period close, signatures and audit trail (W4-05)

**Migration and tables.** Migration `0024 close_audit` adds seven tables:
`day_closes` (business-date key, status, attempt, as-of/close/reopen fields,
shop snapshot, frozen snapshot JSON and timestamps), append-only
`day_close_attempts` (unique business date + attempt, closer/time, bags and
money left/right/difference, snapshot JSON), append-only `day_close_reopens`
(reason, actor/time), `period_snapshots` (period key, start/end, status,
revision, mapping version `v2`, currency, debit/credit/difference,
receivables, documents/blockers JSON, close/reopen fields), append-only
`period_reopens`, append-only `report_signatures` (unique signature number,
kind, period start/end, revision, role, actor, signed time, unique
`(report_kind, period_start, revision, role)`) and append-only `audit_trail`
(actor, object, action, reason, document, kind, recorded time), with indexes
and no-update/no-delete triggers on `day_close_attempts`, `day_close_reopens`,
`period_reopens`, `report_signatures` and `audit_trail`. The tenant schema is
now **24 applied · 0 pending · 90 tables** (fixture-loaded Ashaiman 1060 KB in
backup smoke, 1052 KB in tenant smoke; fresh smokes 1060 KB for
configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
loadout/dispatch-day/approvals/sale-documents and 1068 KB for QA/recall-credit/
settlement/cashbook/receivables/payables/tax; fresh close smoke 1336 KB).

**Routes and permission contract.** Reads (`GET /close/day-close`,
`GET /close/day/:date` or `/close/day-close/:date`, `GET …/:date/proof`,
`GET …/:date/signatures`, `GET /close/periods`, `GET /close/period?month=`,
`GET /close/signatures?kind=&date=&month=`) require `Close.DayClose.Read`.
Day writes (`POST …/:date/close`, `POST …/:date/reopen` with `{ reason }`) and
period writes (`POST /close/period/close?month=`, `POST
/close/period/reopen?month=` with `{ reason }`, plus aliases under
`/reporting/period-close`) require `Close.DayClose.Write` + CSRF. Signature
preparation (`POST …/signatures/prepare` or `/close/signatures/prepare`) accepts
`Reporting.ReportSignatures.Prepare` or the documented `Reporting.TrialBalance.Read`
bridge (accountant); approval (`POST …/signatures/approve`) requires
`Reporting.ReportSignatures.Approve` (owner). Anonymous is `401 Session ·
signed out`; wrong role/missing CSRF is `403 Access · not permitted`; malformed
JSON is `400 Day close · unreadable` / `Period close · unreadable` / `Report
signature · unreadable`; legacy anonymous `GET /close/day-close/:date` keeps
the W0-05 fixture read for acceptance compatibility while authenticated calls
return the rich report. The 75-permission catalog and default bundle counts
53/12/3/12/3 are unchanged.

**Day close (`CloseStore`).** `GetDayClose(date?)` resolves the fixture day
(default current date) and derives both identities (`bags` produced =
sold + returned + rejected + on vehicle + undispatched; `money` loaded =
accounted − variance and accounted = cash + MoMo + credit + unsold, with
explicit `none`/`—` terms), positions, debtors tie, routes/runs/profit labels,
`documentsRead` (`Runs 2 · trips 2 · receipts 19 · invoices 2`) and blockers
from the stored day, posted documents, cash book and settlements. The money
targets list reads as a sum of positive amounts: `Cash collected`,
`MTN MoMo confirmed`, `On credit`, `Unsold stock returned` and the variance row
written as its direction — `Variance · short` with `+` when the rider is short,
`Variance · over` with `−` when over, `Variance` with `+ 0.00` when none — so
the rows add up to the right-hand total and the card never shows `− −85.00`
(CHIGA-D-125). Blocker
codes include `trips_not_settled` (open fixture trip/load-out), MoMo awaiting
confirmation, variances awaiting approval, uninvoiced credit sales, cash-box
uncounted, debtors tie mismatch and recall-credit missing. Status is `closed`
(`statusLabel: Closed HH:mm · period locked`, `statusBarLabel: Closed · locked`),
`blocked` (`Blocked HH:mm · {firstTrip} open`, `Blocked · {firstTrip} open`),
`balanced` (`Balanced HH:mm · not yet closed`) or `unbalanced`; `canClose` is
balanced and blocker-free. `CloseDay` refuses already-closed `409 Day close ·
already closed`, blockers `409 Day close · blocked`, unbalanced `409 Day close ·
not balanced`; it appends a `day_close_attempts` row (attempt increments),
freezes `day_closes` snapshot/status and appends `AuditTrailStore` `Day close
{date}` `Closed`. `GetDayProof` returns `Bags · attempt N` / `Money · attempt
N`, mapping `v2`, documents read, closed-by label, shop name and reopen
history. `ReopenDay` requires a reason (`422 Day close · reason required`, max
500), records `day_close_reopens`, sets the day open (the attempt remains), and
appends audit; a subsequent close increments attempt while keeping reopen
history. Accepted differences come from `money_reconciliation_acceptances`
joined to reconciliations inside the day, exposing account, counted, ledger,
difference, reason, acceptor and time.

**Period close (`CloseStore`).** `GetPeriodClose(month?)` resolves `yyyy-MM`
(or a full date) and defaults to the current month. It counts closed days from
`day_closes`, settled/total fixture trips in the month, reconciled/total
wallets from non-bank `money_accounts` with overlapping reconciliations and the
reconciliation gap, filed/total returns from `tax_filings` for the period key,
unbilled purchases from the payables register, debtors from the receivables
register, and derives trial debit/credit from stored day positions/cost so the
tie holds without a second ledger. Seven blockers are
`days_closed`, `wallets_reconciled`, `tax_return_drafted`, `trips_settled`,
`unbilled_purchases`, `trial_balance_difference` and `debtors_list` (label,
detail, state, `clear`). Status is `ready` when clear with no snapshot,
`closed`/`reopened` from the snapshot, otherwise `open`; `statusChip` reads
`Open · {daysClosed} of {daysInMonth} days`. `ClosePeriod` refuses already
closed `409 Period close · already closed`, blockers `409 Period close ·
blocked` or unbalanced `409 Period close · not balanced`; it stores a frozen
`period_snapshots` row with mapping `v2`, document counts, debit/credit/
difference, receivables and `revision = reopens.Count + 1`, and appends
audit. `ReopenPeriod` requires a reason (`422 Period close · reason required`),
refuses a non-closed period `409 Period close · not closed`, marks `reopened`,
appends `period_reopens` and audit; re-close increments the revision while
retaining reopen history. Invalid month is `422 Period close · month invalid`.

**Report signatures.** Kinds are `day_close_pack` (requires a date) and
`trial_balance` (requires a month and uses the period key); unknown kind is
`422 Report signature · kind invalid`; signatures require a closed report else
`409 Report signature · not closed`; missing date/month is `422 Report
signature · date required` / `422 Report signature · month invalid`. Prepare is
idempotent and records a `SIG-NNNN` row for the current revision; approve
refuses unprepared `409 Report signature · not prepared` and same-actor
approval `409 Report signature · same actor`, is idempotent on repeat, and
returns `statusLabel`, `awaitingApproval`, `signedOff`, prepared/approved rows
and history.

**Audit trail (`AuditTrailStore`).** `GET /audit` (alias `/audit/trail`, also
`/audit/`) requires `Reporting.Ledger.Read` (accountant; owner/QA/supervisor are
refused 403; anonymous `401 Session · signed out`), accepts `from`, `to` and
`limit` (default current month, inclusive dates; invalid period `422 Audit
trail · period invalid`; invalid/zero/negative limit `422 Audit trail · limit
invalid`; default 200, max 500) and returns `AuditTrailResponse` with period
label, `basis: Audit rows`, `statusLabel: Posted`, `proof` (latest closed
fixture day with activity, fallback latest closed day), rows newest first,
row/document counts, footer and checks. Rows merge stored append-only
`audit_trail` rows with derived projections: `Sale receipt/invoice` (`Posted`,
document number), `Credit note` (`Posted`, reason), `Settlement` (`Settled` or
variance pending, variance reason/approved) and `Approval` (humanized outcome,
reason). `RestoreRows` lets tenant snapshot restore delete and re-insert audit
rows under suspended/recreated triggers.

**Reporting (`ReportingStore`, W4-06).** No migration is added: reports are
derived on read from posted tenant documents, money movements, payouts,
payables, cost allocations, fixture runs and the day-close/signature tables at
mapping version `v3`. There is no journal table. All reporting routes require a
session (`401 Session · signed out` / `Session · expired`), accept only `GET`
(`405 Method · not available`), return `403 Access · not permitted` when the
session lacks the named grant, and render refusals as short state words.

- `GET /overview` (aliases `/close/overview`, `/reporting/overview`) requires
  `Overview.Read` and returns `OwnerMoneyViewReportResponse` for `?date=`
  (default latest day / current date): three positions (`stock`, `cash`,
  `debt`) with value, detail, basis and note; production runs with CPGB;
  money-in figures; blockers derived from trips, reconciliations and approvals.
  The fixture day derives in-stock `424340`, in-cash `537500`, in-debt `24000`,
  produced/rejected/good `1000/22/978`, blended CPGB `570`, revenue `570000`,
  COGS `266320`, gross `303680`, net `295180`; stock/cash/debt detail strings
  match frames 01/69 (for example `Cash 3,880.00 · MTN MoMo 1,495.00`).
- `GET /reports` (alias `/reporting/reports`) requires `Reporting.Reports.Read`
  and returns `ReportsCatalogueResponse` for `?date=`/`?asOf=`: three report
  documents (`customer_statement`, `day_close_pack`, `trial_balance`), their
  content/period/context/output words, `formats: ["html","csv","pdf"]`,
  `formatsLabel: "PDF · CSV"`, `customers[]` from posted sale documents and
  `periods[]`.
- Report documents: `GET /reports/customer-statement[/:customer]`,
  `GET /reports/day-close-pack[/:date]`, `GET /reports/trial-balance` (query
  `date`/`month`) and `GET /reports/documents/:kind` all require
  `Reporting.Reports.Read`; a customer path/query may be the code (`C-001`) or
  an exact customer name such as `Maame Serwaa Provisions`, resolved against
  the tenant customer master (`dispatch_customers`) or posted sale documents
  before the statement is built. `format` is `json` by default, or `html`, `csv`,
  `pdf`; other values refuse `422 Report · format invalid`; unknown `:kind`
  refuses `404 Report · document not found`. `html` returns
  `text/html; charset=utf-8`, `csv` returns `text/csv; charset=utf-8` with
  header `Section,Kind,Item,Value,Detail`, `pdf` returns `application/pdf`
  (`%PDF-1.4`, Helvetica/WinAnsi, pagination and `page N of M` footer). File
  formats carry `content-disposition: attachment; filename="…"` and
  `cache-control: no-store`; all three render the same
  `ReportDocumentResponse` model through `ReportDocumentRenderer` /
  `ReportPdfRenderer`. The HTML and PDF outputs share the report-document
  template of frames 68/69/70: header band with shop at left and uppercase
  document title, period and as-of line at right, thick rule, four-cell meta
  strip (`Period`, `Basis`, `Status`, `Currency`), optional banner, sections
  with note and rule, table header band, right-aligned numeric columns,
  total rows, sign-off cards and footer. HTML carries point-based print CSS
  (`@page{size:A4…}`), upper-case table headers and numeric cells marked
  `class="num"`; PDF uses Helvetica and Helvetica-Bold with filled header /
  total bands, per-cell shrink-to-fit, repeated header rows and page
  continuation headers on multi-page documents. Invalid date is
  `422 Report · date invalid`, invalid month `422 Report · month invalid`,
  reversed range `422 Report · period invalid`, missing day
  `404 Report · day not found`, unknown account `404 Report · account not
  found`.
- `GET /ledger`, `/ledger/accounts`, `/ledger/accounts/:code` (and
  `/reporting/ledger/...` aliases; query `asOf`/`to`/`date` for the list,
  `account`/`code` on `/ledger`, `from`/`to` for detail) require
  `Reporting.Ledger.Read`. The list returns accounts with non-zero closing
  balances (`9` for the fixture day) and mapping version `v3`; account detail
  defaults to `1200 Receivables`, returns opening/debit/credit/closing, party
  count and label, document rows with running balance, control checks (for
  receivables: open-items sum and oldest open age) and the empty note
  `— no movement · 0.00 moved nothing`. Fixture `1200` has `INV-0891` 144.00
  and `INV-0892` 96.00, closing `240.00`.
- `GET /trial-balance` (and `/reporting/trial-balance`) requires
  `Reporting.TrialBalance.Read`; `?date=` or `?month=` resolves the period, and
  the snapshot accumulates all postings from the beginning through the period
  end. Rows show the net closing side (debit **or** credit) and omit
  zero-closing clearing accounts; the fixture day has nine accounts, total
  debits = credits `1260660` minor (`12,606.60`), difference `0`, seven mapping
  rules and checks (`Double entry · both sides`, `Difference`, `Revenue · from
  sale documents`, `Payables · bills less payouts`, `Rider variance · in
  expense`, `Receivables · control account`, `Derived on read` / `no journal
  posted`, `Mapping` / `unproven`). It reads prepared/approved signatures from
  `CloseStore.GetReportSignatures("trial_balance", null, periodKey)`.
- `GET /statements` (and `/reporting/statements`) requires
  `Reporting.Statements.Read` and returns P&L (sales `570000`, COGS `266320`,
  gross `303680`, rider variance `−8500` separate, net `295180`, cost check
  `Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20`), balance sheet
  (assets `985840` = liabilities + equity `985840`, assets/liabilities/equity
  rows with `Equity` heading and `Net profit`), cash flow (opening, receipts,
  payouts, refunds, other, closing, note `No payout posted` when payouts are
  zero) and three checks. `periodStatus` reads `closed period` after the day
  closes, otherwise `unclosed period`. A payout on 2 December keeps debits =
  credits and moves cash/payables (`2100` −460260, cash + MoMo `307100`,
  payouts `230400`), proved by `ReportingTests`.
- Posting projection: sale documents (receipts/invoices credit sales),
  customer payments, credit notes, write-offs, cash movements (sale/transfer/
  adjustment; payment, payout and supplier payout kinds are not double
  counted), supplier bills (film, unbilled, tax), payouts (payables, cash/
  momo/bank, discount income), fixture runs (finished goods from film/unbilled),
  COGS from `sale_document_batches` quantity × unit cost and trip settlement
  variances. Every projection is balanced by construction; no journal is
  stored and `Mapping` stays `unproven`.
- Report document models: customer statement from `ReceivablesStore.GetStatement`
  (account, summary, invoices, aging, payment; file
  `statement-{lowercase customerCode}-{to}.pdf`); day-close pack from
  `CloseStore.GetDayClose` (bags, money with computed accounted total and
  variance note, positions, dispatch, accepted differences, sign-off; file
  `day-close-{date}.pdf`); trial balance from `GetTrialBalance` (accounts,
  checks, mapping, sign-off; file `trial-balance-{periodEnd}.pdf`). The
  canonical fixture day-close pack accounts `6,155.00`, shows
  `Variance · 85.00 short · Value loaded out 6,240.00` and after close +
  accountant prepare + owner approve reads closed by Auntie Akos, prepared by
  Comfort Boateng and approved by Auntie Akos. Default role gates: owner
  `Overview.Read`, `Reporting.Reports.Read`, `Reporting.Statements.Read`;
  accountant `Reporting.Reports.Read`, `Reporting.Ledger.Read`,
  `Reporting.TrialBalance.Read`, `Reporting.Statements.Read`; supervisor and QA
  have no reporting read grant (owner lacks ledger/trial balance, tested 403).

**Snapshot.** `TenantSnapshot` now carries `auditTrail` (optional
`List<AuditTrailEntryRow>?`) and `ExportSnapshot` populates it; `RestoreSnapshot`
restores audit rows when `schemaVersion >= 24` (older snapshots leave them
untouched). `close` and `period` evidence rows are append-only; restore of the
snapshot is the deliberate backup/restore boundary. W4-06 adds no migration;
W5-01 migration `0025 rider handset` takes the schema to `25` with 91 tables
and changes the snapshot baseline to `schemaVersion: 25`.

**Rider handset (`RiderHandsetStore`, W5-01).** Migration `0025 rider handset`
adds append-only `dispatch_rider_stop_events` (`client_event_id` primary key,
`device_id`, `trip_no`, `stop_seq`, customer snapshot, `kind`, `payment_mode`,
`bags`, `amount_minor`, `reason`, `note`, `status`, `request_no`, `local_seq`,
`occurred_at`, `received_at`, `received_by`) with trip-stop and status indexes
and no-update/no-delete triggers. `GET /dispatch/rider/today` requires
`Rider.Today.Read` and resolves the active rider linked through
`dispatch_riders.account_login` (not a role name); `POST /dispatch/rider/stops/:stopId`
requires `Rider.Stops.Write` + CSRF. The default `rider` bundle carries exactly
`Rider.Today.Read`, `Rider.Stops.Write` and `Settlement.Trips.Read`; owner,
supervisor, QA and accountant do not hold handset capture (`403 Access · not
permitted`). `PUT /dispatch/riders/:code/account { accountLogin }` links an
existing access user and refuses an unknown account (`404 Rider · account not
found`) or an account already tied to another rider (`409 Rider · account
taken`).

- **Today.** `GetToday(login, date)` requires a linked active rider and rejects
  invalid dates (`422 Rider · date invalid`). With no date it picks the latest
  `loaded` load-out for that rider; for a date it picks the latest loaded trip,
  ordered open first and settled last (`404 Rider · no trip` when none). Each
  stop row carries the load-out snapshot (`plannedBags`, `unitPriceMinor`,
  `plannedValueMinor`, `creditLimitMinor`, `creditAvailableMinor`), derived
  status (`to_record`, `recorded`, `skipped`, `pending_approval`), recorded or
  pending labels, `countedAsServed` and skip reason. The response exposes the
  fixed three skip reasons (`Shop closed`, `Owner absent`, `Refused delivery`)
  and cash/MoMo/credit money totals; a settled trip reads its posted
  settlement totals and outcomes.
- **Capture.** `RecordStop` validates `clientEventId` (required, max 120),
  `deviceId` (max 80), note (max 500), stop id `<tripNo>:<sequence>`, rider
  ownership (`422 Stop · not on trip`), lock (`422 Trip · locked` when a
  settlement exists), duplicate event (`duplicate: true`, no second row),
  already captured stop (`409 Stop · already recorded`), kind `sale`/`skip`,
  mode `cash`/`momo`/`credit`, bags 1..planned, and canonical skip reason
  (`Stop · event required/invalid`, `Stop · device invalid`, `Stop · note too
  long`, `Stop · not found`, `Stop · kind invalid`, `Stop · mode invalid`,
  `Stop · bags invalid`, `Stop · reason required/invalid`; malformed JSON `400
  Stop · unreadable`). A credit sale whose amount exceeds the stop's
  `creditAvailableMinor` creates or reuses one pending `dispatch_credit_requests`
  row (`source: rider_offline`, `status: pending`, requested bags/minor, limit,
  limit-used-after, over-limit) and stores the event as `pending_approval`; the
  response is `201` with `accepted: false`, `pending: true`,
  `resultCode: credit_approval_pending`, `resultLabel: Pending approval`,
  `message: Stop stays open · not counted as served`, the `CR-0001`-style
  request number and the refreshed `today` payload. Cash/MoMo sales and skips
  return `accepted: true`, result code `recorded` or `skipped`, and money
  totals include only recorded events.
- **PWA vault and outbox.** `public/app.js` mounts the rider handset for
  `?role=rider&tenant=<tenant>`. Setup takes two matching six-digit PIN entries,
  derives a PBKDF2-SHA256 KEK (600,000 iterations, 16-byte salt), generates a
  random 256-bit DEK, wraps it with AES-GCM-256 (12-byte IV, AAD
  `chiga.rider.dek`), and stores only
  `{version, salt, iterations, iv, wrapped, failures, label, shopLabel,
  riderLabel}` under IndexedDB `chiga-rider` `meta`. The trip cache and each
  outbox event are sealed with AES-GCM-256 under the DEK with a fresh 12-byte
  IV and AAD equal to the record id, under `records`. The PIN and any PIN hash
  are never stored; the failure counter is a plain integer used only to enforce
  the five-attempt wipe. A wrong PIN increments `failures`; the fifth clears
  `meta`, `records` and every Cache Storage entry and returns to the shell.
  Hiding the page drops the DEK, trip and in-memory events and returns to the
  unlock gate while preserving the sealed queue count. Offline captures append
  sealed events locally (pending credit when amount exceeds available credit)
  and render the frame's stop, skip, capture, sync and pending cards.
  `riderFlushQueue` sends the sealed outbox to `/dispatch/rider/sync` with
  `clientVersion` and the handset's generated `dev-` id; a `401` pauses on
  `Session · expired`, an unsupported version pauses on `Update · required`
  and both keep the sealed queue (`103`); a conflict result stores one sealed
  `conflict.<clientEventId>` record and drops the late event from the outbox
  (`105`); a revoked/wiped answer posts the wipe acknowledgement, clears vault,
  trip, queue, conflicts and device id and shows `104`; accepted and duplicate
  results delete only their own outbox record and refresh the sealed trip from
  `payload.today`.
- **Rider sync and devices (`RiderHandsetStore`, W5-02).** Migration `0026
  rider sync` adds `dispatch_rider_devices` (`device_id` primary key,
  `rider_code`, `rider_name`, `label`, `platform`, `app_version`, `status`,
  `registered_at`, `last_seen_at`, `revoked_at`, `revoked_by`,
  `wipe_requested`, `wipe_requested_at`, `wipe_requested_by`, `wiped_at`) and
  append-only `dispatch_rider_stop_suggestions` (`client_event_id` primary key,
  device/trip/stop/customer snapshots, kind/mode/bags/amount, reason, note,
  `local_seq`, `occurred_at`, winner snapshot — `winner_client_event_id`,
  `winner_device_id`, `winner_status`, `winner_bags`, `winner_payment_mode`,
  `winner_amount_minor`, `winner_recorded_label` — `status`, `received_at`,
  `received_by`) with rider/status and trip-stop/status indexes and
  no-update/no-delete triggers, taking the schema to `26` with 93 tables and
  the snapshot baseline to `schemaVersion: 26`. `Sync` checks the client
  version before resolving a rider so an out-of-range build pauses without a
  write; a supported version registers or refreshes the device, applies events
  in order through `RecordStop`, turns `Stop · already recorded` into the
  conflict suggestion, and refuses a revoked/wiped device before any event is
  applied. `RevokeDevice` defaults `wipe` to true, records actor/time and
  leaves posted events untouched; `AcknowledgeWipe` closes the wipe and is
  idempotent. The device list and revoke endpoints sit behind the supervisor
  write bridge (`Dispatch.LoadOut.Read` / `Dispatch.LoadOut.Write` or
  `Dispatch.Riders.Write`) so frame `66 Devices · rider handsets` on
  `02 Supervisor` is operable by that role.
- **Divergence from the reference parity note.** The reference water ADR-228
  describes AES-KW wrapping and 6–8 digit PINs; Chiga uses AES-GCM wrapping of
  the DEK and enforces exactly six digits to match the drawn six-box frames and
  the frame's stated minimum (`decision-log.md` CHIGA-D-056).

## Ashaiman Tuesday fixture and acceptance gate (W0-05)

`docs/product/fixtures/ashaiman-tuesday.json` is the canonical fixture copied
unchanged from the approved product fixture (SHA-256
`dc27ec10eabb5290bbac8d0f619b81611cdf6e83203719b2f4cb9a74a825bfc8`). The tenant
DO stores one normalized day from it in migration `0005 fixture_day`:

- `fixture_days` — `business_date` key, fixture/version/currency/loaded_at, both
  day identities, value-loaded/cash/MoMo/credit/unsold/variance, money positions,
  debtors total, closing depot bags, P&L fields and blocker inputs (wallet and
  cash reconciliation counts);
- `fixture_runs` — `R-0411` / `R-0412` with produced/rejected/good, film grams
  per bag, total run cost, cost per good bag, expiry, film consumed/value;
- `fixture_trips` — `T-1201-A` / `T-1201-B` with rider, vehicle/type, route
  name/version, stop counts, loaded/sold/returned bags, money terms, variance
  reason/settled/approver/note;
- `fixture_debtors` — both debtor rows (`INV-0891`, `INV-0892`).

**Loader validation (`FixtureStore.Load`):** the loader refuses a document that
is not JSON (`400 Fixture · unreadable`), is not `ashaiman-tuesday` version 1 or
lacks expected blocks (`400 Fixture · not recognised`), or does not tie
(`422 Fixture · does not tie`): A `1000 = 475 + 45 + 22 + 0 + 458`, B
`624000 = 615500 − (−8500)`, accounted sum, debtors total = in debt, closing
depot = undispatched + returned, `revenue − cogs = gross`, `gross + variance =
net`, each run `good = produced − rejected` with positive total/cost matching its
denominator, and trip sum partitions against `expected.dispatch`. A refusal
writes nothing; a repeat load replaces that business date idempotently.

**Acceptance gate (`scripts/assert-day.py`):** `--acceptance` reads the canonical
fixture and compares the tenant API answer for `2026-12-01`. It holds **35
checks**: 11 day-close identities, 6 dispatch partition checks, 2
run-cost-denominator checks and 16 fixture acceptance figures. Empty sets print
`not evaluable` (`n/a`), never a silent pass; acceptance requires exactly 35
checked, 0 failed and 0 not evaluable. `scripts/load-ashaiman.py` sends the
canonical document; `scripts/run-acceptance.mjs` starts fresh `workerd` with
temporary persistence, loads the fixture, runs `assert-day.py --acceptance`,
then posts an unreadable and an untied fixture and proves the stored day is
unchanged.

## Shell, static assets and origin policy (W0-04)

`public/` holds `index.html`, `app.css`, `screens.js`, `app.js`, `sw.js`,
`manifest.webmanifest`, `icons/` (192 and 512 PNG plus Apple touch icon),
`_headers` and `_redirects`.
`app.js` boots the session/login/rail flow and `screens.js` renders the
API-backed product screens; `/login` shows frame 58 and `/setup` shows the
four-step onboarding wizard. Step 2 (`Owner`) asks for `First name`, `Last name`,
`Phone or email`, `Email`, `Email code` with a `Send code` button
(`POST /api/v1/public/onboarding/email`) and `Password`; an email-code or
owner-email refusal returns the wizard to step 2 (CHIGA-D-140).
Since CHIGA-D-157 the shell is served by Cloudflare's asset store, and since
CHIGA-D-159 no page load invokes the Worker: `assets.not_found_handling` is
`"single-page-application"` and `assets.run_worker_first` is the selective
pattern list — every `ShellPolicy` bypass prefix and its wildcard (`/api`,
`/health`, `/passport` and `/*`; the retired identity-server prefixes `/bff`,
`/connect` and `/.well-known` were removed by CHIGA-D-158 and are ordinary
client routes now). Cloudflare's asset store answers static files directly
(free and unlimited, no Worker invocation, no `x-request-id`) and every other
`GET`/`HEAD` path with `index.html` from the single-page-application fallback,
carrying the headers from `public/_headers`. `public/_redirects` proxies
`/index.html` to `/` with a `200` so the shell document is a direct 200 (the
default auto-trailing-slash HTML handling would 307 it, and the service worker
precache cannot store a redirected response):

| Path | Answer |
| --- | --- |
| `/` | shell document `200 text/html` from the asset store (`_headers` policy) |
| `/index.html` | shell document `200 text/html` from the asset store through `_redirects` (`/index.html / 200` — no redirect) |
| `/app.js`, `/screens.js`, `/app.css`, `/sw.js`, `/manifest.webmanifest`, the three icons | static file from the asset store, never the Worker; content types and cache policy from `_headers` |
| `/login`, `/roles`, `/owner/overview`, `/platform`, `/setup`, other extensionless routes | shell document `200 text/html` from the asset store's single-page-application fallback (no Worker invocation, `_headers` policy) |
| missing path (`/missing.js`, `/icons/missing.png`) | shell document `200 text/html` from the SPA fallback — no longer a `404` (D-008 relaxed, CHIGA-D-159); a missing `/icons/*` path keeps the `/*` no-cache policy because the immutable rules name the three shipped icon files exactly |
| `/api`, `/health`, `/passport` | Worker first (`run_worker_first`); API Router only; unknown paths are `404`, never the shell |
| other methods on shell paths (`POST /login`) | `405` from the asset layer, never the Worker |

`scripts/shell_policy.py` reads `ShellPolicy.cs` and refuses drift in both
Wrangler configs, `public/_headers` and `public/_redirects` (`ui` gate and
`preflight-deploy.py`); `scripts/smoke-access.mjs` asserts the boundary on
`workerd`. `Worker.FetchAsync`'s `ServeShellAsync` shell fallback remains as
defense-in-depth but no current route reaches it.

`ShellPolicy` (in `Chiga.Core`) is the single source for the cache boundary and
headers:

| Path | `Cache-Control` |
| --- | --- |
| `/api`, `/health`, `/passport` | `no-store` |
| `/`, `/index.html`, `/app.js`, `/screens.js`, `/app.css`, `/sw.js`, `/manifest.webmanifest` | `no-cache, must-revalidate` |
| the three icon files under `/icons/` | `public, max-age=31536000, immutable` |

Every non-101 response carries `Content-Security-Policy` (`default-src 'self'`;
`script-src 'self'`; `style-src 'self' 'unsafe-inline'`; `img-src 'self' data:
blob:`; `font-src 'self'`; `connect-src 'self'`; `worker-src 'self'`;
`manifest-src 'self'`; `object-src 'none'`; `base-uri 'self'`;
`form-action 'self'`; `frame-ancestors 'none'`), `X-Content-Type-Options:
nosniff`, `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY` and
`Permissions-Policy: geolocation=(), microphone=()`, plus HSTS on HTTPS only.
Worker-generated responses get these headers (and `x-request-id`) from
`Worker.WithOriginHeaders`; asset-store responses — static files and the SPA
fallback alike — get them from `public/_headers`, where
`Strict-Transport-Security` is unconditional (browsers ignore it over local
HTTP) and `x-request-id` is absent because the Worker never ran. In
`public/_headers` each of the three icon rules detaches `Cache-Control` before
setting the immutable value, so the `/*` no-cache value is not joined; naming
the files exactly keeps a missing `/icons/*` SPA fallback on the no-cache
policy.
Responses from Durable Object stubs and ASSETS have immutable Fetch headers, so
`Worker.WithOriginHeaders` copies headers into a mutable `CfHeaders`
(preserving individual `Set-Cookie` headers), strips hop-by-hop transport
headers and stale `ETag`/`Last-Modified` validators on mutable shell assets,
adds the origin headers and returns a streaming response.

`sw.js` precaches the nine static shell entries (`/`, `/index.html`, `/app.js`, `/screens.js`,
`/app.css`, `/manifest.webmanifest`, three icons); `/index.html` is a direct 200
through `_redirects`, so the precache stores a non-redirected response. `/api`, `/health` and
`/passport` bypass the worker entirely and are never cached (the retired
identity-server prefixes `/bff`, `/connect` and `/.well-known` were removed
from both lists by CHIGA-D-158, and `/passport` joined the service worker's
list there so a passport navigation can never overwrite the cached shell). Navigations and static fetches try the network first and fall
back to the cached shell only when offline, so a rebuilt shell replaces a
cached one without waiting for a cache bump. A new worker takes over as soon as
it installs (`skipWaiting`), deletes the older `chiga-shell-*` caches on
activate, claims its windows, and navigates open signed-out access windows
(`/platform`, `/login`, `/setup`) once so a stale sign-in cannot linger;
signed-in windows show `Update available` and only the operator's `Reload`
reloads on `controllerchange` (CHIGA-D-135). No ledger data is embedded in the
shell.

The platform rail carries `Tenants`, `Alerts`, `Errors`, `Health`, `Telemetry`,
`Backup`, `Verification`, `Mail` and `Settings` (CHIGA-D-136 · CHIGA-D-138).
`app.js` reads `GET /api/v1/public/platform-notice` at bootstrap and prepends a
`.platform-notice` strip above every shell: the announcement text when set and
the maintenance line while maintenance is on. `/setup` reads
`GET /api/v1/public/onboarding-policy`: in `invite` mode step 1 adds an
`Invite code` field; in `closed` mode the wizard shows one `New shop · closed`
card with an `Access` button instead of the step form (CHIGA-D-138).

### Compact shell · phone-first layout (CHIGA-D-122 · CHIGA-D-124 · CHIGA-D-127)

Below 1024px (CSS `max-width: 1023px`) every non-rider role runs the compact
shell instead of the rail, built from the FigCraft frames in
`designs/mobile/chiga-mobile.figcraft` (390 × 844: Overview, More sheet,
Day close cards, Access, Setup). `render()` chooses it from `compactShell()` and the
breakpoint listener re-renders on resize; on desktop (≥ 1024px) the rail,
header and tables are unchanged and the compact pieces are not rendered.

- a sticky wordmark bar (no menu button — the More tab is the menu) and the
  screen header below it carry the title, shop and date once;
- a floating tab bar (card radius `--radius-card`): the role's
  `ROLES[*].tabs` (at most four) with an inline SVG icon above the label, plus
  a three-dot `More` tab, the active tab on `--radius`; the rider phone shell
  keeps its own three text tabs (`Today` · `Stops` · `Cash`); while an input,
  select or textarea has focus the shell carries `typing` and the bar steps
  aside for the on-screen keyboard;
- `More` opens a sheet (`role="dialog"`, `aria-modal="true"`): X close,
  `Pinned` (the role's pinned screen), `All` with one captioned card per rail
  group (Setup keeps its disclosure), the current screen marked
  `aria-current="page"`, and Sign out. The main content is
  `inert` while it is open; focus goes to the close button and returns to the
  `More` tab; scrim, X and Escape close it; it opens scrolled to the current
  screen. Icons: `ICONS` (tabs, More, Close) and `GROUP_ICONS` fallbacks;
  the sheet top, its cards and the bar use `--radius-card`; the close button
  and Sign out use `--radius` (CHIGA-D-126);
- the shared `toolbar()` adds `‹` / `›` day steps (`aria-label` Previous day /
  Next day) around the business-date input on compact screens;
- the content is laid out for a thumb: two-column stat cards, `.data-table`
  tables as stacked cards (every `td` carries `data-label` from its column,
  stamped by `table()` in `screens.js`), 44px controls and 16px input text
  (no iOS zoom on focus), full-width fields, wrapping status strip, safe-area
  padding under the bar;
- `/login` and `/setup` stretch their cards to the phone width
  (`align-items: stretch` overrides the desktop grid's `align-items: start`):
  `/login` shows the sign-in card first and the shop card second; `/setup`
  shows the four steps as a card above the full-width step form, with the
  step chip and the 44px fields (CHIGA-D-127);
- the two asides do not share content: the sign-in card carries the wordmark,
  the shop name and lines (“Runs · Stock · Routes · Cash”, “Access is issued
  by the owner”) and the New shop button; the Setup aside holds only
  `setup-progress` — the “Steps” caption and the four-step list — at every
  width (CHIGA-D-128);
- `/setup` is not a tenant surface: `navigateTo('/setup')` appends no
  `?tenant=`, a tenant query that arrives on `/setup` is replaced out of the
  URL and the route reads no shop's branding. After “Open the shop” the
  wizard redirects to `/login?tenant=<new code>&created=1`.

`sw.js` cache name is `chiga-shell-v15`; `scripts/ui-contract.py` checks
every `tabs` entry is a rail screen of its role and that no role lists more
than four.

### Accessibility and frame parity (W6-05)

W6-05 is a gate pass, not a contract change: all 126 data-plane routes and
schema 28 / 96 tables are unchanged. The shell copy for the six roles stays in
`src/Chiga.Worker/public/app.js` and `app.css`; the platform rail now carries
the six frame items (`Tenants`, `Tenant health`, `Alerts`, `Health`,
`Telemetry`, `Backup`). Accessibility fixes are contrast-token alignment
(`--fg #0a0a0a`, `--muted #f5f5f5`, `--muted-fg #52525b`), `h1` phone and rider
trip headings, `aria-current` on the pinned action, input `:focus-visible`
outlines, focus restoration after rail/tab/Setup/overlay transitions, Escape
dismissal returning focus to the invoking stop action, and the existing
`prefers-reduced-motion` guard. `node scripts/run-pwa-tests.mjs
specs/a11y.spec.mjs` runs the seven axe/keyboard/reduced-motion/contrast tests;
`python3 scripts/parity-audit.py` proves all 126 frames have current-id,
rendered parity records with no missing or invented verdict row. No Worker
route, refusal word or binding changed.

## Snapshot

`TenantSnapshot { format: 1, tenant, schemaVersion, takenAt, tenantMeta: [...],
auditEvents: [...], auditTrail?: [...] }`; `schemaVersion` is 29 after
migration `0029 ops_request_errors` (W5-01 raised it to 25, W5-02 to 26,
W6-02 to 27 and CHIGA-D-130 to 29). `ExportSnapshot` includes the append-only audit
trail rows; `RestoreSnapshot` re-inserts them when `schemaVersion >= 24` and
leaves them untouched for older snapshots. `backup_checks` is operational
history inside the DO and is not rewound by restore, so the last backup and
restore verification survive the restore. Access (`access_*`), fixture
(`fixture_*`), configuration (`configuration_*`, `money_accounts`) and rider
stop event tables are not yet in snapshot format 1; restore leaves them
untouched. The W4-05 backup smoke proves the audit trail is restored with the
schema-24 snapshot (removing a post-backup probe row and restoring the row
count), the W5-01 backup smoke proves the schema-25 snapshot roundtrip, and the
W0-05 backup smoke still proves the fixture acceptance day survives while
another tenant has no fixture day (`404 Fixture · not loaded`). The W6-04
data-safety slice adds the full export format 2 alongside this snapshot: format
2 carries every schema-owned table (all 96, including access, fixture,
configuration, ledger and rider event rows) with a SHA-256 checksum and is the
portable backup/restore boundary for a fresh tenant object; format 1 stays the
R2 snapshot contract above for older snapshots.

## Local harness

```sh
dotnet build Chiga.slnx
dotnet test tests/Chiga.Tests/Chiga.Tests.csproj
python3 scripts/load-ashaiman.py --base-url http://127.0.0.1:8799 --tenant ashaiman
python3 scripts/assert-day.py --acceptance --base-url http://127.0.0.1:8799 --tenant ashaiman
node scripts/run-acceptance.mjs
node scripts/smoke-backup.mjs
node scripts/smoke-tenant-do.mjs
node scripts/smoke-access.mjs
node scripts/smoke-configuration.mjs
node scripts/smoke-products.mjs
node scripts/smoke-pricing.mjs
node scripts/smoke-dispatch.mjs
node scripts/smoke-production.mjs
node scripts/smoke-costing.mjs
node scripts/smoke-qa.mjs
node scripts/smoke-batch.mjs
node scripts/smoke-recall-credit.mjs
node scripts/smoke-stock.mjs
node scripts/smoke-stock-count.mjs
node scripts/smoke-loadout.mjs
node scripts/smoke-dispatch-day.mjs
node scripts/smoke-settlement.mjs
node scripts/smoke-approvals.mjs
node scripts/smoke-sale-documents.mjs
node scripts/smoke-cashbook.mjs
node scripts/smoke-receivables.mjs
node scripts/smoke-payables.mjs
node scripts/smoke-tax.mjs
node scripts/smoke-close.mjs
node scripts/smoke-reporting.mjs
node scripts/smoke-rider.mjs
node scripts/smoke-passport.mjs
node scripts/smoke-ops.mjs
node scripts/smoke-telemetry.mjs
node scripts/smoke-backup-admin.mjs
python3 scripts/ui-contract.py
node scripts/run-ui-tests.mjs
python3 scripts/copy-audit.py
sh scripts/ci.sh all
```

### Local host dev (dotnet + Wrangler)

`./scripts/dev.sh` runs the worker on the host without a container: it builds
`src/Chiga.Worker/Chiga.Worker.csproj` with `dotnet build` when the wasm bundle
is missing or stale, then runs `npx --yes wrangler dev` in
`src/Chiga.Worker` against `wrangler.jsonc` on `http://127.0.0.1:8787`
(`CHIGA_PORT` overrides the port, `CHIGA_STATE_DIR` overrides
`src/Chiga.Worker/.wrangler/state`), and seeds the fixture and demo accounts
with `scripts/seed-local.mjs` once `/health` answers. `dotnet build
src/Chiga.Worker/Chiga.Worker.csproj -t:WranglerDev` is the SharpFlare MSBuild
equivalent of the run step; `dotnet run` is not applicable to the wasm worker
(`NWSDK052`, no `index.html`). `wrangler.jsonc`'s `build.command` rebuilds the
worker on changes to the watched worker C# files (`Chiga.Core` edits need a
manual `dotnet build` and restart); `public/` assets are served live. Local Durable Object SQLite, KV, R2 and queue state
lives under `.wrangler/state`. Full commands and settings are in
[`docs/product/local-dev.md`](local-dev.md).

The tenant smoke starts `wrangler dev` on a free port with a temporary
persistence directory, then asserts worker health, migrations, tenant isolation,
R2 backup → mutate → restore, queue delivery, WebSocket echo, and the cron
trigger. It prints `SMOKE PASS — tenant isolation, migrations, restore, queue,
websocket and cron`.

The access smoke exercises bootstrap once, invalid credentials, cookie flags,
no token in the body, cross-tenant session isolation, default bundle counts
53/12/3/12/3, the 75-permission catalog, custom `batch-reader`, grant refusal
for an unheld permission, member assignment, the 401/403 matrix for every role,
CSRF refusal, sign-out, and revocation. It prints `SMOKE PASS — bootstrap,
cookie session, CSRF, 401/403 matrix, roles, grants, members, logout and
revoke`.

The configuration smoke starts fresh `workerd`, proves onboarding validation
refusals/201/duplicate 409, owner grants, anonymous and CSRF gates,
effective-dated settings (future row, same-date correction, blank value and
refusals), the blank six-class retention register and import block, 0/36-month/
unknown-class/invalid-date refusals, blank row acceptance, six 72-month
configurations and shortening reason refusal/append, then prints `CONFIGURATION
SMOKE PASS`.

The products smoke starts fresh `workerd`, signs in the onboarded owner, proves
product-line list/get/create/change and grammar refusals, product list/get/
create/update and SKU/volume/shelf-life refusals, the 25 form controls across
`96`–`98` against the real API, tax-rate-code existence through W1-03, and line
`in use`/tax-rate resolution, then prints `PRODUCTS SMOKE PASS`.

The pricing smoke starts fresh `workerd`, signs in the onboarded owner, proves
price-list list/create/overlap/supersede and tier/scope separation, tax-rate
ordered parts, sum-of-parts, overlap/close and fixed/percent refusals, and
credit-terms append-only history, correction reason and `as_of` in-force read,
then prints `PRICING SMOKE PASS` (schema 16/0 · 61 tables; 656 KB after the
pricing rows on a freshly onboarded shop).

The dispatch smoke starts fresh `workerd`, onboards a shop and signs in the
owner, proves anonymous/CSRF gates and the five dispatch grants, creates two
access users for rider accounts, then proves customer list/get/create and
refusals, vehicle list/get/create and refusals, rider hire/correct/link/
account-uniqueness/retire-with-reason/reactivate and refusals, and route
create/append-version/version-window/duplicate-stop/missing-customer refusals
with ordered stops and latest-version list totals. It prints `DISPATCH SMOKE
PASS` (schema 16/0 · 61 tables; 656 KB after customers, vehicles, riders and
routes on a freshly onboarded shop).

The production smoke starts fresh `workerd`, onboards a shop and signs in the
owner; proves anonymous reads `401 Session · signed out`, the owner's read-only
production grant, film-norm `404 Run · film norm not configured` before
settings and `200` after effective settings, supervisor creation and sign-in,
CSRF refusal, run create/duplicate/bad-reject/unknown-product refusals,
material issue MI-1201-2 (224,700 minor, WIP 0, 61.386 g/bag, 2.3% flagged),
duplicate/identity refusals, R-0411 film 61.616 g/bag and 2.7%, six-state
append-only transitions with jump/submit-twice/issue-after-submit refusals, and
list totals (2 runs, 1,000 produced, 22 rejected, 978 good, 445,800 cost). It
prints `PRODUCTION SMOKE PASS` (schema 16/0 · 61 tables; 656 KB on a freshly
onboarded shop after runs, issues and norm settings).

The costing smoke starts fresh `workerd`, onboards a shop and signs in the
owner. It proves anonymous 401 gates; owner rate-card list/create,
CSRF/malformed/overlap/field refusals, `as_of` windows and a next-day ECG rate
change; reject reasons' four lazy defaults, owner write refusal, supervisor
CSRF/malformed/unknown-code refusals, relabel and run-label snapshot; supervisor
run creation with mandatory reason-coded rejects; material issues;
`cost-lines/from-issues` idempotence; typed rate-card and allocation lines;
R-0411/R-0412 totals `273,840`/`283,620` and CPGB `560`/`580`; next-day ECG
`150`; and the submitted run refusing cost append and from-issues (`422 Run ·
submitted`). It prints `COSTING SMOKE PASS` (schema 16/0 · 61 tables; 656 KB on
a freshly onboarded shop after rate cards, runs, issues, cost lines and
rejects).

The QA smoke starts fresh `workerd`, onboards a shop, signs in the owner and
creates a supervisor (write/submit) and a QA user (`Production.Releases.Manage`
only). It proves anonymous 401 gates; owner/supervisor cannot write specs or
release/hold and QA cannot post production runs; QC spec malformed/refusals,
gates/culture requirements, duplicate product, list/get, and `qa-reasons` five
labels; release CSRF/malformed/spec mismatch/future sample/failed gate/missing
micro refusals; a valid 13-check release snapshots gates and culture due times,
stamps expiry from release date + 90 days, and sets the run released; a spec
correction keeps the signed checklist snapshot; hold/unknown-reason refusals,
hold → release-from-held → hold → reject, status filters and terminal refusals.
It prints `QA SMOKE PASS` (schema 16/0 · 61 tables; 664 KB on a freshly
onboarded shop after the spec, run, costs and QA decisions).

The batch smoke starts fresh `workerd`, onboards a shop and creates supervisor
and QA users plus four customers (one without a phone). It proves anonymous
401 gates; owner/QA cannot allocate and owner/supervisor cannot raise recall or
post notices; QA release creates the batch snapshot; allocation lineage,
customer snapshot, duplicate stop, customer-not-found, budget and kind
refusals; the trace partition (`459 + 30 = 489` disposed, 30 depot) and frame
checks; recall role/CSRF/malformed/reason refusals; the `RC-0001` snapshot
custody rows and `Check · 489 bags × 5.60 = 2,738.40`; duplicate recall and
allocation-after-recall refusals; notice register states (`not yet`, `no
phone`, `record the visit`), customer-wide told cover, unreachable check,
returned/written-off recovery and refusals; a second batch `B-0412-B` raises
`RC-0002` at its own CPGB 580 (`2,836.20`) with 16 delivered and 473 depot.
It prints `BATCH SMOKE PASS` (schema 16/0 · 61 tables; 656 KB on a freshly
onboarded shop after two batches, recalls and notices).

The recall-credit smoke starts fresh `workerd`, onboards a shop, creates
supervisor, QA and accountant users, configures a 20% inclusive VAT rate and
the frame batch with an invoice stop (200 bags) and cash stop (259 bags). It
proves close and credit role/CSRF/401 gates; owner/supervisor/accountant close
403 and owner/QA credit 403; close pending/unaccounted and credit before-close
refusals; the notice register told and recovery outcomes (401 returned, 58
written off); close stamps actor/time and refuses a repeat; day close is
unblocked while the recall is open and blocked with `recall_credit_missing`
after closure; notice after close is refused; credit posts `CN-RC-0001-01`
(200 bags, 1,120.00, tax 186.67, loss 1,120.00) and `RF-RC-0001-02` (259 bags,
1,450.40, tax 241.73, refunded 1,450.40, loss 1,450.40), both money checks and
`459 bags × 5.60 = 2,570.40 loss at cost` hold, repeat credit 409, and the
day-close blocker clears. It prints `RECALL CREDIT SMOKE PASS` (schema 16/0 ·
61 tables; 656 KB on a freshly onboarded shop with the fixture day, two stops,
notices and credits).

The stock smoke starts fresh `workerd`, onboards a shop, signs in the owner,
creates supervisor and accountant users, records a supplier and a 32.0 kg film
delivery at 72.00 (2,304.00), proves role/CSRF/malformed refusals, creates a
production run and a 31.0 kg issue that inherits lot cost 7,200 (value
223,200), refuses a further 2.0 kg issue as insufficient stock, verifies the
material day is store-only (2 movements, received 32, issued 31, on hand 1,
check `Check · 0.0 + 32.0 − 31.0 = 1.0 kg`), records supplier bill `FB-8841`
with lot evidence received 32 / issued 31 / on hand 1 / balances true /
coveredByBill true, verifies the linked delivery check, and reads the stock
position (`raw` lane 72.00, row 1.0 kg at 7,200 minor, totals). It prints
`STOCK SMOKE PASS` (schema 16/0 · 61 tables; 656 KB on a freshly onboarded shop
after supplier, delivery, issue and bill).

The stock-count smoke starts fresh `workerd`, onboards a shop, signs in the
owner and creates supervisor, QA and accountant users. It proves anonymous and
role/CSRF/malformed gates for counts and transfers; opening count `SC-0001` at
the depot (48.0 kg film at 72.00, 60.0 kg salt at 0), goods received 32.0 kg,
two runs and two released batches, the fixture stock position (`4,243.40`, five
lines, `503 bags · 18.5 kg`), the tie count `SC-0002` with both checks holding
and zero movements, the variance count `SC-0003` refused without a reason and
accepted with one (counted value `4,207.40` / `420,740` minor, difference
`(36.00)`, `18.0 kg` film position), append-only count triggers, stock transfer `ST-0001` moving batch
`B-0412-B` 30 bags depot → quarantine (`473 → 443` depot, `0 → 30` quarantine,
total `473 → 473`), paired movement legs, position custody `473`/`0`/`30`, a
finished count including quarantine, shortage and location refusals, and
transfer append-only triggers. It prints `STOCK COUNT SMOKE PASS` (schema 16/0
· 61 tables; 656 KB on a freshly onboarded shop after counts, deliveries, runs
and transfer).

The load-out smoke starts fresh `workerd`, onboards a shop, creates the twelve
frame customers, vehicle, rider, route version 1, supervisor and QA users,
records a 489-bag `B-0412-A` release and an effective 12.00 price. It proves
anonymous 401 and role/CSRF/malformed gates; `T-1201-A` FEFO allocation of
300 bags from `B-0412-A`, 12 credit bags for Maame (144.00) and 13 blocked
(156.00, over limit 100.00, 56.00 still available), 8 credit bags for Golden
(96.00, 54.00 available), `CR-0001` pending request, the approved value check
`Check 144.00 + 156.00 = 300.00 · 25 bags`, `422 Load-out · approval pending`
on confirm, and the list. It then refuses over-limit planned credit without a
load-out, adds route version 2 and proves `T-1201-A` still returns version 1,
Musah Ibrahim / GT-4521-24 and 12 stops; creates and confirms `T-1201-B` on
version 2 (repeat 409); and creates an offline `T-OFFLINE` stop whose 4-bag
credit fits (48.00) but a 1-bag extra request is blocked (over limit 4.00)
with source `offline` and `CR-0002`. It prints `LOADOUT SMOKE PASS` (schema
16/0 · 61 tables; 656 KB on a freshly onboarded shop after one released
batch and three load-outs).

The dispatch-day smoke starts fresh `workerd`, onboards a shop, creates the
twelve Ashaiman customers and nine Afienya customers, two vehicles, two riders,
two routes, supervisor and QA users, releases `B-0412-A` (489 good bags) and
`B-0412-B` (31), and confirms load-outs `T-1201-A` (300 bags, 20 credit bags =
240.00) and `T-1201-B` (220 bags, FEFO split 189 `B-0412-A` + 31 `B-0412-B`).
It posts nineteen delivered stop allocations for `B-0412-A` (270 + 189 = 459
bags), sixteen `B-0412-B` delivered bags on `T-1201-B` and the two unsold
returns (30 and 15), then proves anonymous/QA role gates, `422 Dispatch · date
invalid`, `404 Batch · not found`, daily 2 trips / 2 vehicles / 21 planned /
19 served / 2 skipped / 520 loaded / 475 delivered / 45 returned / 624000 value
/ 24000 credit with all three checks holding, the `B-0412-A` delivery list (19
rows, 19 customers, 2 trips, 2 vehicles, 459 bags, 19 documents, first and last
rows, both checks), and purpose `Recall · RC-0001` after a QA recall. It prints
`DISPATCH DAY SMOKE PASS` (schema 16/0 · 61 tables; 656 KB on a freshly
onboarded shop after two batches, two load-outs and twenty-one allocations).

The settlement smoke starts fresh `workerd`, onboards a shop, prepares the two
frame trips (`T-1201-A` 300 bags with 20 credit bags = 240.00 and `T-1201-B` 220
bags with the FEFO split 189 `B-0412-A` + 31 `B-0412-B`), posts the frame batch
allocations and proves anonymous/QA/CSRF/owner-post refusals, `404 Settlement ·
not found`, `404 Settlement · not posted`, malformed `400 Settlement ·
unreadable`, the zero-variance `T-1201-A` document (300 loaded / 270 sold / 30
returned, 198000 cash + 102000 MoMo + 24000 credit + 36000 unsold = 360000
accounted, all three checks), the `T-1201-B` signed `−85.00` cash short (220 /
205 / 15, 190000 + 47500 + 18000 = 255500 accounted, 264000 loaded, reason
required, identity `2,555.00 + 85.00 short = 2,640.00`), repeat post 409, and the
daily projection (cash 388000, MoMo 149500, credit 24000, variance −8500). It
prints `SETTLEMENT SMOKE PASS` (schema 17/0 · 64 tables; 700 KB on a freshly
onboarded shop after two batches, two load-outs and both posted settlements).

The approvals smoke starts fresh `workerd`, onboards a shop, sets up the
Ashaiman frame customers, a vehicle, rider, route, released batch, supervisor
and a custom `credit-approver` role carrying `Dispatch.CreditOverride.Decide`.
It proves anonymous/role/CSRF/malformed gates; pending credit requests
`CR-0001`/`CR-0002` in the queue with checks; owner approval `AD-0001` turning
the blocked load-out `ready` with the 13 bags projected to cash (144.00 credit +
156.00 cash = 300.00 · 25 bags) and confirmable; repeat 409; decline without a
reason, with an invalid outcome, and self-approval refused; decline `AD-0002`
with reason and `cash_at_stop` projection while the limit stays unchanged;
decision document checks; a non-zero `T-1201-A` settlement resolved as `charged`
by `AD-0003` without netting (variance unchanged, settlement and daily status
`variance approved`); append-only triggers; final queue pending 1 / decided 3 /
held 1. It prints `APPROVALS SMOKE PASS` (schema 18/0 · 65 tables; 716 KB on a
freshly onboarded shop after two load-outs, decisions and one resolution).

The sale-documents smoke starts fresh `workerd`, onboards a shop with the two
frame customers and the frame `Sachet bag · 500 ml` product, releases
`B-0412-A` at cost per good bag 560 and posts a two-stop settlement (Maame 25
served with 12 credit bags, Golden 30 planned / 28 delivered / 2 returned with
8 credit bags). It proves anonymous 401 and read/write role gates; four live
documents `SR-1201-A01`, `INV-0891`, `SR-1201-A02`, `INV-0892` (2 receipts +
2 invoices, 53 bags, 636.00); `SR-1201-A02` 20 bags × 12.00 = 240.00, B-0412-A
allocation 20, cost 112.00, gross margin 128.00 and invoice link `INV-0892`;
`INV-0891` 12 bags × 12.00 = 144.00, limit 200.00 − 144.00 = 56.00 and receipt
link `SR-1201-A01`; repeat `POST /sales/documents` returns the first document
without adding a row; CN `CN-0001` (2 bags, 24.00) gives `Check · 144.00 −
24.00 = 120.00`, zero cash moved and other debtors 1 / 96.00; payment
`PAY-0001` (owner, MoMo, `MM-4502`, 120.00) allocates `INV-0891`, moves debtors
from 2 / 216.00 to 1 / 96.00, and links invoice and credit note; delivery list
uses the live receipt numbers; it prints `SALE DOCUMENTS SMOKE PASS` (schema
21/0 · 77 tables · 900 KB in the W4-02 full run).

The cashbook smoke starts fresh `workerd`, onboards a shop and loads the
canonical Ashaiman Tuesday fixture, then creates accountant and supervisor
users. It proves anonymous/role/CSRF/malformed gates; fixture cash book 3
accounts (`Cash box`, `MoMo · MTN 0244000001`, `Bank · GCB 0041`), 4 movements
(`RC-0301`, `RC-0303`, `MM-4471`, `MM-4488`), totals 5,375.00 and float above
target 1,295.00 with `1 of 3 accounts counted`; account opening `MTN-02`
(`Momo`, `0244000001`, float 200.00, `GHS`) and duplicate 409; paired transfer
`TR-0001` momo → bank 1,295.00 with two opposite legs (1,495.00 → 200.00, bank
0.00 → 1,295.00, total unchanged 5,375.00) and the three frame checks; open
reconciliation views; bank `RC-0004` zero-difference lock and momo `RC-0005`
zero lock with transfer reconciled-by; overlap 409 and locked-period
movement/transfer 409; `MTN-02` `MV-0001` 1,495.00, `RC-0006` counted 1,483.00
difference −12.00, lock and owner acceptance with accountant accept 403 and
repeat accept 409; and `MV-0002` Cash box +50.00 Adjustment → 3,930.00. It
prints `CASH BOOK SMOKE PASS` (schema 21/0 · 77 tables · 900 KB in the W4-02
full run).

The receivables smoke starts fresh `workerd`, onboards `Adom Nsuo Pure Water`
and loads the canonical Ashaiman Tuesday fixture (seeding `INV-0891`/`INV-0892`,
the three money accounts and locked day reconciliations), then creates
accountant/supervisor users, the two customers and route `ASH-01 Ashaiman`. It
proves anonymous/role/CSRF/malformed gates; the 1 Dec debtors register (two
customers, 240.00 owed in `Current`, limits 200.00/150.00, available
56.00/54.00, route `ASH-01`, credits 0.00 never netted, owner-view match); the
13 Dec overdue filter moving both to 1–30; statement frame 68 (opening 0,
invoiced 144.00, paid/credited/credit balance 0, closing 144.00, `INV-0891` due
8 Dec, aging 1–30 144.00, `MTN MoMo · merchant 0244000001`, prepared by `Comfort
Boateng · 13 Dec 2026`, footer `Chiga · Adom Nsuo Pure Water`); accountant
payment `PAY-0001` 200.00 MoMo `MM-4502` applying 144.00 with 56.00 unapplied
(cash effect 200.00, receivable effect 144.00, debtors 2 / 240.00 → 1 /
96.00), after which the register keeps C-001 listed at balance 0 / credit 56.00
while total owed stays 96.00 (`GH¢ 96.00 owed by 1 customer`, credits 56.00
never netted), the paid statement closes 0 with credit 56.00, and the 3 Dec
cash book shows momo +200.00 and movement `PAY-0001` kind `receivable_payment`
with balance 1,495.00 → 1,695.00; `CN-0001` (1 bag, 12.00) on `INV-0892`;
owner-only write-off `WO-0001` 10.00 (malformed 400, no-CSRF 403, accountant
403, over-write-off 422), outstanding 84.00 → 74.00, invoice link and check
`Check · 96.00 − 12.00 − 0.00 − 10.00 = 74.00`, final debtors 74.00 owed /
56.00 credit, Golden statement credited 12.00 / written off 10.00 / closing
74.00 / aging 1–30 74.00; locked-period payment `409 Cash book · period
locked` leaves `PAY-0002` absent. It prints `RECEIVABLES SMOKE PASS` (schema
21/0 · 77 tables · 900 KB in the W4-02 full run; schema 22/0 · 82 tables · 960 KB
at W4-03).

The payables smoke starts fresh `workerd`, onboards a shop and loads the
canonical fixture (seeding suppliers, nine supplier bills, accounts and
invoices), then creates accountant, supervisor and QA users and a `GWCL`
supplier. It proves anonymous/role/CSRF gates (QA read 403, supervisor read via
`Stock.GoodsReceived.Read`, supervisor payout 403); the 1 Dec register and
choice list (`9 bills`, 6,906.60, 51.00 past due, `Nine bills`, rows and ties);
malformed/no-CSRF/unknown-bill role refusals; payout `PV-0007` clearing
`FB-8841` 2,304.00 with payables 6,906.60 → 4,602.60, cash 3,880.00 → 1,576.00,
`PV-0007 · PolyPack Ghana` cash movement, bill `paid`, register 8 / 4,602.60,
repeat `409 Payout · already paid`, over-amount `422 Payout · exceeds bill` and
locked-period `409 Cash book · period locked`; schedule `US-0001` and exact
submit line; December open view (`480.00 · 1 bill · 1 expected`, basis
`electricity 420.00 · pumping 60.00`, three rows); October water `FB-8821`
64.00 and accrual `UA-0001` (duplicate 409, source bill/quantity/unit/amount); November power `FB-8891` 446.00 with November missing view (`446.00 · 1 bill · 1
missing`, `bills 446.00 · water missing`); November accrued view (`510.00 · 1
bill · 1 accrued`, electricity lane `FB-8891 · 730 kWh · received`); November
water `FB-8921` 68.00 reversing accrual to `UD-2611-01` +4.00 (duplicate bill
409) and arrived view `514.00 · 2 bills · 1 reversed` with water lane `FB-8921
· 17 m³ · issued 10 Jan 2027`; payout `PV-0008` clearing FB-8891 so power rows
read `Paid` and water stays `Received`; bills and utilities rows, checks and
health `22/0 · 82 tables · SQLite 960 KB`. It prints `PAYABLES SMOKE PASS`.

The tax smoke starts fresh `workerd`, onboards a shop with product
`SACHET-500-30`, signs in the owner and creates an accountant, configures an
exempt sachet rate with three zero parts and a future standard `bottled` rate
(15/2.5/2.5 for the regime card), updates the product tax rate and loads the
canonical fixture so its 19 receipts and 2 invoices are posted documents. It
proves anonymous/owner/bad-period gates; the frame 39 return (`Exempt supplies
· one configured line`, `Open · not filed`, line `Sachet · 500 ml` /
`SACHET-EXEMPT` / `exempt`, `5,700.00` value, `0.00` taxable base and parts,
input check `Check 0.00 − 0.00 = 0.00`, regime parts `VAT/NHIL/GETFund`
15/2.5/2.5, sum `20.0 %`, rate in force `0.0 % · exempt`, position net payable
`0.00`, three holding checks); frame 41 register (`Open · ties to the return`,
`Sale receipts · cash` `SR-1201-*` 19 count / 455 bags / `5,460.00`, `Credit
invoices` `INV-0891 · INV-0892` 2 count / 20 bags / `240.00`, `2 types` / 21
count / 475 bags / `5,700.00`, three holding checks); missing-CSRF/owner/
malformed/missing-period refusals; filing `TF-0001` (`Filed · locked`), repeat
`409 Tax return · already filed`, list/get readback and filed return/register
links; health `25/0 · 91 tables · SQLite 1088 KB`. It prints `TAX SMOKE PASS`.

The close smoke starts fresh `workerd`, onboards `Adom Nsuo Pure Water`, creates
an accountant and loads the canonical fixture. It proves anonymous `401` on the
strict day route while the legacy `/close/day-close/:date` fixture read stays
`200`, accountant read, invalid date `422`, CSRF/accountant close `403`; opens
`MTN-02`, posts a 60,000 movement and locks a reconciliation counted 59,900
(ledger 60,000, difference −100 minor) accepted by Auntie Akos; and reads frame
04 (`status: balanced`, both identities 1000/1000/0 and 624000/624000/0,
positions 424340/537500/24000, debtors tie `240.00 = 240.00`, no blockers, 2
trips / 2 vehicles / 19 served / 475 delivered, 1 of 1 cash boxes at 18:45,
accepted difference `MTN MoMo 2` −100, `acceptedBy` `Auntie Akos`,
`documentsRead: Runs 2 · trips 2 · receipts 19 · invoices 2`, rows). It closes
the day (`status: closed`, `Closed · locked`, closer Auntie Akos, attempt 1,
`canClose: false`), refuses duplicate `409 Day close · already closed`, proves
`Bags · attempt 1` / `0 · Balanced`, `Money · attempt 1` / `0.00 · Balanced` and
mapping `v2`, prepares a signature as accountant, refuses same-actor approval
`403`, approves as owner producing `SIG-0002` signed off, refuses reopen
without reason `422 Day close · reason required`, reopens with `Cash count
corrected`, re-closes as attempt 2 and proves reopen history; closes empty days
2–31, files `TF-0001` and reads period close 31/31 days, 2/2 trips, 1/1 return,
all blockers clear and `status: ready`; refuses accountant period close `403`,
closes as owner with mapping `v2`, debit = credit, difference 0 and revision 1,
refuses duplicate `409 Period close · already closed`, refuses reopen without
reason `422`, reopens with `Late supplier bill correction` and re-closes at
revision 2 retaining reopen; reads audit as accountant (anonymous 401, owner
403, invalid period 422) with period `1 Dec – 31 Dec 2026`, `Audit rows`,
`Posted`, proof documents 19 receipts / 2 invoices, and day-close, sale invoice
`INV-0891`, settlement `T-1201-B` and period-reopen rows; backs up at schema 25,
posts a reopen probe, restores and proves the probe row is removed and the row
count restored. A second `adom-blocked` tenant with `T-1201-A` unsettled reads
`status: blocked`, `tripsSettled: 1` / `2`, a `trips_not_settled` blocker naming
`T-1201-A`, and refuses close `409 Day close · blocked`. Health reports schema
25/0 · 91 tables · SQLite 1356 KB; it prints `CLOSE SMOKE PASS`.

The reporting smoke starts fresh `workerd`, onboards `Adom Nsuo Pure Water`,
creates accountant and supervisor users and loads the canonical fixture. It
proves anonymous `401 Session · signed out` on overview, reports and ledger;
owner view banner `Bags and money check out`, checked `HH:mm` ready-to-close
detail, positions `424340`/`537500`/`24000`, production `1000`/`22`/`978` and
net `295180`, all blockers clear; owner ledger and trial-balance refusals `403`
and accountant overview `403`; supervisor reports/trial-balance `403`;
catalogue `6 report documents` / `Reports · 1 December 2026` / six kinds
(customer statement, day-close pack, trial balance, profit and loss, balance
sheet, cash flow) and invalid-date `422`; ledger account list `9`, `1200` rows `INV-0891`/`INV-0892`
with `All 2`, closing `240.00`, controls `Sum of open items` `240.00` and `7
days`, empty `2200` note and unknown `9999` `404`; trial balance `9` accounts,
debits = credits `1260660`, difference `0`, `Balanced`, mapping `v3` with seven
rules, revenue/payables checks and invalid-month `422`; statements sales
`570000`, COGS `266320`, gross `303680`, variance `−8500`, net `295180`, cost
note `Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20`, assets =
liabilities + equity `985840`, cash closing `537500`, all checks balanced.
It exports the day-close pack as JSON/CSV/HTML/PDF (content types, disposition,
PDF header, `6,155.00`, `6,240.00`, `Variance · 85.00 short`), trial balance as
CSV/HTML/PDF (`12,606.60`, `6,906.60`, `trial-balance-2026-12-31.pdf`) and
customer statement `C-001` as CSV/PDF (`INV-0891`) and the same statement by
display name (`Maame Serwaa Provisions` resolving to `C-001`), refuses `422
Report · format invalid` and `404 Report · document not found`, closes the day,
prepares as accountant and approves as owner, then reads the signed pack
`Closed` with Auntie Akos / Comfort Boateng / Auntie Akos, statements `closed
period`, and health schema `25/0 · 91 tables · SQLite 1096 KB`. It prints
`REPORTING SMOKE PASS`.

The rider smoke starts fresh `workerd`, onboards `Adom Nsuo Pure Water`, creates
supervisor, QA and rider accounts, and links `R-001` to
`musah@chiga.local`. It proves anonymous today/stop `401`, owner today
`403`, unlinked rider `422 Rider · not linked`, rider permissions, no-CSRF
`403`, malformed `400 Stop · unreadable` and validation refusals; today returns
`ASH-01 · T-1201-A`, 12 stops, `0 of 12 stops recorded`, the three skip reasons
and Tema stop 7 limit `200.00` / available `56.00`; credit 12 bags on stop 7
returns `credit_approval_pending`, `CR-0001`, `GH¢144.00`, `Stop stays open ·
not counted as served`; duplicate replay and same-stop second event are proved;
cash stop 6 (`GH¢120.00`), MoMo stop 3 (`GH¢24.00`) and skip stop 4 (`Shop
closed`) then read 2 recorded / 1 skipped / 1 pending, cash `120.00`, MoMo
`24.00`, credit `0.00`; health `25/0 · 91 tables · SQLite 1080 KB`. It prints
`RIDER SMOKE PASS`.

The PWA suite starts `wrangler dev` and runs `tests/e2e` Playwright tests in
Chrome against it: shell rail/Setup disclosure/pinned actions/rider phone tabs,
install prompt, update available/required with operator-only Reload, installed
display mode, offline cold start, cache audit (static entries only), manifest
installability in a persistent profile, CSP/security/cache headers on shell,
assets, API and bypass 404 responses, and the rider handset — PIN setup, sealed
IndexedDB vault/outbox, offline reload/unlock, skip sheet, cash and 12-bag
credit-pending capture, reload persistence and five-wrong-PIN wipe. It prints
`5 passed`.

**Result 2026-12-17 (W3-05, superseded by W4-01 below):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **97 xUnit tests passed** (W3-05 adds 2
`SaleDocumentTests` covering one document per sale with allocation ties and
repeat-first lookup, and credit-note/payment links with debtor before/after
snapshots); fresh-tenant acceptance `35 checked · 0 failed · 0 not evaluable`;
backup smoke PASS (R2 schema 19, 19/0 · 71 tables · SQLite 800 KB, restore +
tenant isolation); tenant smoke `SMOKE PASS` (schema 19 applied · 0 pending · 71
tables · SQLite 800 KB, isolation, restore, queue, websocket, cron); access
smoke `SMOKE PASS`; configuration/pricing/dispatch/production/costing/batch/
recall-credit/stock/stock-count/load-out/dispatch-day/approvals/
sale-documents smokes PASS on schema 19/0 · 71 tables (808 KB fresh shop;
settlement and QA smokes 816 KB); sale-documents smoke proves four live
documents, receipt/invoice frames, repeat lookup returning first document,
CN-0001 and PAY-0001 links and oldest-first allocation; PWA Playwright suite 4
passed; copy audit `684 state words · 68 refusal literals · 0 findings`; design
gate PASS (**564 identities**, 119 frames, **26 gates**).

**Result 2026-12-17 (W4-01):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **101 xUnit tests passed** (W4-01 adds 4
`CashBookTests` covering fixture cash book tie and idempotent reseed, paired
transfer legs with unchanged total, period non-overlap and locked-period
refusals, open/locked reconciliation reads, account open/manual movement/
difference lock and owner acceptance, and the settlement cash+momo hook);
fresh-tenant acceptance `35 checked · 0 failed · 0 not evaluable`; backup smoke
PASS (R2 schema 20, 20/0 · 76 tables · SQLite 876 KB, restore + tenant
isolation); tenant smoke `SMOKE PASS` (schema 20 applied · 0 pending · 76
tables · SQLite 876 KB, isolation, restore, queue, websocket, cron); access
smoke `SMOKE PASS`; configuration/pricing/dispatch/production/costing/batch/
recall-credit/stock/stock-count/load-out/dispatch-day/approvals/
sale-documents/cashbook smokes PASS on schema 20/0 · 76 tables (884 KB fresh
shop; settlement and QA smokes 892 KB); cashbook smoke proves fixture 3
accounts / 4 movements / 5,375.00, account `MTN-02`, paired `TR-0001`,
zero-difference locks `RC-0004`/`RC-0005`, −12.00 `RC-0006` lock and owner
acceptance, overlap and locked-period refusals, and manual `MV-0002`; PWA
Playwright suite 4 passed; copy audit `749 state words · 73 refusal literals ·
0 findings`; design gate PASS (**576 identities**, 119 frames, **27 gates**).

**Result 2026-12-18 (W4-02):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **104 xUnit tests passed** (W4-02 adds 3
`ReceivablesTests` covering fixture debtors register/aging/statement tie,
oldest-first payment with unapplied credit not netted and cash-book posting,
write-off reduction/refusals/append-only and statement with credit note +
write-off); fresh-tenant acceptance `35 checked · 0 failed · 0 not evaluable`;
backup smoke PASS (R2 schema 21, 21/0 · 77 tables · SQLite 892 KB, restore +
tenant isolation); tenant smoke `SMOKE PASS` (schema 21 applied · 0 pending · 77
tables · SQLite 892 KB, isolation, restore, queue, websocket, cron); access
smoke `SMOKE PASS`; configuration/pricing/dispatch/production/costing/batch/
recall-credit/stock/stock-count/load-out/dispatch-day/approvals/
sale-documents/cashbook/receivables smokes PASS on schema 21/0 · 77 tables
(900 KB fresh shop; settlement and QA smokes 908 KB); receivables smoke proves
debtors 240.00 / 2 customers, aging 1–30, statement frame 68, 200.00 payment
with 56.00 unapplied credit not netted, `PAY-0001` cash-book movement,
`CN-0001` + owner `WO-0001` write-off leaving 74.00, and locked-period 409;
PWA Playwright suite 4 passed; copy audit `770 state words · 75 refusal
literals · 0 findings`; design gate PASS (**583 identities**, 119 frames,
**28 gates**).

**Result 2026-12-18 (W4-03):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **106 xUnit tests passed** (W4-03 adds 2 `PayablesTests`
covering fixture payables 6,906.60 / 9 bills / 51.00 past due, payout PV-0007
clearing FB-8841 with payables 4,602.60 and cash 1,576.00, double-post/over/
locked refusals, utility schedule/accrual UA-0001, reversal UD-2611-01 +4.00 and
utility-month missing/accrued/arrived checks with append-only triggers);
fresh-tenant acceptance `35 checked · 0 failed · 0 not evaluable`; backup smoke
PASS (R2 schema 22, 22/0 · 82 tables · SQLite 952 KB, restore + tenant
isolation); tenant smoke `SMOKE PASS` (schema 22 applied · 0 pending · 82 tables
· SQLite 952 KB, isolation, restore, queue, websocket, cron); access smoke
`SMOKE PASS`; configuration/pricing/dispatch/production/costing/batch/
recall-credit/stock/stock-count/load-out/dispatch-day/approvals/
sale-documents/cashbook/receivables/payables smokes PASS on schema 22/0 · 82
tables (960 KB fresh shop; settlement and QA smokes measured in the W4-03 run);
payables smoke proves PV-0007, 4,602.60/1,576.00, US-0001, UA-0001, UD-2611-01,
514.00 reversed view, missing view, PV-0008 and append-only triggers; PWA
Playwright suite 4 passed; copy audit `826 state words · 79 refusal literals ·
0 findings`; design gate PASS (**591 identities**, 119 frames, **29 gates**).

**Result 2026-12-18 (W4-04):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **108 xUnit tests passed** (W4-04 adds 2
`TaxReturnTests` covering separate ordered parts 15/2.5/2.5 on 10,100 minor →
1,515 + 253 + 253 = 2,021 not blended 2,020, input tax claimable against
taxable output, register tie, filing `TF-0001`, duplicate `409 Tax return ·
already filed`, append-only triggers; exempt rate value/base/output zero and
nil-return filing); fresh-tenant acceptance `35 checked · 0 failed · 0 not
evaluable`; backup smoke PASS (R2 schema 23, 23/0 · 83 tables · SQLite 976 KB,
restore + tenant isolation); tenant smoke `SMOKE PASS` (schema 23 applied · 0
pending · 83 tables · SQLite 968 KB, isolation, restore, queue, websocket,
cron); configuration/pricing/dispatch/production/costing/batch/stock/
stock-count/load-out/dispatch-day/approvals/sale-documents smokes 976 KB fresh;
recall-credit/QA/settlement/cashbook/receivables/payables/tax smokes 984 KB
fresh; tax smoke proves return, ordered parts, input/position, frame 39/41
register totals, filing lock and append-only evidence; PWA Playwright suite 4
passed; copy audit `849 state words · 81 refusal literals · 0 findings`; design
gate PASS (**598 identities**, 119 frames, **30 gates**).

**Result 2026-12-18 (W4-05):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **111 xUnit tests passed** (W4-05 adds 3
`CloseAuditTests` covering both day identities, accepted difference, blockers,
signatures, reopen/attempt numbering and audit restore; an open `T-1201-A`
refuses close and writes no frozen day; and period snapshot/reopen/revision
plus restore of the append-only audit trail); fresh-tenant acceptance `35
checked · 0 failed · 0 not evaluable`; backup smoke PASS (R2 schema 24, 24/0 ·
90 tables · SQLite 1060 KB, restore + tenant isolation); tenant smoke `SMOKE
PASS` (schema 24 applied · 0 pending · 90 tables · SQLite 1052 KB, isolation,
restore, queue, websocket, cron); configuration/pricing/dispatch/production/
costing/batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents
smokes 1060 KB fresh; QA/recall-credit/settlement/cashbook/receivables/
payables/tax smokes 1068 KB fresh; close smoke 1336 KB fresh and proves day
identities, accepted difference, open-trip blocker, close/reopen attempts,
signatures, period snapshot/reopen, audit rows and audit restore; PWA
Playwright suite 4 passed; copy audit `891 state words · 87 refusal literals ·
0 findings`; design gate PASS (**605 identities**, 119 frames, **31 gates**).

**Result 2026-12-18 (W4-06):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **114 xUnit tests passed** (W4-06 adds 3
`ReportingTests` covering owner positions/production/money-in/blockers, derived
ledger 1200, trial balance `12,606.60` with checks and mapping, statements
`9,858.40` balance and `5,375.00` cash flow, catalogue; HTML/CSV/PDF parity
from one report model with day-close pack closed/signed and trial balance
document; and payout on 2 December keeping debits = credits with payables
`460,260` and cash + MoMo `307,100`); fresh-tenant acceptance `35 checked · 0
failed · 0 not evaluable`; backup smoke PASS (R2 schema 24, 24/0 · 90 tables ·
SQLite 1060 KB, restore + tenant isolation); tenant smoke `SMOKE PASS` (schema
24 applied · 0 pending · 90 tables · SQLite 1052 KB, isolation, restore, queue,
websocket, cron); configuration/pricing/dispatch/production/costing/batch/stock/
stock-count/loadout/dispatch-day/approvals/sale-documents smokes 1060 KB fresh;
QA/recall-credit/settlement/cashbook/receivables/payables/tax smokes 1068 KB
fresh; close smoke 1336 KB fresh; reporting smoke 1076 KB fresh and proves
owner view, role gates, nine-account trial balance tie, statements tie,
ledger 1200 control, HTML/CSV/PDF documents and signatures; PWA Playwright
suite 4 passed; copy audit `937 state words · 89 refusal literals · 0
findings`; design gate PASS (**613 identities**, 119 frames, **32 gates**).

**Result 2026-12-18 (W5-01):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **117 xUnit tests passed** (W5-01 adds 3
`RiderHandsetTests` covering today trip/stop labels/credit availability,
cash/skip/offline credit pending with duplicate replay and stop lock, and
unlinked account/wrong stop/event refusals); fresh-tenant acceptance `35
checked · 0 failed · 0 not evaluable`; backup smoke PASS (R2 schema 25, 25/0 ·
91 tables · SQLite 1080 KB, restore + tenant isolation); tenant smoke `SMOKE
PASS` (schema 25 applied · 0 pending · 91 tables · SQLite 1072 KB, isolation,
restore, queue, websocket, cron); configuration/pricing/dispatch/production/
costing/batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents
smokes 1080 KB fresh; QA/recall-credit/settlement/cashbook/receivables/
payables/tax smokes 1088 KB fresh; close smoke 1356 KB fresh; reporting smoke
1096 KB fresh; rider smoke 1080 KB fresh and proves account link, today trip,
cash/MoMo/skip capture, 12-bag offline credit pending `CR-0001` with
`Stop stays open · not counted as served`, duplicate replay and refusals; PWA
Playwright suite 5 passed (adding rider PIN vault, offline launch, capture and
wrong-PIN wipe); copy audit `959 state words · 90 refusal literals · 0
findings`; design gate PASS (**619 identities**, 119 frames, **33 gates**).

**Result 2026-12-18 (W5-02):** `sh scripts/ci.sh all` green (**33 gates**) —
122 xUnit tests (5 new `RiderSyncTests`); design gate **623 identities**, 119
frames; migration `0026 rider_sync` (26/0 · 93 tables · SQLite 1112 KB); rider
smoke PASS with sync pause, duplicate replay, conflict suggestion, device list,
revoke, wipe ack and registration; 7 Playwright PWA tests; copy audit `975
state words · 92 refusal literals · 0 findings`.

**Result 2026-12-18 (W6-01):** `sh scripts/ci.sh all` green (**34 gates**) —
130 xUnit tests (7 new `PublicPassportTests`); design gate **626 identities**,
120 frames; backup smoke 26/0 · 93 tables · 1112 KB; tenant smoke 26/0 · 93
tables · 1104 KB; QA/recall-credit/settlement/cashbook/receivables/payables/tax
smokes 1120 KB, close 1388 KB, reporting 1128 KB; passport smoke `PASSPORT
SMOKE PASS` (released JSON/HTML, KV miss then hit, recall invalidation, no PII
or ledger field); copy audit `978 state words · 92 refusal literals · 0
findings`.

**Result 2026-12-18 (W6-02):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **138 xUnit tests passed** (W6-02 adds 8
`OpsReminderTests` covering due-bill/recall-follow-up/revocation-expiry sweep
bases, idempotent replay and resolution, no ledger writes, empty list check and
watchdog healthy/stale/failing/expiring/expired/unknown/never/registry-failure
states); design
gate PASS (**633 identities**, 124 frames, 15,110 commands); fresh-tenant
acceptance `35 checked · 0 failed · 0 not evaluable`; backup smoke PASS (R2
schema 27, 27/0 · 94 tables · SQLite 1132 KB); tenant smoke `SMOKE PASS`
(schema 27/0 · 94 tables · SQLite 1124 KB); fresh configuration/pricing/
dispatch/production/costing/batch/stock/stock-count/loadout/dispatch-day/
approvals/sale-documents smokes 1132 KB; QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes 1140 KB; close 1408 KB; reporting 1148 KB;
rider 1132 KB; passport 1132 KB; ops smoke `OPS SMOKE PASS` (schema 27/0 · 94
tables · SQLite 1132 KB; cron heartbeat, queue reminder sweep, platform health
and alerts, replay idempotence, no ledger writes, resolution after payout,
notice and wipe ack); PWA suite 7 passed; copy audit `981 state words · 93
refusal literals · 0 findings`; **35 gates** green; full log
`/tmp/chiga-ci-w6-02.log`.

**Result 2026-12-18 (W6-03):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **146 xUnit tests passed** (W6-03 adds 8
`TelemetryTests` covering accepted channels and film g/bag, duplicate
rejection, g/bag updates, missing norm, run filter, queue preparation,
validation refusals and append-only triggers); design gate PASS (**639
identities**, 125 frames, 15,248 commands); fresh-tenant acceptance `35
checked · 0 failed · 0 not evaluable`; backup smoke PASS (R2 schema 28, 28/0 ·
96 tables · SQLite 1156 KB); tenant smoke `SMOKE PASS` (schema 28/0 · 96
tables · SQLite 1148 KB); fresh configuration/pricing/dispatch/production/
costing/batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents/
rider/passport/ops smokes 1156 KB; QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes 1164 KB; close 1432 KB; reporting 1172 KB;
telemetry smoke `TELEMETRY SMOKE PASS` (schema 28/0 · 96 tables · SQLite 1156
KB; WebSocket/queue/DO ingest, duplicate rejected, film g/bag updated);
PWA suite 7 passed; copy audit `996 state words · 94 refusal literals · 0
findings`; **36 gates** green; full log `/tmp/chiga-ci-w6-03.log`.

**Result 2026-12-18 (W6-04):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **150 xUnit tests passed** (W6-04 adds 4
`BackupTransferTests` covering the export/import roundtrip and both identities,
import refusals, the retention purge gate and audit export rows/checksum);
design gate PASS (**645 identities**, 126 frames, 15,368 commands, 14,307
nodes); fresh-tenant acceptance `35 checked · 0 failed · 0 not evaluable`;
backup smoke PASS (R2 schema 28, 28/0 · 96 tables · SQLite 1156 KB); tenant
smoke `SMOKE PASS` (schema 28/0 · 96 tables · SQLite 1148 KB); fresh
configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
loadout/dispatch-day/approvals/sale-documents/rider/passport/ops/telemetry
smokes 1156 KB; QA/recall-credit/settlement/cashbook/receivables/payables/tax
smokes 1164 KB; close 1432 KB; reporting 1172 KB; backup-admin smoke
`BACKUP ADMIN SMOKE PASS` (two sequential `workerd` instances: export format 2
with 96 tables and SHA-256 checksum, blank retention refused purge/import
`409 Retention · not configured`, six 72-month classes allow the purge gate
with `Retention gate · no rows removed`, audit export JSON `AUD-0001`/CSV
attachment with checksum and rows headers, platform `GET /api/v1/ops/backup`
verified row with both identity checks, fresh-object import preserves both
identities — schema 28/0 · 96 tables · SQLite 1164 KB — and repeat/mismatch/
checksum/blank-retention refusals); PWA suite 7 passed; copy audit `1011 state
words · 96 refusal literals · 0 findings`; **37 gates** green; full log
`/tmp/chiga-ci-w6-04.log`.

**Result 2026-12-18 (W6-05):** `sh scripts/ci.sh all` green — `dotnet format
Chiga.slnx --verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx`
0 warnings / 0 errors; **150 xUnit tests passed**; design gate PASS (**646
identities**, 126 frames, 15,368 commands, 14,307 nodes, WCAG AA token
contrast); parity audit `PARITY AUDIT PASS — 126 frames · 111 records · 1,095
verdict rows · 132 renders · 0 missing rows · 0 invented rows`; fresh-tenant
acceptance `35 checked · 0 failed · 0 not evaluable`; runtime smokes unchanged
at schema 28/0 · 96 tables; accessibility gate 7 Playwright tests passed
(axe-core zero violations across six shell roles, expanded Setup,
installable/offline/update-required strips and nine rider states; keyboard
focus/outline/ARIA; reduced-motion computed styles; CSS token contrast);
PWA gate 7 passed; copy audit `1011 state words · 96 refusal literals · 0
findings`; **39 gates** green; full log `/tmp/chiga-ci-w6-05.log`.

**Backup and opening balances (R-24/R-26).** `/backup` now writes the full
format 2 package and `/restore` performs a validated in-place full replace with
non-fixture invariant checks. A tenant going live posts dated, evidence-backed
opening documents through `/opening/*`; customer debt uses `opening_invoice`
(not a live invoice), supplier balances use `OB-SUP` bills with
`reference = OPENING`, cash uses `opening` money movements, and stock uses
opening batches with an `OPENING-*` run marker (no production run). Opening
postings go to `3100 Opening balances`; go-live lock refuses backdated postings
and reopens with `409 Opening · period locked`.

**Live reporting (R-23).** The strict day-close and reporting routes derive from
live production runs, cost lines, batches, load-outs, settlements, sale
documents, cash books, receivables and payables. Fixture compatibility is
limited to a tenant loaded through `/fixture/load` (`tenant_meta.fixture_mode`)
with no live event on the date; live tenants never read `fixture_*` rows.
`CloseDay` refuses an empty live day with `409 Day close · no live events`, and
a fresh tenant reads a zero report instead of `404` (`CHIGA-D-078`).

**Payroll, replenishment, statement import, returnables, consignment, finance, tax breadth, pricing, management reporting, platform tenants (R-27–R-36).**

- `GET/POST /payroll/employees`, `/payroll/advances`, `/payroll/runs`; `GET /payroll/runs/:runNo`; `GET /payroll` summary.
- `GET/POST /replenishment/settings`, `/replenishment/orders`; `GET /replenishment/orders/:poNo`; `POST .../send|receive`; `GET /replenishment` dashboard.
- `GET/POST /statement-imports`; `GET /statement-imports/:batchNo`; `POST /statement-imports/:batchNo/lines/:lineNo/accept|reject`.
- `GET /returnables`; `POST /returnables/deposits`, `/returnables/returns`.
- `GET/POST /consignments`; `GET /consignments/aging`; `GET /consignments/:consignmentNo`; `POST .../settle|return`.
- `GET/POST /recurring`, `POST /recurring/:templateNo/post`; `GET/POST /fixed-assets`, `POST /fixed-assets/depreciation`; `GET/POST /loans`, `POST /loans/:loanNo/payments`.
- `GET/POST /tax-breadth/paye` (`period`), `/tax-breadth/corporate` (`year`, `taxRateBps`); `GET /tax-breadth/filings`.
- `GET/POST /pricing/guardrails`; `GET/POST /pricing/overrides`; `POST /pricing/overrides/:overrideNo/decide`.
- `GET /reports/cost-trend`, `/reports/route-margin`, `/reports/open-variances`; report documents `profit_and_loss`, `balance_sheet`, `cash_flow` through `/reports/documents/:kind`.
- Platform: `GET /api/v1/ops/tenants`, `GET/PUT /api/v1/ops/tenants/:tenant`, `POST /api/v1/ops/tenants/:tenant/suspend|resume`, `POST /api/v1/ops/tenants/:tenant/refresh`, `POST /api/v1/ops/tenants/refresh-all` (platform session + CSRF; the list and detail read the `ops:tenant:<tenant>` `TenantRegistryRecord` — an unregistered tenant answers `404 Tenant · not found`; `CHIGA-D-151`). `edit`, `suspend` and `resume` write the record in the Worker (`updatedBy` = the operator, `pendingSync` = the changed fields) and queue `tenant.admin.sync` for the tenant DO, so they answer `200 TenantAdminResponse` from the record without a DO call; invalid fields are refused with the store's states (`422 Tenant · name invalid`, `Tenant · plan invalid`, `Tenant · reason too long`), a malformed body is `400 Tenant · unreadable` and a failed KV write is `503 Tenant · not saved` (`CHIGA-D-152`). `refresh` first pushes a `pendingSync` change and then asks the tenant DO `GET /internal/platform/tenant` to rewrite the record, `502 Tenant · not refreshed` when the read or the KV write fails; `refresh-all` answers `TenantRefreshAllResponse { total, refreshed, failed, remaining }`, re-reading up to 10 registered tenants per call (three subrequests each, four when a `pendingSync` change is pushed first, against the Workers Free 50-subrequest budget; `remaining` waits for the next press). CHIGA-D-156 (BO-01/BO-02): every `/api/v1/ops/*` route checks an operator capability after the session and CSRF (`403 Access · not permitted`): operator records carry `role` (`owner`, `billing`, `engineer`, `support`; records without one read as `owner`; env operator is `owner`; `Operator · role invalid`, `Operator · last owner`, role change revokes sessions), the session response carries `role`, and every successful platform mutation appends one `platform_audit` row in the `PLATFORM` DO. Two-operator approvals: `GET /api/v1/ops/approvals[?state=]`, `POST /api/v1/ops/approvals` `{ action: "tenant.suspend" | "tenant.cancel", subject, reason }` → `AP-0001` pending, valid 30 minutes (any operator may request), `POST /api/v1/ops/approvals/:approvalNo/decide` `{ decision: "approve" | "decline" }` (owner; same login `422 Approval · self approval`, `422 Approval · expired`, `409 Approval · already decided`, `404 Approval · not found`), consumed once when the move applies (`422 Approval · required` when missing or not approved). Lifecycle: `POST /api/v1/ops/tenants/:tenant/grace|restrict` (owner/billing), `POST …/suspend` (owner + approval `tenant.suspend`), `POST …/cancel` (owner + approval `tenant.cancel` + `closeOn`), `POST …/resume` (owner; also reactivates `canceled`), `POST …/close` (owner); the move is applied through the tenant DO `POST /internal/platform/lifecycle`, the registry is refreshed from the store's answer, the `platform_lifecycle_events` row and the audit row are appended (`422 Shop state · already in state | transition refused | reason required`, `503 Shop state · not saved`); `PUT /api/v1/ops/tenants/:tenant` edits name and plan only; `GET /api/v1/ops/audit[?subject=&limit=]` reads the platform audit ledger (owner); `GET /api/v1/tenants/:tenant/status` returns `TenantStatusResponse { tenant, lifecycle, stateLabel, lifecycleSince, invoiceNo, amountLabel, graceEndsOn, closeOn, paymentInstructions }` for the shop shell's state strip.
