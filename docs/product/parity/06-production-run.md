# 06 Production run — parity with `06 Production run` (frame 4074)

**Frames:** `06 Production run` (frame 4074; `designs/renders/06.png`)

**Project:** Chiga · **Slice:** W2-01, extended in W2-02 and W2-03 · **Scope:**
design-slice plus the production-run, material-issue, film-norm,
cost-per-good-bag, typed cost-line, effective rate-card, reject-reason and QA
release/hold contract. Culture reading and recall remain W2-04.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4074 — score 100, 0 findings; PNG `designs/renders/06.png` (2896 × 1896,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/production/runs`,
`GET /api/v1/tenants/:tenant/production/runs/:runNo`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/issues`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines/from-issues`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/{treated,filled,sealed,packed,submit}`,
`GET /api/v1/tenants/:tenant/production/film-norm`,
`GET`/`PUT /api/v1/tenants/:tenant/production/reject-reasons[/:code]` and
`GET`/`POST /api/v1/tenants/:tenant/configuration/rate-cards` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`
and `RateCardStore.cs`; smokes `node scripts/smoke-production.mjs` and
`node scripts/smoke-costing.mjs`; unit tests `ProductionRunTests` and
`ProductionCostingTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Run R-0412 · batch B-0412-B` · `Machine · shift B · operator Yaw Mensah` · chip `Released 16:00 · Auntie Akos` |
| Inputs card | `Issued to this run · GH¢`; columns `Material`, `Lot`, `Issued`, `Used`, `Value`; rows `Film FL-2026-119 31.0 kg 31.0 kg 2,232.00`, `Salt SALT-2026-11 30.0 kg 30.0 kg 15.00`; foot `Consumed 2,247.00` |
| Inputs notes | `Returned 0.0 kg · work in progress 0.0 kg`; `Lab crew 5 person-days`; `Water · borehole flow unmetered · 7,335 L out` |
| Cost lines card | `Cost lines · GH¢`: `Materials · from the issues 2,247.00`, `Electricity 150 kWh 1.40 210.00`, `Generator diesel 10 L 3.28 32.80`, `Labour 5 days 40.00 200.00`, `Borehole pumping 250 kWh 0.12 30.00`, `Transport 60.00`, `Spares 20.00`, `Periodic fees 36.40`; `Total run cost 2,836.20` |
| Output card | `Bags produced 505`, `Rejected · underfill 16`, `Good bags 489`, `Film g/bag 61.39`, `norm 60.0 · flagged`, `2.3% above norm · tolerance 2%` |
| Cost per good bag card | `Cost per good bag GH¢5.80`, `2,836.20 ÷ 489 good bags`, `R-0411 · B-0412-A · GH¢5.60 per bag` |
| QA gate card | `Sample reference LAB-2026-1201-04`, `Result pass`, `Released at 16:00`, `Best before 1 Mar 2027 · 90 days`, `QA released this batch` |
| Actions | `Issue material`, `Advance the run`, `Record a run` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head run, batch, machine, shift, operator | yes | `ProductionRunResponse` returns `runNo`, `batchCode`, `machine`, `shift`, `operator`; machine/shift/operator are snapshotted at create | present |
| `Issued to this run` columns and rows | yes | `MaterialIssueResponse` returns ordered `lines` with `material`, `lot`, `issuedQuantity`, `consumedQuantity`, `returnedQuantity`, `wipQuantity`, `unitCostMinor`, `valueMinor`; `GET` run nests the issues | present |
| `Consumed` and `Returned` / WIP notes | yes | issue totals sum lines; `wipQuantity = issued − consumed − returned` and `issued = consumed + returned + wip` is enforced (`Material issue · issue identity invalid`) | present |
| Material issue values | yes | `valueMinor = round(consumedQuantity × unitCostMinor)`; `224,700` minor for the frame's film and salt lines (`2,247.00`) | present (with lot cost supplied on the line; stock lot ledger W2-06) |
| Cost lines including `Materials · from the issues` | yes | `ProductionRunResponse.costLines` returns issue-sourced (`source: issue`), rate-card (`source: rate_card`) and allocation (`source: allocation`) lines; `POST …/cost-lines/from-issues` maps consumed issue lines idempotently; frame's nine lines total `283,620` minor (`2,836.20`) for R-0412 with fixture rate cards | present |
| `Total run cost` / `Cost per good bag` | yes | `TotalCostMinor` recomputes on read from explicit cost lines plus issue values not yet represented by a cost line; `CostPerGoodBagMinor` is `TotalCostMinor / GoodBags`, `null` when no good bags or no cost basis; denominator `goodBags` travels beside it; fixture R-0412 = `2,836.20 ÷ 489 = GH¢5.80` (`580`) and R-0411 = `560` | present |
| `Bags produced` / `Rejected` / `Good bags` | yes | `bagsProduced`, `bagsRejected`, derived `goodBags = produced − rejected`; a run with rejected bags requires reason-coded lines summing to `bagsRejected`; each reject snapshots its label (`underfill` → `Underfill`) and is returned in `rejects` | present |
| `Film g/bag` | yes | `filmConsumedKg` sums the film issue `consumedQuantity`; `filmGramsPerBag = filmConsumedKg × 1000 / bagsProduced` rounded to 3 places (61.386 → displayed 61.39) | present |
| `norm 60.0` / `tolerance 2%` / flagged | yes | reads `production.film.grams_per_bag` and `production.film.tolerance.percent` as of the run business date (`GET …/film-norm`); deviation is `(g/bag − norm) × 100 / norm`; flagged when absolute deviation exceeds tolerance; no norm means no flag | present (shop settings; no compiled norm) |
| QA gate card, released chip, `Best before` | yes | release decision returns `qcSpecCode`/`qcSpecName`, `sampleRef`, `sampleTakenAt`, check reading/verdict snapshot, `decidedAt`/`decidedBy`, `expiryDate` stamped `release date + shelf life` and `status: released`; `ProductionRunResponse.qaDecision` carries the decision and run status `released`; QA-only `Production.Releases.Manage` | present (contract); culture readings W2-04 |
| `Issue material` action | yes | opens `80 Issue material to a run`; `POST /production/runs/:runNo/issues` records the issue document; `Production.Runs.Write` + CSRF | present (contract); UI deferred |
| `Advance the run` action | yes | opens `81 Advance a production run`; each frame stage has a permission-gated transition route; `submit` uses `Production.Runs.Submit` | present (contract); UI deferred |
| `Record a run` action | yes | opens `79 Record a production run`; `POST /production/runs` records the planned run with reason-coded rejects | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | reads need `Production.Runs.Read`, recording/issuing/cost append need `Production.Runs.Write`, submit needs `Production.Runs.Submit`, mutations need `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; `Run ·`, `Material issue ·`, `Run cost ·`, `Reject reason ·` and `Rate card ·` state words | present |

- **Missing (recorded, owning slice):** the live stock custody `on hand`/`after`
  and lot balance (W2-06/W2-07); culture reading and recall (W2-04). The
  interactive screen is deferred to the UI slice.
- **Invented:** none. `waterDrawnLitres` and `waterSource` are record facts on
  the frame; `unitCostMinor` on a material issue line is the lot-cost fact the
  frame's `Value` column needs until W2-06's lot ledger supplies it; no second
  cost or stock ledger was created. Stocked cost kinds come only from issues;
  typed rate-card lines snapshot the card's effective date and rate; the
  release decision snapshots the checklist it judged.

## Rework this forced

- `ProductionStore` validates the run header, product existence and shelf
  life, expiry, bags arithmetic and water reading before the first write.
- Material issue lines enforce `issued > 0`, non-negative consumed/returned
  and `consumed + returned ≤ issued`; WIP is derived, and value rounds each
  consumed quantity × lot cost half-up once.
- Film grams per bag uses produced bags as denominator and film consumed from
  issue lines; the norm and tolerance are read as effective-dated settings, so
  no norm is compiled into the service and a run before its norm is not
  flagged.
- W2-01 added 22 design verification identities (384 total), covering the six
  run stages, both runs' good bags and CPGB denominators, both film g/bag
  measurements, deviations `2.7%` and `2.3%`, issue totals and eight cost kinds,
  record/issue/advance controls and actions and the five frame placements;
  frame geometry and text did not change, and the five W2-01 renders were
  re-exported at scale 2 and inspected 2026-12-17.
- W2-02 added 11 design verification identities (395 total) for frames `82`
  and `83`, including the frame cost-card arithmetic and the cost-line and
  reject-reason controls; `ProductionStore` now returns typed cost lines,
  recomputes total cost and CPGB on read, requires reason-coded rejects, and
  the costing smoke proves R-0411 `273,840` / CPGB `560`, R-0412 `283,620` /
  CPGB `580` and the `422 Run · submitted` lock.
- W2-03 adds the QA release/hold/reject decision over the run: `GET`/`POST
  /production/runs/:runNo/release`, `/hold` and `/reject`, with
  `Production.Releases.Manage` + CSRF, checklist snapshot and expiry stamp;
  `06.png` was re-exported at scale 2 and inspected 2026-12-17.
- W2-04 creates the batch snapshot at release (`production_batches`) and exposes
  the released batch as `B-0412-A` in the FEFO batch list and trace; culture
  reading and recall close remain W2-04/W2-05, while recall raise and notices
  are now available on the batch (`07`/`53` parity).
