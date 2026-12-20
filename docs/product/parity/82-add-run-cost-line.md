# 82 Add a run cost line — parity with `82 Add a run cost line` (frame 13390)

**Frames:** `82 Add a run cost line` (frame 13390; `designs/renders/82.png`)

**Project:** Chiga · **Slice:** W2-02 · **Scope:** design-slice plus the
effective rate-card, typed run cost line and cost-from-issues contract. Rate
cards have no dedicated Chiga design frame in W2-02, so their configuration is
recorded as a contract-only surface below; no screen controls are invented
here. QA release remains W2-03 and live lot custody remains W2-06/W2-07.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 13390 — score 100, 0 findings; PNG `designs/renders/82.png` (2432 × 1368,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/configuration/rate-cards`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines` and
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines/from-issues` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/RateCardStore.cs`
and `src/Chiga.Core/ProductionStore.cs`; smoke `node scripts/smoke-costing.mjs`;
unit tests `ProductionCostingTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Add a run cost line` · `Supervisor · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `DRAFT` · `On submit · Electricity 150 kWh × 1.40 = 210.00` |
| Line card | `Line`; `Run` `R-0411 · batch B-0412-A`; `Cost kind` `Electricity`; `Rate card` `ECG-KWH · 1.40/kWh`; `Quantity` `150 kWh`; `Unit` `kWh`; `Rate` `1.40`; `Currency` `GHS` |
| Cost card | `Cost · GH¢`; `Run cost before` `2,738.40`; `This line` `210.00`; `Run cost after` `2,948.40`; `Good bags` `489`; `Rate card from` `1 Dec 2026` |
| Actions | `Add the cost line` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, draft chip and banner arithmetic | yes | `POST /production/runs/:runNo/cost-lines` prices `quantity × rateMinor` half-up once; 150 kWh × 140 = `21,000` minor (`210.00`); before `273,840` + line `21,000` = after `294,840` | present |
| `Run` select and live run state | yes | `GET /production/runs` lists open runs; cost append requires an existing run before `qa_hold` (`404 Run · not found`, `422 Run · submitted`) | present (contract) |
| `Cost kind` typed vocabulary | yes | canonical kinds: stocked `film`, `salt`, `chlorine`, `cartridge` (must come from issues); rate-card `electricity`, `diesel`, `labour`, `raw_water`, `transport`, `spares`; allocation `periodic_fee`, `other` | present |
| `Rate card`, `Unit`, `Rate`, `Currency` | yes | the request names `rateCardCode`; the server resolves the card in force on the run's business date, snapshots `rateCardCode` and `rateCardFrom`, and refuses missing/out-of-force cards, unit mismatches, rate mismatches and currency mismatches | present (server-authoritative; card read/rate/unit/currency are returned on the cost line) |
| `Quantity` | yes | positive decimal quantity required (`Run cost · quantity required` / `invalid`); stored as text decimal and used once in the amount | present |
| Cost card `Run cost before`, `This line`, `Run cost after`, `Good bags`, `Rate card from` | yes | `ProductionRunResponse.totalCostMinor` recomputes on read from explicit cost lines plus unpriced issue values; `RunCostLineResponse.amountMinor`, `rateCardFrom`, `currency` and run `goodBags` carry the same five figures | present |
| `Add the cost line` | yes | `POST /production/runs/:runNo/cost-lines`, `Production.Runs.Write` + CSRF, returns `201 RunCostLineResponse`; append-only, no edit/delete | present (contract); UI deferred |
| `Cancel` | yes | cancels the draft; no server write | present (design) |
| Shared states | no separate frame | `Run cost · unreadable` (`400`); `Run cost · kind required/invalid`, `quantity required/invalid`, `issue required`, `rate card required/not in force/invalid`, `unit required/too long/mismatch`, `rate required/invalid/mismatch`, `currency invalid/mismatch`, `amount invalid` (`422`); `Run · not found` (`404`); `Run · submitted` (`422`); anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted` | present |
| Effective rate-card configuration | no dedicated frame in W2-02 | `GET /configuration/rate-cards?as_of=` (`Configuration.RateCards.Read`) and `POST /configuration/rate-cards` (`Configuration.RateCards.Write` + CSRF); windows per code are inclusive and overlap is refused `422 Rate card · overlaps`; `Rate card ·` field refusals (`400/422`) | present (contract-only); no invented screen controls |

- **Missing (recorded, owning slice):** the interactive cost-line screen is
  deferred to the UI slice; W2-03 owns QA release; W2-06/W2-07 own lot custody
  and stock position. No dedicated design frame exists for rate-card
  configuration in W2-02, so it is API-contract-only.
- **Invented:** none. `rateCardFrom` is the effective-from snapshot of the card
  chosen on the run's business date; `source` (`issue`, `rate_card`,
  `allocation`) explains where a cost line's price came from. Stocked kinds
  cannot be typed with an arbitrary rate — they must be priced from a material
  issue so materials are never counted twice.
- **Divergence kept:** the frame's rate-card selector reads effective cards;
  Chiga's W0-03 default grant bundle leaves `Configuration.RateCards.Read/Write`
  with the owner, so a supervisor can append cost lines (the server resolves
  the card) while rate-card configuration stays an owner capability unless a
  shop grants it. `cost-from-issues` is the explicit bridge that turns issue
  lines into cost lines without changing the W2-01 material basis.

## Rework this forced

- `RateCardStore` stores `(code, effective_from)` windows with `effective_to`
  nullable and refuses inclusive overlaps per code; `GET …?as_of=` returns one
  in-force card per code; missing windows are never compiled into the service.
- `ProductionStore.AddCostLine` prices rate-card kinds from the card in force on
  the run business date and allocation kinds from the supplied unit rate; it
  refuses stocked kinds (`422 Run cost · issue required`).
- `ProductionStore.CostFromIssues` maps consumed issue lines for `film`, `salt`,
  `chlorine` and `cartridge` into cost lines keyed by issue document and line
  sequence; repeating it is idempotent and total cost is explicit cost lines
  plus issue values not yet represented by a cost line, so W2-01 totals never
  double count.
- W2-02 added 11 design verification identities (395 total), including the
  frame's seven line controls, two actions, five cost-card fields, the exact
  `150 × 140 = 21,000` and `273,840 / 21,000 / 294,840` arithmetic, and the
  frame placements; frame geometry and text did not change, and `82.png`,
  `06.png` and `22.png` were re-exported at scale 2 and inspected 2026-12-17.

## Observed

- `python3 designs/build.py` → `395 identities hold`.
- `python3 scripts/design-gate.py design` → 118 frames audited, 0 failed;
  measure in sync; no painted overlaps.
- `dotnet test Chiga.slnx --no-restore` → 68 passed.
- `node scripts/smoke-costing.mjs` → `COSTING SMOKE PASS`; R-0411 typed and
  issue lines total `273,840` with CPGB `560`; R-0412 totals `283,620` with CPGB
  `580`; repeat from-issues stays at two cost lines; closed-run append is
  refused `422 Run · submitted`.
- `python3 scripts/copy-audit.py` → 322 state words · 45 refusal literals · 0
  findings.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
