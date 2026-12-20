# 03 Trip settlement — parity with `03 Trip settlement` (frame 4536)

**Frames:** `03 Trip settlement` (frame 4536; `designs/renders/03.png`)

**Project:** Chiga · **Slice:** W3-03, completed by W3-04 resolution · **Scope:** design-slice plus the live
settlement post and locked document. Variance approval and resolution are live
from W3-04; the interactive controls are the UI slice, and the legacy W0-05
fixture route stays as its acceptance contract.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4536 — score 100, 0 findings; PNG `designs/renders/03.png` (2896 × 1904,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`.
**Worker evidence:** live `GET /api/v1/tenants/:tenant/settlement/trips/:tripNo`
and `POST /api/v1/tenants/:tenant/settlement/trips/:tripNo/post` backed by
`src/Chiga.Core/SettlementStore.cs`; resolution route
`POST /api/v1/tenants/:tenant/approvals/variance/:tripNo/resolve` backed by
`src/Chiga.Core/ApprovalStore.cs`; legacy fixture
`GET /api/v1/tenants/:tenant/settlement/trips?date=2026-12-01` backed by
`src/Chiga.Core/FixtureStore.cs`; smokes `node scripts/smoke-settlement.mjs`
and `node scripts/smoke-approvals.mjs`; tests `SettlementTests` and
`ApprovalTests`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Settlement · T-1201-B` · `Kofi Ansah · GT-8832-22 Kia truck · Afienya/Oyibi · 1 Dec 2026` · `Settled 18:05 · variance approved 18:12` |
| Summary | `Loaded` `220` (`B-0412-A 189 · B-0412-B 31`); `Sold` `205` (`205 of 220 loaded`); `Returned` `15` (`0 damaged · 15 to the depot`); `Accounted` `GH₵2,555.00` (`cash + MoMo + credit + unsold`); `Variance` `−GH₵85.00` (`Cash short · approved`) |
| Stop table | columns `Customer`, `Plan`, `Outcome`, `Delivered`, `Cash`, `MoMo`, `Credit`, `Returned`, `Batch`; 9 rows from Sebrepor Cold Store through Santeo Kiosk; foot `Total` `220` `8 of 9` `205` `1,900.00` `475.00` `0.00` `15` |
| Settlement panel | `Value loaded out · GH₵` — `Price · per bag` `12.00`, `Value loaded out` `2,640.00`; `Accounted · GH₵` — `Cash collected` `1,900.00`, `MoMo · MTN` `475.00`, `Credit invoiced` `0.00`, `Unsold returned` `180.00`, `Discounts` `0.00`, `Price overrides` `0.00`, `Accounted` `2,555.00`, `Tax · SACHET-EXEMPT` `0.00`; `VARIANCE` `−GH₵85.00` `Cash short · Kofi Ansah · approved by Auntie Akos`; `2,640.00 = 2,555.00 − (−85.00)`; `Credit sale · none` |
| Actions | `View batch allocations`, `Settlement posted 18:05`, `Variance approved 18:12 · owner`; note `Variance approval · finance · case by case` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Trip identity and settlement state | yes | live `tripNo` T-1201-B, `riderCode`/`riderName` Kofi Ansah, `vehiclePlate` GT-8832-22, `vehicleType` Kia truck, snapshot `routeName` `ASH-02 Afienya`, `loadedBags` 220; `status` is `variance pending` until a variance decision then `variance approved`; `settledBy`/`settledAt` are stored on the locked document, and daily dispatch projects `variance pending` or `variance approved` | present (contract) |
| Summary quantities | yes | `loadedBags` 220, `soldBags` 205, `returnedBags` 15, `partialReturnedBags` 5, `skippedReturnedBags` 10, `damagedBags` 0, `creditBags` 0 | present (contract) |
| Money identity | yes | `valueLoadedMinor` 264000, `cashMinor` 190000, `momoMinor` 47500, `creditMinor` 0, `unsoldMinor` 18000, `accountedMinor` 255500, signed `varianceMinor` −8500; checks `Check · 220 loaded = 205 sold + 15 returned` and `Check · 2,555.00 accounted − (−85.00) = 2,640.00 loaded` hold | present (contract) |
| Variance reason and approval | yes | `varianceReason` `cash_short`, `varianceLabel` `Cash short`, `varianceNote` stored; before a decision `varianceState` is `pending_approval` with null approval fields; after owner `Settlement.Variance.Approve` resolution `varianceState` is `approved` with `approvedBy`/`approvedAt`/`varianceDecisionNo`, `resolution` and `resolutionReason`; the signed variance and accounted amount stay unchanged (no silent netting) | present (contract) |
| Per-stop table rows | yes | `stops[]` carries all 9 rows with customer, planned, outcome, delivered, cash, MoMo, credit, returned, batch snapshot; stop 8 is `partial` 35/5 with `B-0412-A` 19 + `B-0412-B` 16/5 and stop 9 `skipped` 10 on `B-0412-B` | present (contract) |
| Batch allocation split labels | yes | `stops[].batches[]` carries per-batch delivered/returned bags; the frame's `A 19 · B 16` is the UI's abbreviation of that snapshot | present (contract; label formatting in UI) |
| Loaded batch basis | yes | `loadBatches[]` carries `B-0412-A` 189 and `B-0412-B` 31 from the load-out reservation snapshot | present (contract) |
| Panel lines and tax | yes | `unitPriceMinor` 1200, `discountsMinor` 0, `priceOverridesMinor` 0, `taxMinor` 0; `taxCode` comes from the product's configured `tax_rate_code` (empty when unconfigured, matching the onboarding default); frame's `SACHET-EXEMPT` is the fixture tax label | present (contract; tax posting remains W4-04) |
| `Settlement posted 18:05` | yes | `POST .../settlement/trips/:tripNo/post` writes an append-only locked document; repeat is `409 Settlement · already posted`; triggers reject update/delete | present (contract); interactive button UI deferred |
| `Variance approved 18:12 · owner` | yes | `POST .../approvals/variance/:tripNo/resolve` writes append-only decision (`charged` / `written_off` / `resolved`) with actor, required reason and optional note; requires non-zero variance, refuses self-approval against `settled_by`, returns `variance approved` status with unchanged variance/accounted checks | present (contract); interactive action UI deferred |
| `View batch allocations` | yes | the stop's `batches[]` snapshot and the existing `/production/batches/:batchCode` trace are readable | present (contract); UI navigation deferred |
| Legacy fixture acceptance | yes | `GET /settlement/trips?date=` still serves the W0-05 fixture response and `run-acceptance.mjs` still proves all 35 checks | present |

- **Missing (recorded, owning slice):** interactive settlement controls and
  links (UI slice).
- **Invented:** none. The posted settlement is computed from the load-out
  snapshot, the stop outcomes and the append-only batch allocation ledger; it
  creates no second stock or money ledger.

## Rework this forced

- `SettlementStore.Post` validates every load-out stop exactly once, requires
  outcome/bag coherence (`served` full, `partial` delivered + returned = plan,
  `skipped` all returned), matches requested credit to the load-out credit
  snapshot, agrees delivered/returned by batch against
  `production_batch_allocations`, and computes signed variance as cash + MoMo +
  credit − delivered value so a short is negative and an over is positive.
- Non-zero variance requires a known reason code and note before any row is
  written; zero variance refuses a stray reason. The header, stops and batch
  snapshot are written once and guarded by append-only triggers, and the
  response emits the three money identity checks.
- `node scripts/smoke-settlement.mjs` posts both paths (`T-1201-A` zero variance,
  `T-1201-B` −85.00 cash short), proves the locked document, both money
  identities and the daily dispatch projection of cash, MoMo, credit and signed
  variance.
- `node scripts/smoke-approvals.mjs` resolves a non-zero variance as `charged`
  without netting, proving the append-only decision, unchanged signed variance
  and accounted amount, `variance approved` settlement/daily status and
  decision-document checks.
