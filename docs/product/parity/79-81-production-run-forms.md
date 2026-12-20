# 79–81 production run forms — parity with `79 Record a production run` (frame 12176) and `80 Issue material to a run` (frame 12281) and `81 Advance a production run` (frame 12402)

**Frames:** `79 Record a production run` (frame 12176; `designs/renders/79.png`) · `80 Issue material to a run` (frame 12281; `designs/renders/80.png`) · `81 Advance a production run` (frame 12402; `designs/renders/81.png`)

**Project:** Chiga · **Slice:** W2-01, extended in W2-02 · **Scope:**
design-slice plus the three production-run write forms. Reject-reason
configuration/rename is present from W2-02; stock custody balances and QA
release are owned by W2-06/W2-07 and W2-03 and are recorded as deferred below.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 11832, 11937, 12058 — score 100, 0 findings; PNGs
`designs/renders/79.png` (2432 × 1808, scale 2), `80.png` (2432 × 1992, scale
2) and `81.png` (2432 × 1416, scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/runs`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/issues`,
`GET`/`PUT /api/v1/tenants/:tenant/production/reject-reasons[/:code]` and
`POST /api/v1/tenants/:tenant/production/runs/:runNo/{treated,filled,sealed,packed,submit}`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`;
smokes `node scripts/smoke-production.mjs` and `node scripts/smoke-costing.mjs`;
unit tests `ProductionRunTests` and `ProductionCostingTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| 79 page head | `Record a production run` · `Supervisor · 1 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · batch B-0413 · 489 good bags` |
| 79 Run card | `Run number R-0413`, `Batch code B-0413`, `Business date 1 Dec 2026`, `Machine Machine M-01`, `Shift A`, `Operator Yaw Mensah`, `Product Sachet · 500 ml`, `Water source borehole`, `Water drawn —` |
| 79 Output card | `Bags produced 505`, `Rejected 16`, `Good bags 489`, `Best before 1 Mar 2027`, `Shelf life 90 days`, `Batch B-0413 · 489 good bags` |
| 79 Rejects card | `Reject reasons · bags`, `Configure reasons`, `Underfill 16`, `Coded rejects 16` |
| 79 actions | `Create the run`, `Cancel` |
| 80 Issue card | `Run R-0412 · production:M-02 · shift B`, `From depot`, `To production:M-02`, `Document MI-1201-3`, `Issued by Yaw Mensah`, `Posted on 1 Dec 2026` |
| 80 Custody card | `Custody · kg`: `FL-2026-119 · on hand 32.0 kg`, `FL-2026-119 · after 1.0 kg`, `SALT-2026-11 · on hand 30.0 kg`, `SALT-2026-11 · after 0.0 kg`, `Lots 2` |
| 80 Lines card | `Lines`, `Add line`; columns `Material`, `Lot`, `Issued`, `Consumed`, `Returned`, `WIP`, `Value`; rows `Film FL-2026-119 31.0 kg 31.0 kg 0.0 kg 0.0 kg 2,232.00`, `Salt SALT-2026-11 30.0 kg 30.0 kg 0.0 kg 0.0 kg 15.00`; foot `Issued 2 lots 61.0 kg 61.0 kg 0.0 kg 0.0 kg 2,247.00` |
| 80 actions | `Issue material`, `Cancel` |
| 81 Stage card | `Run R-0412 · batch B-0412-B`, `Current stage Planned`, `Next stage Treated`, `Machine Machine M-02`, `Shift B` |
| 81 Stages card | `Planned Current`, `Treated Next`, `Filled —`, `Sealed —`, `Packed —`, `QA hold —` |
| 81 actions | `Mark treated`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| 79 Run header controls | yes | `ProductionRunCreateRequest` maps `Run number → runNo`, `Batch code → batchCode`, `Business date → businessDate`, `Machine → machine`, `Shift → shift`, `Operator → operator`, `Product → productSku`, `Water source → waterSource`, `Water drawn → waterDrawnLitres` | present |
| 79 Output controls | yes | `Bags produced → bagsProduced`, `Rejected → bagsRejected`, `Good bags` derived, `Best before → expiryDate` from product shelf life, `Shelf life` from product, `Batch` banner derived | present |
| 79 `Reject reasons · bags` and `Configure reasons` | yes | `ProductionRunCreateRequest.rejects` carries ordered `{ code, bags, note }` lines summing to `bagsRejected`; each run snapshots the label (`Underfill`, `Seal leak`); `GET /production/reject-reasons` seeds the fixed four codes and `PUT /production/reject-reasons/:code` relabels for future runs, matching `83 Reject reasons`; `Configure reasons` target is the contract-only screen link | present (contract); UI deferred |
| 79 `Create the run` / `Cancel` | yes | `POST /production/runs` returns `201 ProductionRunResponse`; `Production.Runs.Write` + CSRF; `Cancel` and both links target `06 Production run`; run number and batch unique (`409`) | present (contract); UI deferred |
| 79 draft banner and chip | yes | `On submit · batch B-0413 · 489 good bags` is the draft preview (505 − 16 = 489); there is no draft table | present (design); UI deferred |
| 80 Issue header controls | yes | `MaterialIssueCreateRequest` maps `Run` (path), `From → fromLocation`, `To → toLocation`, `Document → docNo`, `Issued by → issuedBy`, `Posted on → businessDate`; `docNo` unique, locations differ | present |
| 80 Custody card and `Lots` | yes | stock lot balances (`on hand`/`after`, lots count) are read from `GET /stock/materials` / stock lanes (W2-06/W2-07); W2-01 records the issue document and does not invent a stock balance | present (contract) |
| 80 Lines columns and rows | yes | lines carry `material`, `lot`, `unit`, `issuedQuantity`, `consumedQuantity`, `returnedQuantity`, derived `wipQuantity`, `unitCostMinor`, derived `valueMinor`; rows order by `seq` | present |
| 80 Lines foot and `Add line` | yes | totals sum issued/consumed/returned/WIP/value; `Add line` has no separate endpoint because the complete ordered line array is posted; at least one line required | present (contract); UI deferred |
| 80 `Issue material` / `Cancel` | yes | `POST /production/runs/:runNo/issues` returns `201 MaterialIssueResponse`; refuses `qa_hold` with `422 Run · submitted`; `Cancel` targets `06 Production run` | present (contract); UI deferred |
| 81 Stage controls | yes | `Run`, `Current stage`, `Next stage`, `Machine`, `Shift` are read from the run and its current status; the next stage is derived from the fixed path | present |
| 81 Stages card | yes | the six canonical stages are `Planned`, `Treated`, `Filled`, `Sealed`, `Packed`, `QA hold`; the API stores `planned`, `treated`, `filled`, `sealed`, `packed`, `qa_hold` and appends a transition for each move | present |
| 81 `Mark treated` / `Cancel` | yes | `POST /production/runs/:runNo/treated` (and the matching filled/sealed/packed/submit routes) returns the updated run; only the immediate next stage is accepted; `Cancel` targets `06 Production run` | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | `Production.Runs.Write` for create/issue/reject relabel/stage moves, `Production.Runs.Submit` for submit, `Production.Runs.Read` for reads, `X-CSRF-Token` on mutations; `Run ·`, `Material issue ·`, `Reject reason ·` state words; malformed bodies `400 Run · unreadable` / `Material issue · unreadable` / `Reject reason · unreadable` | present |

- **Missing (recorded, owning slice):** `80` custody on-hand/after and lots
  count (W2-06/W2-07); `80` `Add line` UI; interactive form rendering and
  draft previews (UI slice); `81` forms' stage selection is a consequence of
  the endpoint called, not a free value.
- **Invented:** none. `issuedBy` defaults to the signed-in supervisor when
  omitted; `wipQuantity` is derived rather than typed; reject labels are the
  fixed vocabulary's stored shop labels snapshotted onto the run; no custody
  balance was fabricated.

## Rework this forced

- `ProductionStore.CreateRun` validates every header field, product existence,
  shelf life, positive water reading, and `bagsRejected ≤ bagsProduced` before
  writing the run and its initial `planned` transition.
- `RecordMaterialIssue` validates document uniqueness, distinct locations,
  posted date, at least one line, positive issued quantity, non-negative
  consumed/returned, `consumed + returned ≤ issued`, and non-negative unit
  cost; WIP and value are derived, and a `qa_hold` run refuses a new issue.
- `AdvanceRun` enforces the six-state path with append-only transitions and
  locks the run at `qa_hold`.
- W2-01 added 22 design identities (384 total), including all 15 record-run
  controls, two actions, two reject controls, six issue controls, seven line
  columns, two issue actions, five advance controls, two advance actions and
  the five frame placements; frame geometry and text did not change and
  `79.png`, `80.png` and `81.png` were re-exported at scale 2 and inspected
  2026-12-17.
- W2-02 wires the `79` reject card to reason-coded lines (`422 Run · reject
  reason required` when missing, `Run · rejects disagree` on sum mismatch,
  `Run · reject reason unknown` on an unknown code) and the `Configure
  reasons` target to `GET`/`PUT /production/reject-reasons`; frame 83 is the
  vocabulary screen parity record. W2-02 added 11 design identities (395
  total) across frames `82`/`83`; the W2-01 frames were not re-geometried and
  were re-inspected at scale 2 on 2026-12-17.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
