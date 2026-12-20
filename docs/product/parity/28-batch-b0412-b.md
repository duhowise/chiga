# 28 Batch · B-0412-B — parity with `28 Batch · B-0412-B` (frame 6575)

**Frames:** `28 Batch · B-0412-B` (frame 6575; `designs/renders/28.png`)

**Project:** Chiga · **Slice:** W2-04 · **Scope:** design-slice plus the batch
trace, start-recall overlay and second-batch recall contract. Dispatch
delivery list/stop split and the sale receipt are W3-01/W3-02/W3-05; stock
custody/quarantine is W2-06/W2-07; recall close/credit is W2-05; the
interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5263 (page `03 QA`, 1448 × 944 logical); PNG `designs/renders/28.png`
(2896 × 1888, scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/production/batches/:batchCode`,
`POST /api/v1/tenants/:tenant/production/batches/:batchCode/recalls`,
`GET /api/v1/tenants/:tenant/production/recalls/:recallNo` and
`GET /api/v1/tenants/:tenant/production/batches` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
smoke `node scripts/smoke-batch.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Batch B-0412-B` · `Run R-0412 · machine · shift B · film lot FL-2026-119 · released 16:00` · chip `Best before 1 Mar 2027 · 90 days from release` |
| Search / actions | search `B-0412-B`; `Export delivery list` · `Start recall` |
| Start-recall sheet | `Recall · reason codes` — `Coliform after release`, `Customer complaint`, `Seal failure`; `Recall the batch · notify 1 stop` |
| Disposition | `Disposition of the 489 good bags` — `Delivered` `16`, `Returned` `0`, `On vehicle` `0`, `Undispatched` `473`, `Wasted` `0`; `Check · 16 + 0 + 0 + 473 + 0 = 489` |
| Custody strip | `Custody` `Depot` `473`, `On vehicle` `0`, `Quarantine` `0`; `Custody · not a disposition` |
| Stops table | one row `Adjei Kojo Provisions` · `T-1201-B` · `GT-8832-22` · `Kofi` · `16` · `0` · `SR-1201-B08` · `192.00`; footer `1 stop · 1 trip` · `1 vehicle` · `16` · `0` · `1 document` · `192.00` |
| Notes | `Adjei Kojo · delivered 35 · B-0412-A 19 · B-0412-B 16` · `Depot on hand · 473 · FEFO` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, batch/run/film/expiry | yes | batch snapshot from QA release carries `B-0412-B`, run `R-0412`, machine/shift from run, film lot and expiry/shelf-life; list is ordered by expiry then code (FEFO) | present (film lot snapshots first film issue; machine code is the run's configured machine text) |
| `Export delivery list` | yes | `GET /dispatch/delivery-list/:batchCode` (W3-02) supplies the delivery-list document | present (contract; interactive UI deferred) |
| `Start recall` | yes | `POST /production/batches/:batchCode/recalls` requires `Production.Releases.Manage` + CSRF; only a `released` run with no recall may be raised (`409 Recall · already raised`, `422 Recall · batch not released`); one recall per batch | present (contract); UI deferred |
| Reason codes and confirm | yes | request takes a free-text `reason` (max 200, required); the three frame chips are the UI presets; the confirm count is the register's delivered-stop count (`notify {n} stop[s]`) computed from delivered allocations. For the frame's B, one delivered stop gives `Recall the batch · notify 1 stop` | present (contract; no invented reason vocabulary; the chips are UI presets) |
| Disposition and check | yes | trace derives `16 delivered`, `473 undispatched`, `0 on vehicle`, `0 wasted`, depot `473`; check label `Check · 16 + 0 + 0 + 473 + 0 = 489` holds | present |
| Custody strip | yes | `Depot 473` at the snapshot; quarantine 0 until stock ledger W2-06/W2-07 | present (quarantine 0 recorded W2-06/W2-07) |
| Stops row and footer | yes | one stop row from `delivered` lineage: customer snapshot, trip, vehicle, rider, 16 delivered, 0 returned, document and 192.00 value; totals 1 stop/trip/vehicle/document/16/0/192.00 and check `1 served + 0 skipped = 1 stop` | present (contract); sale receipt posting W3-05 |
| `This batch only` notes | yes | rows are batch-scoped; dispatch daily and delivery-list reads (W3-01/W3-02) carry the cross-batch and depot FEFO basis | present (contract) |
| Empty/loading/error/permission states | shell | global state cards; backend refuses anonymous 401, owner/supervisor recall writes 403, malformed body 400 `Recall · unreadable`, missing batch 404 | present (contract); UI deferred |

- **Missing (recorded, owning slice):** delivery list export (W3-02); receipt
  link (W3-05); cross-batch split/FEFO note (W3-01/W3-02); stock quarantine
  (W2-06/W2-07); interactive overlay/loading/empty states (UI slice).
- **Invented:** none. `Start recall` posts the same recall document as frame 53;
  the frame's reason chips store the chosen text as the reason snapshot and
  the one-stop count is computed, not a second control.

## Rework this forced

- `BatchStore.RaiseRecall` snapshots the disposal partition at raise
  (`Delivered 16`, `Depot 473`, `Vehicle 0`, `Quarantined 0`, `Wasted 0`), the
  batch's own CPGB (580) and currency, and generates the next sequential recall
  number (`RC-0002`).
- `BatchRecallTests.Recall_Rows_Value_Each_Batch_At_Its_Own_Cost_And_Carry_Wasted_When_Present`
  proves the second batch's 16/473 partition, CPGB 580, `283,620` value,
  `Check · 16 + 473 = 489 good bags` and `Check · 489 bags × 5.80 = 2,836.20`.
- `scripts/smoke-batch.mjs` releases `B-0412-B` at CPGB 580, allocates 16 bags
  to one stop, raises `RC-0002`, and proves the same values through workerd.
- W2-04 checks cover the B lanes, custody, actions, reason labels and confirm
  text (441 identities total); `28.png` exported at scale 2 and inspected
  2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (441 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 78 passed.
- `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS`; trace B
  `Delivered 16`, `Undispatched 473`, `Depot 473`, check
  `Check · 16 + 0 + 0 + 473 + 0 = 489`; recall `RC-0002`, CPGB 580, value
  `283,620`, checks `Check · 16 + 473 = 489 good bags` and
  `Check · 489 bags × 5.80 = 2,836.20`; fresh-shop health `12/0 · 47 tables ·
  476 KB`.
- `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals · 0
  findings`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
