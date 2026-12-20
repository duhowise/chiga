# 62 Recall · RC-0001 · closed — parity with `62 Recall · RC-0001 · closed` (frame 11442)

**Frames:** `62 Recall · RC-0001 · closed` (frame 11442; `designs/renders/62.png`)

**Project:** Chiga · **Slice:** W2-05 · **Scope:** design-slice plus recovery
close, the closed recall contract and the uncredited-recall day-close blocker.
Credit note/refund postings and loss at cost are frame `77`; stock custody is
W2-06/W2-07; the interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10585 (page `06 Documents`, 1216 × 840 logical); PNG
`designs/renders/62.png` (2432 × 1680, scale 2) re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/recalls/:recallNo/close`
and `GET /api/v1/tenants/:tenant/production/recalls/:recallNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
day-close blocker through `GET /api/v1/tenants/:tenant/close/day-close/:date`
in `src/Chiga.Core/FixtureStore.cs`; smoke
`node scripts/smoke-recall-credit.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Recall · RC-0001` · `B-0412-A · 489 good bags · closed 3 December 2026`; meta `Closed 16:20 · Auntie Akos` |
| Report bar | `Batch` `B-0412-A · expires 1 Mar 2027`; `Reason` `Coliform after release`; `Status` `Closed · 489 bags` |
| Custody table | columns `Custody · Bags · Value at cost · Action · Stock movement`; rows `Delivered to customers` `459` `2,570.40` `notified` `no`; `In the depot` `30` `168.00` `quarantined` `yes · zero delta`; `On a vehicle` `0` `0.00` `—` `no`; `Already quarantined` `0` `0.00` `—` `no`; footer `489 bags` · `489` · `2,738.40` · `settled` · `1 movement` |
| Recovery | `Recovery · bags with customers` — `Returned to quarantine` `401`; `Written off · not recoverable` `58` |
| Checks | `Check · 401 returned + 58 written off = 459 delivered` → `459`; `Check · 0 pending = 0 stops to tell` → `0` |
| Actions | `Credit the customers` · `Open the batch` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, closed date/actor, report bar | yes | `POST .../close` stamps `closedAt` from the store clock and `closedBy` from the signed-in actor after the recall is closed; `GET` returns `status: "closed"`, `closedAt`, `closedBy` and the frozen custody snapshot | present (contract) |
| Custody table rows/footer | yes | `RecallResponse.custody[]` keeps the raise-time partition (`delivered`, `depot`, `vehicle`, `quarantined`, plus `Wasted` only when non-zero), valued at the batch CPGB; a closed recall returns the frame's closed action words `notified` and `quarantined` (an open recall returns `notify the stop`/`quarantine`); `Value at cost` total is `489 × 5.60 = 2,738.40` | present |
| Recovery counts | yes | `customerReturns` and `writtenOff` sum `production_recall_notices` outcomes `returned`/`written_off`; `withCustomers = delivered − returned − writtenOff` | present |
| `Check · 401 returned + 58 written off = 459 delivered` | yes | closed response carries the recovery values; trace embeds the recall and carries the strip check with `customerReturns + writtenOff + withCustomers = delivered` | present |
| `Check · 0 pending = 0 stops to tell` | yes | close refuses while any delivered stop has no conversational outcome (`422 Recall close · notice pending`) or while settled bags do not equal delivered bags (`422 Recall close · bags unaccounted`); the register's pending count is then 0 | present |
| `Credit the customers` | yes | `POST .../credit` (frame `77`) requires `Receivables.CreditNotes.Write` + CSRF; the button is shown only on a closed recall with no money and disappears once `money` exists (UI slice) | present (contract); UI deferred |
| `Open the batch` | yes | `GET /production/batches/:batchCode` embeds the closed recall; navigation is UI slice | present (contract); UI deferred |
| `Open the stock position` | yes | stock position and quarantine custody ledger are readable through `GET /stock/position` (W2-06/W2-07) | present (contract) |
| Uncredited-recall day-close blocker | backend | day close returns `blockers[]`; a closed recall raised on that date with settled bags and no `production_recall_credits` produces `recall_credit_missing` / `Recalled bags not credited` / `RC-0001 settled 459 bag(s) with no credit: the revenue is still recognised on water the factory withdrew.`; an open recall, a recall with no settled bags and a credited recall do not block | present (contract); no invented frame row |
| Role, CSRF and refusals | yes | close requires `Production.Releases.Manage` + CSRF (QA); owner/supervisor/accountant 403; anonymous 401; missing recall 404 `Recall · not found`; already closed 409 `Recall close · already closed`; pending 422 `Recall close · notice pending`; unaccounted 422 `Recall close · bags unaccounted`; notice writes after close 422 `Recall notice · recall closed` | present |

- **Missing (recorded, owning slice):** interactive closed-recall screen,
  `Credit the customers` transition and navigation (UI slice); `Open the stock
  position` and quarantine custody (W2-06/W2-07).
- **Invented:** none. Close certifies existing notice facts and never moves the
  raise-time custody snapshot. The frame's 401/58 recovery split is reproduced
  in smoke with stop 1 returned 200 and stop 2 returned 201 + written off 58.
  Frames 04/36/40 are not redrawn: the blocker is a backend `blockers[]` entry
  with the reference wording, not a new day-close control.

## Rework this forced

- `BatchStore.CloseRecall` checks actor, status, pending stops and the bag
  partition, stamps `closed_at`/`closed_by` once, and refuses repeats; all
  closed and settled values are read back through `ReadRecall`.
- Migration `0013 recall credits` adds append-only triggers to
  `production_recall_notices` as well as the new credit table, so notice rows
  cannot be rewritten after closure.
- `FixtureStore.GetDayClose` adds `blockers[]` from closed, settled, uncredited
  recalls raised on the requested business date; the query excludes open
  recalls, zero-settled recalls and credited recalls.
- W2-05 adds 20 design verification checks (461 identities total); `62.png`,
  `77.png` and `ops-tenant-health.png` were exported at scale 2 and inspected
  2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (461 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 80 passed.
- `node scripts/smoke-recall-credit.mjs` → `RECALL CREDIT SMOKE PASS`; close
  refused while pending and while bags were unaccounted, closed with
  `closedBy: Auntie Akos`, recovery `401 + 58 = 459`, day close blocked with
  `recall_credit_missing`, notice after close refused, repeat close refused;
  health `13/0 · 48 tables · SQLite 496 KB`.
- `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS`; fixture-loaded health
  `13/0 · 48 tables · SQLite 488 KB`.
- `python3 scripts/copy-audit.py` → `439 state words · 51 refusal literals · 0
  findings`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
