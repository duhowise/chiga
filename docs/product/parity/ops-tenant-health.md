# Ops · tenant health — parity with `Ops · tenant health` (frame 14031)

**Frames:** `Ops · tenant health` (frame 14031; `designs/renders/ops-tenant-health.png`)

**Project:** Chiga · **Slice:** W0-02, extended in W0-03, W0-05, W1-01, W1-03,
W1-04, W2-01, W2-02, W2-03, W2-04, W2-05, W2-06, W2-07, W3-01, W3-03, W3-04, W3-05, W4-01, W4-02, W4-03, W4-04, W4-05, W4-06, W5-01, W5-02, W6-02, W6-03 and W6-04 · **Scope:** design-slice plus the Worker health contract. W0-04 delivers
the generic PWA shell; the platform operations screen lands with the operations
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 14031 — score 100, 0 findings; PNG `designs/renders/ops-tenant-health.png`
(2896 × 1224, scale 2) re-exported and inspected 2026-12-18 after the W6-03
migration 0028 alignment.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
`designs/nsuosika.figcraft`; page `07 Platform`. The W6-03 alignment re-exported
and inspected the frame 2026-12-18 after migration `0028 · production telemetry`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/health` on local `workerd`
through `node scripts/smoke-tenant-do.mjs`, `node scripts/smoke-backup.mjs`,
`node scripts/smoke-configuration.mjs`, `node scripts/smoke-production.mjs`,
`node scripts/smoke-costing.mjs`, `node scripts/smoke-qa.mjs`,
`node scripts/smoke-batch.mjs`, `node scripts/smoke-recall-credit.mjs`,
`node scripts/smoke-stock.mjs`, `node scripts/smoke-stock-count.mjs`,
`node scripts/smoke-loadout.mjs`, `node scripts/smoke-settlement.mjs`,
`node scripts/smoke-approvals.mjs`, `node scripts/smoke-sale-documents.mjs`,
`node scripts/smoke-cashbook.mjs`, `node scripts/smoke-receivables.mjs`,
`node scripts/smoke-payables.mjs`, `node scripts/smoke-tax.mjs`,
`node scripts/smoke-close.mjs`, `node scripts/smoke-reporting.mjs`,
`node scripts/smoke-rider.mjs`, `node scripts/smoke-passport.mjs`,
`node scripts/smoke-ops.mjs` and `node scripts/smoke-telemetry.mjs`;
implementation in
`src/Chiga.Worker/TenantDurableObject.cs` and `src/Chiga.Core/TenantStore.cs`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Tenant health` |
| Subtitle | `Tenant Durable Objects · schema · SQLite · backup` |
| Chip | `As of 15 Dec 2026 · 1 healthy` |
| Rail | Platform: `Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup` · `Not in this role · shop ledgers · shop users` |
| Objects table | Columns `Tenant`, `Object`, `Schema`, `SQLite`, `Last backup`, `State`; row `Ashaiman Pure Water` · `tenant:ashaiman` · `v28 · current` · `1156 KB` · `15 Dec 06:00 · Verified` · `Healthy`; foot `1 tenant` · `1 object` · `28 applied` · `1 verified` · `1 healthy` |
| Health card | `Health · tenant:ashaiman` — `Tenant` `Ashaiman Pure Water · ashaiman`; `Durable Object` `tenant:ashaiman`; `Schema` `28 applied · 0 pending`; `Latest migration` `0028 · production telemetry`; `SQLite` `1156 KB · 96 tables`; `Last backup` `15 Dec 06:00 · tenants/ashaiman/backup.json`; `Restore check` `15 Dec 06:12 · Verified`; `State` `Healthy` |
| Footer | `One Durable Object per tenant · SQLite only · no shared ledger` |

## Verdict

| Section / row / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| `Tenant` | yes | `name` read from `tenant_meta`, fallback to tenant id | present (contract) |
| `Object` | yes | `object` = `tenant:{tenant}`; one DO per tenant via `TENANTS.GetByName` | present |
| `Schema` | yes | `schema.applied`, `pending`, `latest` (`0028 · production telemetry`), `current` from `schema_migrations` | present |
| `SQLite` | yes | formatted `storage.sqliteBytes` + `storage.tables` (96 schema-owned tables: `schema_migrations` + 3 base + 5 access + 4 fixture + 6 configuration + 4 pricing/tax/credit + 8 dispatch + 4 production + 4 production costing + 4 QA release + 4 batch traceability + 1 recall credits + 6 material ledger + 3 stock counts/transfers + 4 load-out + 3 trip settlement + 1 approval decisions + 6 sale documents/credit notes/payments + 5 cash book tables + 1 receivable write-offs table + 5 payables payout/utility schedule/accrual/reversal/difference tables + 1 tax filings table + 7 close/audit tables + 1 rider stop events table + 2 rider sync tables + 1 ops alerts table + 2 production telemetry tables) | present |
| `Last backup` | yes | `backup.lastKey` + `backup.lastBackupAt` after `POST …/backup` | present |
| `Restore check` | yes | `backup.restoreVerifiedAt` + `backup.restoreOk` after `POST …/restore` | present |
| `State` | yes | `state` = `Healthy` when pending is 0; `Error` otherwise | present |
| `Empty` / `Error` / `Expired` states | yes | declared as three cards in `09 States` (frame 117); screen states land in W0-04 | present (design) |
| Rail item and withheld note | yes | platform rail carries `Tenant health`; no shop ledger surface | present (design) |

- **Missing:** none at W0-02/W0-05/W1-01/W1-03/W1-04/W2-01/W2-02/W2-03/W2-04/W2-05/W2-06/W2-07/W3-01/W3-03/W3-04/W3-05/W4-01/W4-02/W4-03/W4-04/W4-05/W4-06/W5-01/W5-02/W6-02/W6-03/W6-04 health contract scope.
- **Invented:** none.

## Rework this forced

- The first workerd health read reported **5 tables**. The extra table was the
  Durable Object's host-internal SQLite table, not a tenant table. The store now
  counts only schema-owned tables; W0-02 had 4 (`schema_migrations` plus the
  three migration tables), W0-03's migration `0004 access` added five for 9, and
  W0-05's migration `0005 fixture day` adds four (`fixture_days`, `fixture_runs`,
  `fixture_trips`, `fixture_debtors`) for **13**. `TenantStoreTests`, the tenant
  smoke and the backup smoke assert 13.
- The design fixture was aligned from `36 KB` to `32 KB` in W0-02, to `76 KB` in
  W0-03, and to **116 KB** in W0-05 after the local workerd read with migration
  0005 and the loaded fixture day returned 116 KB (rounded); the frame was
  regenerated and re-inspected 2026-12-17.
- The fixture-day tables are not yet part of snapshot format 1; restore keeps
  them untouched and the backup smoke proves the loaded acceptance day stays
  readable after a restore (`node scripts/smoke-backup.mjs`). Access and
  configuration tables are likewise not yet in snapshot format 1; extending the
  snapshot to carry access, fixture and configuration data is the W6-04
  data-safety slice.
- W1-01 migration `0006 · configuration` adds six tables (`configuration_settings`,
  `configuration_retention_policies`, `configuration_product_lines`,
  `configuration_products`, `configuration_price_items`, `money_accounts`) for
  **19** schema-owned tables. The fixture-loaded Ashaiman tenant measured
  **168 KB** on local workerd (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); a
  freshly onboarded shop with settings/product/price/money rows measured **176
  KB** (`smoke-configuration.mjs`). The frame is the Ashaiman tenant, so it was
  aligned to `0006 · configuration`, `6 applied · 0 pending`, `168 KB · 19
  tables`, regenerated, re-audited and re-inspected 2026-12-17.
- W1-03 migration `0007 · pricing tax credit` adds four tables
  (`configuration_price_actors`, `configuration_tax_rates`,
  `configuration_tax_rate_parts`, `configuration_credit_terms`) plus window
  indexes for **23** schema-owned tables. The fixture-loaded Ashaiman tenant
  measured **208 KB** on local workerd (`smoke-tenant-do.mjs`); the W1-03
  fresh-shop pricing smoke measured **216 KB** after adding pricing, tax-rate
  and credit-terms rows (`smoke-pricing.mjs`). The frame is the Ashaiman
  tenant, so it was aligned to `0007 · pricing tax credit`, `7 applied · 0
  pending`, `208 KB · 23 tables`, regenerated, re-audited and re-inspected
  2026-12-17.
- W1-04 migration `0008 · dispatch masters` adds eight dispatch tables
  (`dispatch_customers`, `dispatch_vehicles`, `dispatch_riders`,
  `dispatch_routes`, `dispatch_route_versions`, `dispatch_route_stops`,
  `dispatch_trip_snapshots`, `dispatch_trip_snapshot_stops`) plus
  `idx_route_stops_customer` and `idx_trip_snapshots_rider` for **31**
  schema-owned tables. The fixture-loaded Ashaiman tenant measured **288 KB**
  on local workerd (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); the W1-04
  fresh-shop dispatch smoke measured **296 KB** after adding customers,
  vehicles, riders and routes (`smoke-dispatch.mjs`). The frame is the
  Ashaiman tenant, so it was aligned to `0008 · dispatch masters`, `8 applied
  · 0 pending`, `288 KB · 31 tables`, regenerated, re-audited and re-inspected
  2026-12-17.
- W2-01 migration `0009 · production runs` adds four production tables
  (`production_runs`, `production_run_transitions`,
  `production_material_issues`, `production_material_issue_lines`) plus
  `idx_production_runs_date`, `idx_production_transitions_run` and
  `idx_material_issues_run` for **35** schema-owned tables. The fixture-loaded
  Ashaiman tenant measured **332 KB** on local workerd
  (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); the W2-01 fresh-shop production
  smoke measured **340 KB** after adding runs, issues and film-norm settings
  (`smoke-production.mjs`). The frame is the Ashaiman tenant, so it was aligned
  to `0009 · production runs`, `9 applied · 0 pending`, `332 KB · 35 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W2-02 migration `0010 · production costing` adds four costing tables
  (`configuration_rate_cards`, `production_run_cost_lines`,
  `production_reject_reasons`, `production_run_rejects`) plus
  `idx_rate_cards_code`, `idx_run_cost_lines_run` and `idx_run_rejects_run`
  for **39** schema-owned tables. The fixture-loaded Ashaiman tenant measured
  **372 KB** on local workerd (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); the
  W2-02 fresh-shop costing smoke measured **380 KB** after adding rate cards,
  cost lines and reject reasons (`smoke-costing.mjs`). The frame is the
  Ashaiman tenant, so it was aligned to `0010 · production costing`, `10 applied
  · 0 pending`, `372 KB · 39 tables`, regenerated, re-audited and re-inspected
  2026-12-17.
- W2-03 migration `0011 · qa release` adds four QA tables
  (`production_qc_specs`, `production_qc_spec_tests`, `production_qa_decisions`,
  `production_qa_checks`) plus `idx_qc_spec_tests_code`, `idx_qa_decisions_run`
  and `idx_qa_checks_decision` for **43** schema-owned tables. The fixture-loaded
  Ashaiman tenant measured **412 KB** on local workerd
  (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); the W2-03 fresh-shop QA smoke
  measured **428 KB** after adding a QC spec, a run with costs and QA decisions
  (`smoke-qa.mjs`); configuration/pricing/dispatch/production/costing smokes
  measured **420 KB**. The frame is the Ashaiman tenant, so it was aligned to
  `0011 · qa release`, `11 applied · 0 pending`, `412 KB · 43 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W2-04 migration `0012 · batch traceability` adds four batch/recall tables
  (`production_batches`, `production_batch_allocations`, `production_recalls`,
  `production_recall_notices`) plus five indexes for **47** schema-owned tables.
  The fixture-loaded Ashaiman tenant measured **468 KB** on local workerd
  (`smoke-tenant-do.mjs`, `smoke-backup.mjs`); the W2-04 fresh-shop batch smoke
  measured **476 KB** after two batches, recalls and notices
  (`smoke-batch.mjs`); configuration/pricing/dispatch/production/costing/batch
  smokes measured **476 KB**, QA smoke **484 KB**. The frame is the Ashaiman
  tenant, so it was aligned to `0012 · batch traceability`, `12 applied · 0
  pending`, `468 KB · 47 tables`, regenerated, re-audited and re-inspected
  2026-12-17.
- W2-05 migration `0013 · recall credits` adds one table
  (`production_recall_credits`) plus `idx_recall_credits_recall`,
  `idx_recall_credits_stop_kind` and append-only triggers on credits and recall
  notices for **48** schema-owned tables. The fixture-loaded Ashaiman tenant
  measured **488 KB** on local workerd (`smoke-backup.mjs`); the W2-05 fresh
  recall-credit smoke measured **496 KB** with fixture day, frame batch, notices
  and credits (`smoke-recall-credit.mjs`); the fresh batch smoke measured
  **496 KB**. The frame is the Ashaiman tenant, so it was aligned to
  `0013 · recall credits`, `13 applied · 0 pending`, `488 KB · 48 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W2-06 migration `0014 · material ledger` adds six tables
  (`payables_suppliers`, `stock_goods_received`, `stock_goods_received_lines`,
  `stock_movements`, `payables_supplier_bills`, `payables_supplier_bill_lines`)
  plus `idx_goods_received_date`, `idx_goods_received_lines_doc`,
  `idx_stock_movements_date`, `idx_stock_movements_lot`,
  `idx_stock_movements_ref`, `idx_supplier_bills_supplier`,
  `idx_supplier_bill_lines_doc` and append-only triggers
  `trg_stock_movements_no_update` / `trg_stock_movements_no_delete` for **54**
  schema-owned tables. The fixture-loaded Ashaiman tenant measured **556 KB**
  on local workerd (`smoke-backup.mjs`); the W2-06 fresh stock smoke measured
  **564 KB** with supplier, goods received, issue and bill
  (`smoke-stock.mjs`). The frame is the Ashaiman tenant, so it was aligned to
  `0014 · material ledger`, `14 applied · 0 pending`, `556 KB · 54 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W2-07 migration `0015 · stock count transfer` adds three tables
  (`stock_counts`, `stock_count_lines`, `stock_transfers`) plus
  `idx_stock_counts_date`, `idx_stock_count_lines_doc`,
  `idx_stock_transfers_date` and append-only triggers on all three for **57**
  schema-owned tables. The fixture-loaded Ashaiman tenant measured **592 KB**
  on local workerd (`smoke-backup.mjs`); the W2-07 fresh stock-count smoke
  measured **600 KB** after opening count, delivery, two runs, two batches,
  closing/variance counts and a stock transfer (`smoke-stock-count.mjs`). The
  frame is the Ashaiman tenant, so it was aligned to
  `0015 · stock count transfer`, `15 applied · 0 pending`, `592 KB · 57 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W3-01 migration `0016 · load out` adds four tables (`dispatch_load_outs`,
  `dispatch_load_out_stops`, `dispatch_load_out_batches`,
  `dispatch_credit_requests`) plus `idx_load_outs_date`,
  `idx_load_out_stops_customer`, `idx_credit_requests_trip`,
  `idx_credit_requests_status` and append-only triggers on batch allocations
  and credit requests for **61** schema-owned tables. The fixture-loaded
  Ashaiman tenant measured **648 KB** on local workerd (`smoke-backup.mjs`);
  the W3-01 fresh load-out smoke measured **656 KB** after twelve customers,
  one released batch and three load-outs (`smoke-loadout.mjs`). The frame is
  the Ashaiman tenant, so it was aligned to `0016 · load out`, `16 applied ·
  0 pending`, `648 KB · 61 tables`, regenerated, re-audited and re-inspected
  2026-12-17.
- W3-03 migration `0017 · trip settlement` adds three tables
  (`trip_settlements`, `trip_settlement_stops`, `trip_settlement_batches`)
  plus `idx_trip_settlements_date`, `idx_trip_settlement_stops_trip`,
  `idx_trip_settlement_batches_trip` and append-only triggers on all three for
  **64** schema-owned tables. The fixture-loaded Ashaiman tenant measured
  **692 KB** on local workerd (`smoke-backup.mjs`); the W3-03 fresh settlement
  smoke measured **700 KB** after two loads, allocations and both posted
  settlement paths (`smoke-settlement.mjs`). The frame is the Ashaiman tenant,
  so it was aligned to `0017 · trip settlement`, `17 applied · 0 pending`,
  `692 KB · 64 tables`, regenerated, re-audited and re-inspected 2026-12-17.
- W3-04 migration `0018 · approvals` adds one table (`approval_decisions`) plus
  unique `idx_approval_decisions_subject`, `idx_approval_decisions_kind` and
  append-only triggers on decisions for **65** schema-owned tables. The
  fixture-loaded Ashaiman tenant measured **708 KB** on local workerd
  (`smoke-backup.mjs`); the W3-04 fresh approvals smoke measured **716 KB**
  after two load-outs, two credit decisions and a variance resolution
  (`smoke-approvals.mjs`). The frame is the Ashaiman tenant, so it was aligned
  to `0018 · approvals`, `18 applied · 0 pending`, `708 KB · 65 tables`,
  regenerated, re-audited and re-inspected 2026-12-17.
- W3-05 migration `0019 · sale documents` adds six tables (`sale_documents`,
  `sale_document_lines`, `sale_document_batches`, `credit_notes`,
  `customer_payments`, `payment_allocations`) plus indexes and append-only
  triggers on all six for **71** schema-owned tables. The fixture-loaded
  Ashaiman tenant measured **800 KB** on local workerd (`smoke-backup.mjs`);
  the W3-05 fresh sale-documents smoke measured **808 KB** after two sales,
  one credit note and one payment (`smoke-sale-documents.mjs`). The frame is
  the Ashaiman tenant, so it was aligned to `0019 · sale documents`, `19
  applied · 0 pending`, `800 KB · 71 tables`, regenerated, re-audited and
  re-inspected 2026-12-17.
- W4-01 migration `0020 · cash book` adds five tables (`money_movements`,
  `money_transfers`, `money_reconciliations`, `money_reconciliation_locks`,
  `money_reconciliation_acceptances`) plus indexes and append-only triggers on
  all five for **76** schema-owned tables. The fixture-loaded Ashaiman tenant
  measured **876 KB** on local workerd (`smoke-backup.mjs`, `smoke-tenant-do.mjs`);
  the W4-01 fresh cashbook smoke measured **884 KB** after fixture loading, an
  opened `MTN-02` account, paired transfer `TR-0001`, lock `RC-0004`/`RC-0005`,
  difference `RC-0006` and manual movement `MV-0002` (`smoke-cashbook.mjs`).
  The frame is the Ashaiman tenant, so it was aligned to `0020 · cash book`,
  `20 applied · 0 pending`, `876 KB · 76 tables`, regenerated, re-audited and
  re-inspected 2026-12-17.
- W4-02 migration `0021 · receivables` adds one table
  (`receivable_write_offs`) plus indexes, append-only triggers and
  `customer_payments.writeoff_minor` for **77** schema-owned tables. The
  fixture-loaded Ashaiman tenant measured **892 KB** on local workerd
  (`smoke-backup.mjs`); the W4-02 fresh receivables smoke measured **900 KB**
  after fixture invoices, customers, route, payment, credit note and write-off
  (`smoke-receivables.mjs`). The frame is the Ashaiman tenant, so it was aligned
  to `0021 · receivables`, `21 applied · 0 pending`, `892 KB · 77 tables`,
  regenerated, re-audited and re-inspected 2026-12-18.
- W4-03 migration `0022 · payables utilities` adds five append-only tables
  (`payables_payouts`, `utility_schedules`, `utility_accruals`,
  `utility_accrual_reversals`, `utility_difference_docs`) plus indexes and
  append-only triggers for **82** schema-owned tables. The fixture-loaded
  Ashaiman tenant measured **952 KB** on local workerd (`smoke-backup.mjs`);
  the W4-03 fresh payables smoke measured **960 KB** after fixture seed,
  payout PV-0007, schedule US-0001, accrual UA-0001, reversal UD-2611-01 and
  payout PV-0008 (`smoke-payables.mjs`). The frame is the Ashaiman tenant, so
  it was aligned to `0022 · payables utilities`, `22 applied · 0 pending`,
  `952 KB · 82 tables`, regenerated, re-audited and re-inspected 2026-12-18.
- W4-04 migration `0023 · tax return` adds one append-only table (`tax_filings`)
  with a unique `period_key` filing lock and `idx_tax_filings_period` for **83**
  schema-owned tables. The fixture-loaded Ashaiman tenant measured **976 KB**
  on local workerd (`smoke-backup.mjs`), and `smoke-tenant-do.mjs` measured
  **968 KB** on the same fixture path. The W4-04 fresh tax smoke measured
  **984 KB** after seeded receipt/invoice documents, configured rates and
  filing `TF-0001` (`smoke-tax.mjs`). The frame is the Ashaiman tenant, so it
  was aligned to `0023 · tax return`, `23 applied · 0 pending`, `976 KB · 83
  tables`, regenerated, re-audited and re-inspected 2026-12-18.
- W4-05 migration `0024 · close audit` adds seven tables (`day_closes`,
  append-only `day_close_attempts` and `day_close_reopens`, `period_snapshots`,
  append-only `period_reopens`, `report_signatures` and append-only
  `audit_trail`) plus date/status/period/document indexes and no-update/no-delete
  triggers for the append-only log tables, taking the schema to **90**
  schema-owned tables. The fixture-loaded Ashaiman tenant measured **1060 KB**
  on local workerd (`smoke-backup.mjs`), and `smoke-tenant-do.mjs` measured
  **1052 KB** on the same fixture path. The W4-05 fresh close smoke measured
  **1336 KB** after opening `MTN-02`, accepting a counted difference, closing
  and reopening the day, closing all 31 December days, filing the return,
  closing/reopening the period and proving audit restore (`smoke-close.mjs`).
  Other fresh smokes measured **1060 KB** (configuration/pricing/dispatch/
  production/costing/batch/stock/stock-count/loadout/dispatch-day/approvals/
  sale-documents) and **1068 KB** (QA/recall-credit/settlement/cashbook/
  receivables/payables/tax). The frame is the Ashaiman tenant, so it was
  aligned to `0024 · close audit`, `24 applied · 0 pending`, `1060 KB · 90
  tables`, regenerated, re-audited and re-inspected 2026-12-18.
- W4-06 adds no migration: the reporting projections, trial balance, statements
  and report documents are derived on read from existing tables. The fresh
  `smoke-reporting.mjs` tenant measured **1076 KB** at `24 applied · 0 pending
  · 90 tables` after onboarding, fixture load, derived report reads, HTML/CSV/
  PDF export, day close and report signatures. The tenant-health frame remains
  aligned to `0024 · close audit`, `24 applied · 0 pending`, `1060 KB · 90
  tables`; it was re-audited and re-measured without a content change.
- W5-01 migration `0025 · rider handset` adds one append-only table
  (`dispatch_rider_stop_events`, keyed by `client_event_id`, with trip/stop/
  customer snapshots, kind, payment mode, bags, amount, reason, note, status,
  request number, local sequence, occurred/received times and receiver) plus
  trip-stop and status indexes and no-update/no-delete triggers for **91**
  schema-owned tables. `node scripts/smoke-rider.mjs` measured **1080 KB** on a
  fresh tenant with twelve customers, a released batch, one loaded trip,
  four rider captures and a pending credit request; its health read is
  `25/0 · 91 tables · 1080 KB`. The frame is aligned to `0025 · rider handset`,
  `25 applied · 0 pending`, `1080 KB · 91 tables`, regenerated, re-audited and
  re-inspected 2026-12-18.
- W5-02 migration `0026 · rider sync` adds two tables
  (`dispatch_rider_devices` and append-only `dispatch_rider_stop_suggestions`)
  plus rider/status and trip-stop/status indexes and no-update/no-delete
  triggers for **93** schema-owned tables. `node scripts/smoke-rider.mjs`
  measured **1112 KB** on a fresh tenant after syncing two events, a duplicate
  replay, a two-device conflict, supervisor revoke, rider wipe ack, owner
  no-wipe revoke and a third device registration; its health read is
  `26/0 · 93 tables · 1112 KB`. The frame is aligned to `0026 · rider sync`,
  `26 applied · 0 pending`, `1112 KB · 93 tables`, regenerated, re-audited and
  re-inspected 2026-12-18.
- W6-02 migration `0027 · ops alerts` adds one table (`ops_alerts`, keyed by
  unique `alert_key`, with kind, subject, basis, due date, state, raised/updated
  and resolved fields) plus state/due and kind indexes for **94** schema-owned
  tables. `node scripts/smoke-ops.mjs` measured **1132 KB** on a fresh tenant
  after onboarding, one released batch with a delivered stop and recall, one
  supplier bill, one revoked rider handset, two cron sweeps, one payout, one
  recall notice and a wipe acknowledgement; its health read is `27/0 · 94 tables
  · 1132 KB`. The frame is aligned to `0027 · ops alerts`, `27 applied · 0
  pending`, `1132 KB · 94 tables`, and the platform rail now carries `Alerts`
  and `Health`; the frame was regenerated, re-audited and re-inspected
  2026-12-18.
- W6-03 migration `0028 · production_telemetry` adds two tables
  (`production_telemetry_events` keyed by `event_id` with a unique
  `(machine, channel, sequence)` stream index, and append-only
  `production_telemetry_rejections` for duplicate attempts) plus run/channel
  and reason/time indexes and no-update/no-delete triggers for **96**
  schema-owned tables. `node scripts/smoke-telemetry.mjs` measured **1156 KB**
  on a fresh tenant after onboarding, one planned production run, a WebSocket
  accepted event, duplicate refusal and film event, two queued pulse events
  and a queued duplicate; its health read is `28/0 · 96 tables · 1156 KB`. The
  frame is aligned to `0028 · production telemetry`, `28 applied · 0 pending`,
  `1156 KB · 96 tables`, and the platform rail now carries `Telemetry`; the
  frame was regenerated, re-audited and re-inspected 2026-12-18.

## W6-04 alignment

- The frame id moved to **13687** when the Platform rail gained `Backup`; the
  health columns, rows and `As of` chip are unchanged (schema 28 · 96 tables ·
  `0028 · production telemetry`).
- `ops-tenant-health.png` was re-exported after the rail change and inspected
  2026-12-18.
