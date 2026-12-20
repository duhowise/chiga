# 27 Settlement · T-1201-A — parity with `27 Settlement · T-1201-A` (frame 4772)

**Frames:** `27 Settlement · T-1201-A` (frame 4772; `designs/renders/27.png`)

**Project:** Chiga · **Slice:** W3-03 · **Scope:** design-slice plus the live
zero-variance settlement document. The screen controls are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
the `27 Settlement · T-1201-A` frame (page `02 Supervisor`); PNG
`designs/renders/27.png` (2896 × 2016, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/settlement/trips/T-1201-A`
and `POST /api/v1/tenants/:tenant/settlement/trips/T-1201-A/post` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/SettlementStore.cs`;
smoke `node scripts/smoke-settlement.mjs`; tests `SettlementTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Settlement · T-1201-A` · `Musah Ibrahim · GT-4521-24 Kia truck · ASH-01 Ashaiman · 1 Dec 2026` · `Settled 17:20 · variance GH¢0.00` |
| Summary | `Loaded` `300` (`all from B-0412-A`); `Sold` `270` (`270 of 300 loaded`); `Returned` `30` (`2 short of plan · 28 on a skipped stop`); `Accounted` `GH¢3,600.00` (`cash + MoMo + credit + unsold`); `Variance` `GH¢0.00` (`none · nothing to approve`) |
| Stop table | columns `Customer`, `Plan`, `Outcome`, `Delivered`, `Cash`, `MoMo`, `Credit`, `Returned`, `Batch`; 12 rows from Maame Serwaa Provisions through Community 22 Kiosk; foot `Total` `300` `11 of 12` `270` `1,980.00` `1,020.00` `240.00` `30` |
| Settlement panel | `Value loaded out · GH₵` — `Price · per bag` `12.00`, `Value loaded out` `3,600.00`; `Accounted · GH₵` — `Cash collected` `1,980.00`, `MoMo · MTN` `1,020.00`, `Credit invoiced` `240.00`, `Unsold returned` `360.00`, `Discounts` `0.00`, `Price overrides` `0.00`, `Accounted` `3,600.00`, `Tax · SACHET-EXEMPT` `0.00`; `VARIANCE` `GH¢0.00` `Reason code · none · Musah Ibrahim`; `3,600.00 = 3,600.00 − 0.00`; `Credit sale · 20 bags on account` |
| Actions | `View batch allocations`, `Settlement posted 17:20`, `Variance 0.00 · no approval` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Trip identity and snapshot | yes | `tripNo` T-1201-A, `riderCode` R-001 / `riderName` Musah Ibrahim, `vehiclePlate` GT-4521-24, `vehicleType` Kia truck, snapshot `routeName` `ASH-01 Ashaiman`, `status` `settled`, `posted` true, `settledBy` Yaw Mensah, `settledAt` clock | present (contract) |
| Summary quantities | yes | `loadedBags` 300, `soldBags` 270, `returnedBags` 30, `partialReturnedBags` 2, `skippedReturnedBags` 28, `damagedBags` 0, `creditBags` 20 | present (contract) |
| Summary basis and returned split | yes | `loadBatches[]` has one `B-0412-A` row of 300; `partialReturnedBags` 2 (Golden Spoon partial) and `skippedReturnedBags` 28 (Community 22 Kiosk skipped) explain `2 short of plan · 28 on a skipped stop` | present (contract; basis phrase assembled by UI) |
| Money identity | yes | `valueLoadedMinor` 360000, `cashMinor` 198000, `momoMinor` 102000, `creditMinor` 24000, `unsoldMinor` 36000, `accountedMinor` 360000, `varianceMinor` 0; `Check · 300 loaded = 270 sold + 30 returned`, `Check · 1,980.00 + 1,020.00 + 240.00 + 360.00 = 3,600.00 accounted` and `Check · 3,600.00 accounted − 0.00 = 3,600.00 loaded` hold | present (contract) |
| Per-stop rows | yes | `stops[]` carries all 12 rows: Maame 25 served with cash 12000 + MoMo 3600 + credit 14400, Golden 28 served with 2 returned, Community 22 Kiosk skipped 28, all with batch snapshot `B-0412-A` or `—` | present (contract) |
| Variance card | yes | zero variance returns `varianceState: none`, `varianceMinor: 0`, no reason/label and no approval required; panel renders `GH¢0.00` and `Reason code · none · Musah Ibrahim` | present (contract) |
| Credit sale note | yes | `creditBags` 20 and `creditMinor` 24000 across Maame 12 + Golden 8; `Credit sale · 20 bags on account` is assembled from those fields | present (contract) |
| Panel lines and tax | yes | `unitPriceMinor` 1200; `discountsMinor` 0; `priceOverridesMinor` 0; `taxMinor` 0; `taxCode` from the product's configured tax code (empty when unconfigured); frame's `SACHET-EXEMPT` is the fixture tax label | present (contract; tax posting remains W4-04) |
| `Settlement posted 17:20` | yes | `POST .../settlement/trips/T-1201-A/post` writes an append-only locked document; repeat is `409 Settlement · already posted` | present (contract); button UI deferred |
| `Variance 0.00 · no approval` | yes | zero variance sets `varianceState: none` and the posted document needs no owner decision; the action is disabled UI copy | present (contract); interactive button deferred |
| `View batch allocations` | yes | the stop `batches[]` snapshot and `/production/batches/:batchCode` trace are readable | present (contract); UI navigation deferred |

- **Missing:** none at W3-03 contract scope; interactive controls are the UI
  slice.
- **Invented:** none. The document is computed from the load-out snapshot,
  stop outcomes and append-only batch allocations; no second ledger is created.

## Rework this forced

- `SettlementStore.Post` captures the load-out route/rider/vehicle and per-stop
  planned/price/credit snapshot, validates all 12 outcomes and the batch
  allocation equality, and writes the locked document only after every check
  passes.
- `SettlementStore` projects the zero-variance path as `settled` with all three
  money checks holding; `node scripts/smoke-settlement.mjs` proves `300 loaded =
  270 sold + 30 returned`, `3,600.00 = 1,980.00 + 1,020.00 + 240.00 + 360.00`
  and `3,600.00 = 3,600.00 − 0.00` on T-1201-A.
