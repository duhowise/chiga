# 53 Recall · RC-0001 — parity with `53 Recall · RC-0001` (frame 11228)

**Frames:** `53 Recall · RC-0001` (frame 11228; `designs/renders/53.png`)

**Project:** Chiga · **Slice:** W2-04 · **Scope:** design-slice plus the recall
raise, custody snapshot, value identity and notice register. Recovery close,
customer credit/refund, loss at cost and the day-close blocker are W2-05; the
stock position is W2-06/W2-07; the interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10371 (page `06 Documents`, 1216 × 704 logical); PNG
`designs/renders/53.png` (2432 × 1408, scale 2) re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/batches/:batchCode/recalls`,
`GET /api/v1/tenants/:tenant/production/recalls/:recallNo` and
`GET`/`POST /api/v1/tenants/:tenant/production/recalls/:recallNo/notices` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
smoke `node scripts/smoke-batch.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Recall · RC-0001` · `B-0412-A · 489 good bags · raised 2 December 2026` · `Raised 10:05 · Auntie Akos` |
| Report bar | `Batch` `B-0412-A · expires 1 Mar 2027`; `Reason` `Coliform after release`; `Status` `Open · 489 bags` |
| Custody table | columns `Custody · Bags · Value at cost · Action · Stock movement`; rows `Delivered to customers` `459` `2,570.40` `notify the stop` `no`; `In the depot` `30` `168.00` `quarantine` `yes · zero delta`; `On a vehicle` `0` `0.00` `—` `no`; `Already quarantined` `0` `0.00` `—` `no`; footer `489 bags` · `489` · `2,738.40` · `1 quarantine` · `1 movement` |
| Checks | `Check · 459 + 30 = 489 good bags` → `489`; `Check · 489 bags × 5.60 = 2,738.40` → `2,738.40` |
| Actions | `Notify the stops` · `Close the recall` · `Open the batch` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, batch, expiry, raised date/actor | yes | `RecallResponse` returns `recallNo`, `batchCode`, `batchExpiryDate`, `goodBags`, `raisedOn`, `raisedAt`, `raisedBy`; `raisedAt` is the store clock ISO time and the UI renders its time/date | present (contract) |
| Reason and status chips | yes | `reason` snapshots the raise text; `status` is `open`; the UI label `Open · 489 bags` is `status` + `goodBags` | present |
| Custody table columns | yes | `RecallResponse.custody[]` rows carry `custody`, `bags`, `valueMinor`, `action`, `stockMovement`; values are `bags × batch CPGB` | present |
| Four custody rows and footer | yes | `ReadRecall` always draws `Delivered to customers`, `In the depot`, `On a vehicle`, `Already quarantined` (plus `Wasted` only when non-zero); footer totals derive `bags`, value, quarantine action count and movement count | present (`Wasted` conditional; zero-value quarantine recorded as W2-06/W2-07) |
| Checks and value identity | yes | checks carry exact labels; zero lanes omitted in the partition label (`459 + 30 = 489 good bags`), `Check · 489 bags × 5.60 = 2,738.40`; `valueMinor = goodBags × CPGB = sum(custody values)` | present |
| `Notify the stops` | yes | `GET /production/recalls/:recallNo/notices` returns the register; `POST` records told/unreachable/returned/written_off; navigation is UI slice | present (contract); UI deferred |
| `Close the recall` | yes | `POST …/production/recalls/:recallNo/close` (W2-05) closes the recall; `closedAt`/`closedBy` are null while open | present (contract) |
| `Open the batch` | yes | `GET /production/batches/:batchCode` returns the batch trace with embedded recall; navigation is UI slice | present (contract); UI deferred |
| `Open the stock position` | yes | `GET /stock/position` (W2-06/W2-07) reads the stock lanes and quarantine custody | present (contract) |
| Refusals and role gates | yes | QA writes only (`Production.Releases.Manage` + CSRF); `Production.Batches.Read` reads; anonymous 401; owner/supervisor 403; malformed `400 Recall · unreadable`; duplicate `409 Recall · already raised`; invalid status `422 Recall · batch not released`; missing `404 Batch · not found` / `Recall · not found` | present |

- **Missing (recorded, owning slice):** `Close the recall`/closed state and
  money (W2-05); `Open the stock position` and quarantine custody (W2-06/
  W2-07); interactive screen and loading/error UI (UI slice).
- **Invented:** none. The recall is a snapshot over the batch's own allocation
  lineage and CPGB; no second ledger or fabricated valuation exists. A
  `Wasted` custody row is added only when the batch has wasted bags so the
  partition cannot silently drop them; the frame's batch has none.

## Rework this forced

- `BatchStore.RaiseRecall` snapshots the custody partition (delivered, depot,
  on-vehicle, already quarantined, wasted), good bags, CPGB, currency and
  actor/time; `ReadRecall` values every row at that CPGB and builds the two
  checks.
- `BatchRecallTests` proves 459/30/0/0 rows, `2,570.40`/`168.00`/`2,738.40`,
  exact check labels, no partial recall on refusals, and a wasted batch with
  the conditional row.
- `scripts/smoke-batch.mjs` raises `RC-0001` through workerd and proves the
  snapshot, values, checks and role/CSRF/malformed/duplicate refusals.
- W2-04 checks assert the frame's exact recall columns, rows, values,
  quarantine/movement counts, actions and check labels (441 identities);
  `53.png` exported at scale 2 and inspected 2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (441 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 78 passed.
- `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS`; recall `RC-0001` good
  489, delivered 459, depot 30, CPGB 560, value 273,840, custody values
  257,040 / 16,800 / 0 / 0, checks `Check · 459 + 30 = 489 good bags` and
  `Check · 489 bags × 5.60 = 2,738.40`; fresh-shop health `12/0 · 47 tables ·
  476 KB`.
- `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals · 0
  findings`.

## Continuation — W2-05 (2026-12-17)

`Close the recall` now posts `POST /api/v1/tenants/:tenant/production/recalls/:recallNo/close`
(`Production.Releases.Manage` + CSRF, QA) and returns the closed recall:
`status: "closed"`, `closedAt` from the store clock, `closedBy` from the actor,
`customerReturns`/`writtenOff` from notice settlement and `money` null until
credited. Close refuses pending stops (`422 Recall close · notice pending`) and
unaccounted bags (`422 Recall close · bags unaccounted`), and repeats
(`409 Recall close · already closed`). Frames `62 Recall · RC-0001 · closed`
and `77 Recall · RC-0001 · credited` carry the closed/credited states with
parity records `62-recall-rc-0001-closed.md` and
`77-recall-rc-0001-credited.md`; `Open the stock position` remains W2-06/W2-07.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
