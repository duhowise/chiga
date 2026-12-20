# 37 Release checklist — parity with `37 Release checklist · B-0412-A` (frame 10640)

**Frames:** `37 Release checklist · B-0412-A` (frame 10640; `designs/renders/37.png`)

**Project:** Chiga · **Slice:** W2-03 · **Scope:** design-slice plus the QC
spec, release checklist, release/hold/reject decision and expiry-stamp
contract. Culture readings/recall are owned by W2-04 and stock custody/transfer
by W2-06/W2-07; the interactive checklist screen is deferred to the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10640 — score 100, 0 findings; PNG `designs/renders/37.png` (2432 × 3624,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/production/qc-specs`,
`GET /api/v1/tenants/:tenant/production/qc-specs/:id`,
`POST /api/v1/tenants/:tenant/production/qc-specs/:id/corrections`,
`GET /api/v1/tenants/:tenant/production/qa-reasons`,
`GET /api/v1/tenants/:tenant/production/runs/:runNo`,
`GET`/`POST /api/v1/tenants/:tenant/production/runs/:runNo/release`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/hold` and
`POST /api/v1/tenants/:tenant/production/runs/:runNo/reject` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`
and `QcSpecStore.cs`; smoke `node scripts/smoke-qa.mjs`; unit tests
`QaReleaseTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Release checklist · B-0412-A` · `Run R-0411 · machine M-01 · shift A · operator Yaw Mensah` · `12:20 · Auntie Akos` |
| Chips | `Run` `R-0411 · 495 produced · 6 rejected`; `Sample` `LAB-2026-1201-01 · taken 12:05`; `Status` `Not released · micro queued` |
| Production | `Machine · shift` `M-01 · A`; `Operator` `Yaw Mensah`; `Film lot` `FL-2026-118`; `Issue` `MI-1201-1`; `Bags produced` `495`; `Rejected · seal leak` `6`; `Good bags` `489`; `Film g/bag` `61.62 · norm 60.00` |
| Valuation · GH¢ | `Good bags to stock` `489`; `Batch cost each` `5.60`; `Batch value` `2,738.40`; `Best before` `1 Mar 2027`; `Shelf life` `90 days`; `FEFO` `before B-0412-B`; `Check 489 × 5.60 = 2,738.40 · run cost 2,738.40` |
| Release gates · SACHET-01 | columns `Test`, `Method and sample`, `Limit`, `Result`, `Verdict`; ten rows `Fill volume` … `Lot traceable to issue`, all `pass`; foot `10 gates` · `sampled at 10 / 50 / 90 % of the run` · `10 pass · 0 fail` |
| Queued · after release | same columns; `Total coliform` `pending · due 2 Dec 09:00`; `E. coli` `pending · due 2 Dec 09:00`; `Heterotrophic count` `pending · due 4 Dec 09:00`; foot `3 queued` · `fails → recall` · `3 pending` |
| Hold | `Hold · quarantine 489 bags`; chips `Seal leak`, `Underfill`, `Turbidity`, `Coliform`, `Weight below spec`; `Hold and quarantine 489 bags` |
| Actions | `Release 489 bags` · `Hold · choose a reason` · `Back to the queue` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header run, batch, machine, shift, operator | yes | `ProductionRunResponse` returns `runNo`, `batchCode`, `machine`, `shift`, `operator`; QA decision names `runNo` | present |
| `Run` and `Sample` chips | yes | release/hold request carries `sampleRef` and `sampleTakenAt`; `QaDecisionResponse` snapshots both; before a decision `GET /runs/:runNo/release` is `404 QA decision · not found` | present (contract) |
| `Status · Not released · micro queued` | yes | before a decision the run status is `qa_hold` and `qaDecision` is null; release snapshots pending culture checks with `microPending: true` and `microDueAt`; held/rejected decisions return `held`/`rejected` | present (status + decision fields; UI chip deferred) |
| `Production` card: machine/shift/operator/rejected/film/issue | yes | run carries machine, shift, operator, `bagsProduced`, `bagsRejected`, `goodBags`, `filmGramsPerBag`, `filmNormGramsPerBag`, `materialIssues`, `costLines`; `Rejected · seal leak` maps to snapshotted reject label + bags (`Running reject` lines); film lot/issue come from the run's cost line / issue snapshot | present (film lot and issue are material-issue fields; no second stock ledger) |
| `Valuation`: good bags, batch cost each, batch value, expiry, shelf life | yes | release requires a cost basis (`QA release · cost required`); response returns `goodBags`, `totalCostMinor`, `costPerGoodBagMinor`; release stamps `expiryDate = release date + shelf life`; `shelfLifeDays` comes from the snapshotted product shelf life | present (batch value is derived `goodBags × costPerGoodBagMinor`; no batch table in W2-03) |
| `FEFO · before B-0412-B` | yes | next-earliest expiry ordering comes from `production/batches` (W2-04) and the load-out FEFO allocation (W3-01) | present (contract) |
| Release gates table, ten rows, foot counts | yes | QC spec stores ordered tests with code, name, method, limit, block (`gate`/`micro`) and incubation; release requires every gate test present, outcome `pass`, non-empty reading; checks are snapshotted with spec words; `10 gates` foot from spec | present |
| `Result` and `Verdict` per gate | yes | request `checks[]` carries `code`, `block`, `outcome`, `result`; response returns the recorded reading and verdict; a gate missing, failed or unread passes `QA decision · gate missing` / `gate failed` / `check result required` | present |
| Queued culture rows, `pending · due {time}`, `3 queued` | yes | spec `micro` tests require positive `incubationHours`; release queues every culture test with `outcome: pending` and `dueAt = sampleTakenAt + incubationHours`; response includes `microPending`, `microDueAt`; missing/failed culture `QA decision · micro missing` / `micro failed` | present (recording readings/recall is W2-04) |
| `fails → recall` | yes | W2-03 never writes a false pass; `POST /production/batches/:batchCode/recalls` (W2-04) raises the recall when a released culture fails | present (contract) |
| Five hold reason chips and `Hold and quarantine 489 bags` | yes | `GET /production/qa-reasons` returns the five codes/labels in frame order (`Seal leak`, `Underfill`, `Turbidity`, `Coliform`, `Weight below spec`); `POST …/hold` requires a known `reasonCode` and snapshots its label; `seal_leak`/`underfill` read the shop's W2-02 reject labels | present (contract) |
| `Release 489 bags` | yes | `POST /production/runs/:runNo/release` requires `Production.Releases.Manage` + CSRF; only `qa_hold`/`held` may release; every gate must pass with a reading; expiry is stamped; returns `201 QaDecisionResponse` with `result: released`/`status: released` | present (contract); UI deferred |
| `Hold · choose a reason` / `Back to the queue` | yes | hold appends a decision with `result: held`, `status: held`, reason snapshot and existing expiry; hold is allowed from `qa_hold` or `released`; back is navigation only | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | QA-only writes use `Production.Releases.Manage`; reads use `Production.Batches.Read`; production/owner/supervisor are refused `403 Access · not permitted`; anonymous `401 Session · signed out`; malformed body `400 QA release · unreadable`; `QA release ·`/`QA decision ·` state words; operator self-release refused `422 QA release · self released` | present |
| Spec words and release snapshot | yes | release stores the spec code/name and every check's name, method and limit on the decision; a later spec correction changes future sheets only | present |

- **Missing (recorded, owning slice):** `FEFO · before B-0412-B` (W2-04/W3-01);
  culture reading/`fails → recall` (W2-04); stock transfer of released bags
  (W2-06/W2-07); interactive screen (UI slice).
- **Invented:** none. No batch table or second ledger is introduced in W2-03;
  the release checklist is an append-only QA decision over the existing run,
  its issues and cost lines. `qaDecision` is null until QA signs; a refused
  release writes no decision, no status change and no expiry change.

## Rework this forced

- `QcSpecStore` owns one spec per product with ordered gate/culture tests: at
  least one gate, unique test codes, required name/method/limit, positive
  incubation on culture tests and none on gates. A correction replaces the
  whole test set with a required note.
- `ProductionStore.ReleaseRun` resolves the run's product spec on the run's
  business terms, snapshots the spec words and checks, requires every gate to
  pass with a non-empty reading, queues every culture test with its due time,
  refuses an uncosted or zero-good run, refuses self-release by the operator,
  stamps `expiryDate = release date + shelf life`, updates the run status, and
  appends a transition and an immutable decision.
- `ProductionStore.HoldRun`/`RejectRun` append decisions with required QA
  reason codes and snapshotted labels, quarantine (`held`) or reject the run,
  append transitions, and never rewrite an earlier decision.
- W2-03 added 18 design verification identities (413 total), covering the QC
  spec columns/rows/footer/actions, release gate columns/counts, exact hold
  reasons, held verdict split and release actions; `37.png` and tenant health
  were re-exported at scale 2 and inspected 2026-12-17.

## Observed

- `python3 designs/build.py` → `413 identities hold`.
- `python3 scripts/design-gate.py design` → 118 frames audited, 0 failed;
  measure in sync; no painted overlaps.
- `dotnet test Chiga.slnx --no-restore` → 73 passed.
- `node scripts/smoke-qa.mjs` → `QA SMOKE PASS`; release gates, culture due
  times, expiry stamp, snapshot preservation, hold/release/reject and QA-only
  permission gates exercised; health `11 applied · 0 pending · 43 tables ·
  SQLite 428 KB` on the fresh QA shop.
- `python3 scripts/copy-audit.py` → 376 state words · 48 refusal literals · 0
  findings.
- **W2-04 continuation:** batch snapshots now exist; `GET /production/batches`
  lists batches by expiry then code (FEFO) and `GET /production/batches/:batchCode`
  opens the released batch trace. Culture readings/recall close remain W2-04/
  W2-05; the release screen's `FEFO · before B-0412-B` chip is UI deferred.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
