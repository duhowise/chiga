# 07 Batch traceability — parity with `07 Batch traceability` (frame 5719)

**Frames:** `07 Batch traceability` (frame 5719; `designs/renders/07.png`)

**Project:** Chiga · **Slice:** W2-04 · **Scope:** design-slice plus the batch
snapshot, allocation lineage, custody partition and trace contract. Dispatch
delivery lists, sale-document posting and stock quarantine ledgers are owned
by W3-01/W3-02/W3-05 and W2-06/W2-07; recall close/credit is W2-05; the
interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4941 (page `03 QA`, 1448 × 1936 logical); PNG `designs/renders/07.png`
(2896 × 3872, scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/production/batches`,
`GET /api/v1/tenants/:tenant/production/batches/:batchCode`,
`POST /api/v1/tenants/:tenant/production/batches/:batchCode/allocations`,
`POST /api/v1/tenants/:tenant/production/batches/:batchCode/recalls`,
`GET /api/v1/tenants/:tenant/production/recalls/:recallNo` and
`GET`/`POST /api/v1/tenants/:tenant/production/recalls/:recallNo/notices` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs` and
`ProductionStore.ReleaseRun`; smoke `node scripts/smoke-batch.mjs`; unit tests
`BatchRecallTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Batch B-0412-A` · `Run R-0411 · machine M-01 · shift A · film lot FL-2026-118 · released 12:30` · chip `Best before 1 Mar 2027 · 90 days from release` |
| Search / actions | search `B-0412-A`; `Export delivery list` · `Open the recall` |
| Recall card | `Recall · RC-0001` — `Reason` `Coliform after release`; `Raised` `10:05 · 2 Dec 2026`; `Closed` `16:20 · 3 Dec 2026`; `Stops` `3 told · 0 pending`; `Money` `Credited · RC-0001` |
| Disposition | `Disposition of the 489 good bags` — `Delivered` `459`, `Unsold returns` `30`, `On vehicle` `0`, `Undispatched` `0`, `Wasted` `0`; `Check · 459 + 30 + 0 + 0 + 0 = 489` |
| Recall strip | `Recall · 459 delivered` — `Customer returns` `401`, `Written off` `58`, `With customers` `0`; `Check · 401 + 58 + 0 = 459 delivered` |
| Custody strip | `Custody` `Depot` `30`, `On vehicle` `0`, `Quarantine` `0`; `Custody · not a disposition` |
| Stops table | `Customer · Trip · Vehicle · Rider · Delivered · Returned · Documents · Value`; 20 rows; footer `20 stops · 2 trips` · `2 vehicles` · `459` · `30` · `19 documents · 1 skipped stop` · `5,508.00` |
| Notes | `Adjei Kojo · 19 this batch · 16 B-0412-B · FEFO` · `Community 22 Kiosk · skipped · 28 returned · no document` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header batch, run, machine, shift, operator, film lot, expiry | yes | `BatchTraceResponse` joins the batch snapshot and run: `code`, `runNo`, `machine`, `shift`, `operator`, `filmLot`, `expiryDate`, `shelfLifeDays`, `releasedAt`, `releasedBy`; `filmLot` snapshots the run's first film material lot | present |
| Search / `Export delivery list` | yes | trace is readable by batch code; `GET /dispatch/delivery-list/:batchCode` (W3-02) supplies the delivery-list document | present (contract: delivery list; interactive UI deferred) |
| `Open the recall` | yes | `BatchTraceResponse.recall` embeds the recall document; `GET /production/recalls/:recallNo` returns it; `recalled`/`recallNo` also appear on the batch list | present (contract); UI deferred |
| Recall card Reason / Raised / Stops | yes | recall snapshots `reason`, `raisedOn`/`raisedAt`/`raisedBy`, `toldStops`/`pendingStops`; notice acts drive told/pending | present |
| Recall card `Closed` / `Money` | yes | recall close (`POST …/production/recalls/:recallNo/close`) and credit (`POST …/production/recalls/:recallNo/credit`) are W2-05 | present (contract) |
| Disposition lanes and check | yes | `BatchStore.GetTrace` derives `delivered`, `unsoldReturns`, `onVehicle`, `undispatched`, `wasted` from append-only allocation rows (`undispatched` is the unallocated remainder); `checks[]` carries the exact `Check · 459 + 30 + 0 + 0 + 0 = 489` label and a boolean that fails visibly if the partition does not tie | present |
| Recall strip and check | yes | notice outcomes `returned`/`written_off` and `withCustomers = delivered − returns − writtenOff`; `checks[]` carries `Check · 401 + 58 + 0 = 459 delivered` | present (contract); recovery close/credit W2-05 |
| Custody strip | yes | trace returns `disposition.depot`, `onVehicle`, `quarantine`; depot is `good − delivered − onVehicle − wasted`; for a recalled batch the recall snapshot is returned (stamped at raise and not moved); quarantine is 0 until the stock ledger (W2-06/W2-07) | present (quarantine 0 recorded as missing W2-06/W2-07) |
| Stops table columns and rows | yes | `BatchTraceResponse.rows[]` groups `delivered`/`unsold_return` lineage by trip/stop with customer snapshot, trip, vehicle, rider, delivered bags, returned unsold bags, documents and value; a skipped stop with zero delivered and returned bags still draws as a row | present (contract); documents/values are lineage metadata, sale-document posting is W3-05 |
| Footer stops, trips, vehicles, documents, served/skipped | yes | trace totals derive `stops`, `trips`, `vehicles`, `documents`, `servedStops`, `skippedStops`, delivered/returned totals and value; checks `Check · n served + n skipped = n stops` and `Check · n documents = n served stops` hold when the lineage carries a document per served stop | present |
| Row link to a sale receipt | yes | row document metadata is present; receipt/invoice documents are readable through `GET /sales/documents/:docNo` (W3-05) | present (contract) |
| `This batch only` notes | yes | rows are batch-scoped; dispatch daily and delivery-list reads (W3-01/W3-02) carry the cross-batch and FEFO basis | present (contract) |
| Empty/loading/error/permission states | shell | global state cards `09 States`/`59 Shell states`; backend refuses anonymous `401 Session · signed out`, missing grant/CSRF `403 Access · not permitted` and missing batch `404 Batch · not found` | present (contract); UI states deferred |

- **Missing (recorded, owning slice):** delivery-list export and stop-line links
  (W3-02/W3-05); recall close and money/credit card (W2-05); stock quarantine
  custody (W2-06/W2-07); cross-batch `This batch only` notes (W3-01/W3-02);
  interactive screen and loading/empty UI (UI slice).
- **Invented:** none. No second ledger: batches are snapshots created at QA
  release, allocation rows are append-only custody/lineage metadata, and all
  values on the trace are the batch's own `goodBags × costPerGoodBagMinor` or
  supplied lineage documents/values.

## Rework this forced

- `ProductionStore.ReleaseRun` now creates/refreshes a `production_batches` row
  at QA release with good bags, CPGB, currency, expiry, shelf life, release
  actor/time and film lot; migration `0012 batch_traceability` backfills runs
  that already had a `released` decision.
- `BatchStore` owns the append-only `production_batch_allocations` lineage
  (`delivered`, `unsold_return`, `on_vehicle`, `wasted`), validates the total
  allocation against good bags and snapshots customer names from the W1-04
  customer master.
- `GetTrace` computes the disposition partition, stop rows, totals and checks
  from the lineage; a recall snapshot never moves. The same read is used by the
  recall and notice registers.
- W2-04 added 28 design verification checks (441 identities total), covering
  trace lanes, partition, recall strip, custody strip, table rows/footer,
  check labels, recall/B/notice rows and actions; `07.png`, the other W2-04
  frames and tenant health were exported at scale 2 and inspected 2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS`: 441 identities,
  118 frames audited/measured, 118 frames on 8 pages, no painted overlaps.
- `dotnet test Chiga.slnx --no-restore` → 78 passed, including 5
  `BatchRecallTests`.
- `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS`; `B-0412-A` released at
  CPGB 560, allocations 459 delivered / 30 unsold, trace partition and checks
  hold, recall `RC-0001` custody rows and `Check · 489 bags × 5.60 = 2,738.40`
  hold, notice outcomes/refusals exercised, `RC-0002` at 16/473 and CPGB 580
  holds; health `12 applied · 0 pending · 47 tables · SQLite 476 KB` on the
  fresh batch shop.
- `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals · 0
  findings`.

## Continuation — W2-05 (2026-12-17)

The recall card's `Closed` and `Money` fields now read from the same trace:
after `POST .../recalls/:recallNo/close` the embedded recall returns
`status: "closed"`, `closedAt`, `closedBy`, `customerReturns`/`writtenOff` and
the recovery strip check; after `POST .../recalls/:recallNo/credit` it also
embeds `money` with document rows and the partition/loss-at-cost checks. The
trace value identity and custody snapshot are unchanged. Full frame and API
evidence is in `62-recall-rc-0001-closed.md` and
`77-recall-rc-0001-credited.md`.
