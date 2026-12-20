# 05 Daily dispatch — parity with `05 Daily dispatch` (frame 4800)

**Frames:** `05 Daily dispatch` (frame 4800; `designs/renders/05.png`)

**Project:** Chiga · **Slice:** W3-02 · **Scope:** design-slice plus the live
daily dispatch read contract. The legacy W0-05 fixture contract remains the
acceptance surface for `scripts/assert-day.py`; settlement money columns and
trip actions are later slices.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4800 — score 100, 0 findings; PNG `designs/renders/05.png` (2896 × 1208,
scale 2) re-exported and inspected 2026-12-20.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`.
**Worker evidence:** live `GET /api/v1/tenants/:tenant/dispatch/daily?date=`
backed by `src/Chiga.Core/DispatchOpsStore.cs`; legacy acceptance
`GET /api/v1/tenants/:tenant/dispatch/summary?date=2026-12-01` backed by
`src/Chiga.Core/FixtureStore.cs`; `node scripts/run-acceptance.mjs`;
`node scripts/smoke-dispatch-day.mjs`; test
`DispatchOpsTests.Daily_Dispatch_And_Delivery_List_Tie_Out_19_Of_21_Stops`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Dispatch · 1 December 2026` · `1 December 2026 · 2 trips` · `As of 18:40 · 2 of 2 trips settled` |
| Totals | `Trips` `2` (`2 vehicles`); `Stops served` `19 of 21` (`2 skipped`); `Bags delivered` `475` (`of 520 loaded`); `Returned` `45` (`unsold, 0 damaged`); `Collected` `GH₵5,375.00` (`cash + confirmed MoMo`); `Variance` `−GH₵85.00` (`Cash short · 1 trip`) |
| Table | columns `Vehicle`, `Rider`, `Route`, `Stops`, `Bags`, `Cash`, `MoMo`, `Credit`, `Variance`, `Status`; rows: `GT-4521-24` `Musah Ibrahim` `ASH-01 Ashaiman` `11 of 12` `270 of 300` `1,980.00` `1,020.00` `240.00` `0.00` `settled`; `GT-8832-22` `Kofi Ansah` `ASH-02 Afienya` `8 of 9` `205 of 220` `1,900.00` `475.00` `0.00` `−85.00` `variance approved`; foot `Total` `2 routes` `19 of 21` `475 of 520` `3,880.00` `1,495.00` `240.00` `−85.00` |
| Note | `Skipped stops · 2 · not deliveries` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Totals — trips, stops, bags | yes | live `trips` 2, `vehiclesActive` 2, `stopsPlanned` 21, `stopsServed` 19, `stopsSkipped` 2, `bagsLoaded` 520, `bagsDelivered` 475, `bagsReturned` 45 from confirmed `loaded` load-outs and append-only batch allocations | present (contract) |
| Totals — loaded value, credit and settlement columns | yes | `valueLoadedMinor` 624000 and `creditMinor` 24000 sum the load-out snapshots; `cashMinor`, `momoMinor`, `varianceMinor` and per-trip settlement status remain `0` / `loaded` until W3-03 settlement | present for dispatch counts; settlement columns deferred to W3-03 |
| Per-trip rows | yes | live `rows[]` carries `tripNo`, `rider`, `vehicle`, snapshot `routeName`/`routeVersion`, `status`, `stopsPlanned`/`served`/`skipped`, `loaded`/`delivered`/`returned`, `valueLoadedMinor`, `creditMinor` and zero settlement columns; `T-1201-A` is 11 of 12, 270 of 300, credit 240.00; `T-1201-B` is 8 of 9, 205 of 220 | present (contract) |
| Tie-out checks | yes | live `checks[]`: `Check · 19 served + 2 skipped = 21 stops`, `Check · 475 delivered + 45 returned = 520 loaded`, `Check · 2 trips · 520 bags loaded`; all hold | present (contract) |
| Skipped-stop note | yes | derived from `stopsSkipped` 2 and per-trip skipped rows; no separate API claim | present (derived) |
| Route labels | yes | live rows return the immutable trip-snapshot route names `ASH-01 Ashaiman` / `ASH-02 Afienya`; the W0-05 fixture route returns its master names `Ashaiman/Tema Station` / `Afienya/Oyibi` (no invented label) | present (contract) |
| Trip links (`27 Settlement · T-1201-A`, `03 Trip settlement`) | yes | trips remain readable; navigation wiring lands with the dispatch UI slice | present (design): link targets 27 Settlement · T-1201-A and 03 Trip settlement |
| Legacy fixture acceptance | yes | `GET /dispatch/summary?date=` still serves the W0-05 fixture response and `run-acceptance.mjs` still proves all 35 checks; the live `/dispatch/daily` route is additive | present |

- **Missing (recorded, owning slice):** settlement cash/MoMo/variance and
  per-trip status (`W3-03`), interactive trip links (`UI slice`).
- **Invented:** none. The live daily view reads confirmed load-outs and the
  append-only batch allocations; no second stock or money ledger is created.

## Rework this forced

- `DispatchOpsStore.GetDaily` excludes `pending_approval`/`ready` load-outs,
  counts planned stops from the load-out stop snapshot, sums delivered and
  returned bags from `production_batch_allocations`, derives served stops from
  distinct delivered stops, and computes skipped stops as planned minus served
  so the two daily checks are real invariants.
- `node scripts/smoke-dispatch-day.mjs` proves the frame's exact live
  arithmetic from two `loaded` trips: 21 planned stops, 19 served, 2 skipped,
  520 loaded, 475 delivered, 45 returned, plus `T-1201-A` credit 240.00 and the
  batch delivery list tie-out (`459 bags to 19 customers`).
