# 67 Audit trail — parity with `67 Audit trail` (frame 9156)

**Frames:** `67 Audit trail` (frame 9156; `designs/renders/67.png`)

**Project:** Chiga · **Slice:** W4-05 · **Scope:** design-slice plus the
read-only audit trail contract: close proof, stored audit rows, derived posted
record projections, period filter and backup/restore. Interactive filtering UI
is deferred.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7552 (page `04 Accountant`); PNG `designs/renders/67.png` (2896 × 2048,
scale 2; frame 1448 × 1024) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/audit[?from=&to=&limit=]`
(alias `/audit/trail`) backed by `src/Chiga.Core/AuditTrailStore.cs` and
`CloseStore.GetAuditTrail`; `Reporting.Ledger.Read`; smoke
`node scripts/smoke-close.mjs`; tests `CloseAuditTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Audit trail` · `Changes · by object` · `1 Dec – 13 Dec 2026` |
| Report bar | `Period` `1 Dec – 13 Dec 2026`; `Basis` `Audit rows`; `Status` `Posted` |
| Close proof card | `Close proof` — `Period` `1 Dec – 1 Dec 2026`; `Mapping` `v2`; `Documents read` `Runs 2 · trips 2 · receipts 19 · invoices 2`; `Bags · attempt 1` `0 · Balanced`; `Money · attempt 1` `0.00 · Balanced`; `Closed by` `Auntie Akos 18:52` |
| Table | columns `Recorded`, `Actor`, `Object`, `Action`, `Reason`, `Document`; rows `13 Dec 12:20` `Auntie Akos` `Credit note CN-0001` `Posted` `Damaged goods` `CN-0001`; `13 Dec 18:05` `Yaw Mensah` `Settlement T-1201-B` `Settled` `Cash short · approved` `T-1201-B`; `13 Dec 10:15` `Auntie Akos` `Sale INV-0891` `Posted` `Credit sale` `INV-0891`; foot `3 rows` / `3 documents` |
| Footer note | `Posted records · actor · time · device` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Period, basis and status | yes | `AuditTrailResponse` returns `from`, `to`, `periodLabel: 1 Dec – 13 Dec 2026`, `basis: Audit rows`, `statusLabel: Posted`, rows and footer; defaults resolve the current month | present (contract); smoke proves the December period label and `Posted` |
| Close proof | yes | `proof` is a `DayCloseProofResponse` for the latest closed fixture day with activity in range: `periodLabel`, `mappingVersion: v2`, `documentsRead: Runs 2 · trips 2 · receipts 19 · invoices 2`, attempt checks `Bags · attempt N` / `0 · Balanced` and `Money · attempt N` / `0.00 · Balanced`, `closedByLabel`, shop name and reopen history | present; smoke proves proof documents and `CloseAuditTests` proves attempt labels |
| Stored audit rows | yes | `audit_trail` stores close/reopen, signature, period, backup and other append events with actor, object, action, reason, document, kind, recorded time and no-update/no-delete triggers | present; smoke proves day-close/reopen rows and append-only refusal |
| Posted record projections | yes | `AuditTrailStore.List` merges stored rows with derived projections from `sale_documents` (`Sale receipt/invoice …` `Posted`), `credit_notes` (`Credit note …` `Posted`), `trip_settlements` / settled `fixture_trips` (`Settlement …` `Settled` or variance pending) and `approval_decisions` (`Approval …` outcome) | present; smoke proves `Sale invoice INV-0891` and `Settlement T-1201-B` rows |
| Row table and ordering | yes | response rows carry `recordedAt`, `recordedLabel`, `actor`, `object`, `action`, `reason`, `document`, `kind`, `source` (`stored` or `derived`), ordered newest first; cap default 200 / max 500; `limit <= 0` or non-integer refuses `422 Audit trail · limit invalid` | present; the frame's three sample rows are a snapshot while the runtime list is computed from the tenant's own records |
| Backup/restore | not drawn | snapshot format 1 sets `AuditTrail` when schema version ≥ 24; restore deletes and re-inserts the saved audit rows under dropped/recreated triggers; smoke proves a post-backup restore removes the probe row and restores the count; `CloseAuditTests` proves delete triggers remain enforced | present (contract and tests) |
| Role and period gates | no separate frame | reads require `Reporting.Ledger.Read` (accountant; owner is refused 403 in smoke); anonymous `401 Session · signed out`; invalid `from`/`to` `422 Audit trail · period invalid`; non-GET `405 Method · not available` | present |
| `device` note | yes | runtime records actor and time but no device field in `audit_trail` or the row DTO | divergence recorded: device attribution is not stored in this slice |

- **Missing (recorded, owning slice):** interactive table filters, row links
  and navigation are the UI slice; device attribution is not captured in W4-05.
- **Invented:** none. The trail is either an append-only stored row or a
  projection of posted tenant documents; no second ledger is written.
- **Divergences recorded:** frame 67's `1 Dec – 13 Dec 2026` and three sample
  rows are a design snapshot; runtime defaults to the current month and derives
  document/settlement projections from actual tenant records. The footer's
  `device` word is drawn but the append-only contract stores actor and time
  only. `CloseAuditTests` and `smoke-close.mjs` prove the close proof, the
  projection rows, period filtering, role gates and audit restore.

## Rework this forced

- Migration `0024 · close audit` adds append-only `audit_trail` with indexes and
  update/delete triggers; `AuditTrailStore.Append`/`List`/`RestoreRows` serve
  stored and derived rows and snapshot restore.
- `TenantStore.ExportSnapshot`/`RestoreSnapshot` now carry `AuditTrail` at
  schema version 24+, and `CloseStore.GetAuditTrail` picks the latest closed
  fixture day with activity so the proof reads the correct day after a month
  closes.
