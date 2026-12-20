# 32 Price list — parity with `32 Price list` (frame 2281) and `34 Set a price` (frame 10672)

**Frames:** `32 Price list` (frame 2281; `designs/renders/32.png`) · `34 Set a price` (frame 10672; `designs/renders/34.png`)

**Project:** Chiga · **Slice:** W1-03 · **Scope:** design-slice plus the
effective-dated tiered price-list contract. W0-04 delivered the generic PWA
shell; the interactive configuration screen lands with the configuration UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 1956, 9166 — score 100, 0 findings; PNGs `designs/renders/32.png`
(2896 × 2912, scale 2) and `designs/renders/34.png` (2432 × 1384, scale 2)
re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner` for 32, `06 Documents` for 34.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/configuration/price-lists`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/PriceListStore.cs`;
smoke `node scripts/smoke-pricing.mjs`; unit tests `PricingTaxCreditTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Price list · configuration` · `Unit price · per bag · per carton` · chip `1 current · 1 scheduled · 1 superseded` |
| Table columns | `Unit`, `Price`, `From`, `Set by`, `Recorded`, `Used by`, `Status` |
| Table rows | `Bag · 30 × 500 ml` · `12.00` · `1 Dec 2026` · `Ashaiman association` · `Auntie Akos · 28 Nov` · `load-out · sale · credit` · `current`; same unit at `12.50` from `1 Jan 2027` · `scheduled`; same unit at `11.50` from `1 Sep 2026` · `superseded`; `Carton · 12 × 500 ml` · `—` · `not configured` |
| Table foot | `4 rows` · `1 current` · `1 scheduled` |
| Prices card | `Price · GH¢`: `T-1201-A · 300 bags` `3,600.00`; `T-1201-B · 220 bags` `2,640.00`; `Value loaded out · 520 bags` `6,240.00`; `Load-out price · the list in force on the day` |
| Effective dating card | `Effective dating`: `Current price from` `1 Dec 2026`; `Previous price` `11.50`; `Trips loaded at the old price` `0`; `Dating · load-out price, not current` |
| History card | `Price · history`: `From`, `Price`, `Set by`, `Recorded`, `Note`; foot `3 records` · `new row · never an edit` |
| Actions | `Set a price`, `Open the tax rates`, `Open product lines` |
| Linked 34 form | `Set a price` · `Draft · nothing applied`; fields `Unit`, `Current price`, `Current from`, `Set by`, `Price`, `From`, `Tier`, `Applies to`, `Trips already loaded`; actions `Schedule the price`, `Cancel` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and chip | yes | `PriceListResponse` returns `items`, `total`, `current`, `scheduled`, `superseded`; counts are computed by comparing each inclusive window with the business date | present |
| `Unit` | yes | `sku` and derived `unitLabel` from the line grammar (`bag`, `unitsPerSellable`, `unitVolumeMl` → `Bag · 30 × 500 ml`) | present (derived) |
| `Price` / `From` / `Set by` / `Recorded` | yes | `priceMinor` + `currency`, `effectiveFrom`, `scope`, `createdBy` + `createdAt` from `configuration_price_items` joined to the price actor row | present |
| `Used by` | yes | `usedBy` is the frame's static capability word `load-out · sale · credit`; the operational links are W3/W4 | present (frame word) |
| `Status` | yes | computed by date, never stored: future → `scheduled`, ended → `superseded`, otherwise `current` | present |
| `current` / `scheduled` / `superseded` rows | yes | onboarding seeds the opening retail/Opening price; a future price for the same unit, tier and scope closes the prior open window and appends a scheduled row; history retains the superseded row | present |
| `Carton · 12 × 500 ml` `not configured` | yes | the API lists configured price rows only; the known-unconfigured placeholder belongs to the configuration UI | present (design); placeholder rendering deferred |
| `Price` card day value | yes | `T-1201-A`, `T-1201-B` and `Value loaded out · 520 bags` are dispatch/ledger facts computed by the day surfaces (W0-05/W3), not price-list configuration; the frame's arithmetic `520 × 12.00 = 6,240.00` holds | present (design/domain); live dispatch read deferred |
| `Current price from` | yes | `effectiveFrom` of the current/next window is the dated anchor; the screen defers to the configuration UI | present (contract) |
| `Previous price` | yes | the prior window's `priceMinor` is the previous row in the list; no second price ledger is stored | present (contract); UI deferred |
| `Trips loaded at the old price` | yes | W3-01 snapshots each load-out stop's `unit_price_minor` in `dispatch_load_out_stops`, so a later price change cannot rewrite a loaded trip; the frame's aggregate count is a dispatch/report read | present (record field); aggregate count deferred to dispatch UI |
| `Price · history` | yes | each price row is retained; listing returns every window ordered by unit/tier/scope/from; a new row is appended rather than editing a past row | present |
| `Set a price` action | yes | `POST /configuration/price-lists` with `sku`, `customerTier`, `scope`, `priceMinor`, `currency`, `effectiveFrom`, optional `effectiveTo`; returns `201 PriceListItemResponse` | present (contract); UI deferred |
| `Open the tax rates` / `Open product lines` actions | yes | link targets are drawn; `33 Tax rates` and `31 Product lines` are W1-03/W1-02 screens | present (design) |
| Linked 34 controls | yes | `Unit → sku`, `Set by → scope`, `Price → priceMinor`, `From → effectiveFrom`, `Tier → customerTier`; `Applies to` and `Trips already loaded` remain read-only dispatch/scope presentation; `Schedule the price` calls the same POST | present (contract); UI deferred |
| `Tier` / `To` on the record | not columns on 32 | `customerTier` and `effectiveTo` are returned because a window cannot be checked without them; the approved old parity recorded the same two record facts | present (record facts, not controls) |
| Permissions, CSRF and refusals | yes | reads need `Configuration.PriceLists.Read`, writes need `Configuration.PriceLists.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; refusals `Price list · unreadable`, `unit required`, `unit not found`, `tier invalid`, `scope required`, `scope too long`, `price required`, `price invalid`, `currency invalid`, `effective from invalid`, `effective to invalid`, `window invalid`, `date invalid`, `overlaps`, `not found` | present |

- **Missing:** the interactive configuration screen and `34` form rendering
  are deferred; `Trips loaded at the old price` is a Dispatch snapshot fact
  (W3); `T-1201-A`/`T-1201-B` day-value reads belong to dispatch (W0-05/W3).
  The carton placeholder is a known-unconfigured UI row.
- **Invented:** none. `customerTier` and `effectiveTo` are record fields
  required by the overlap rule, not new controls; `usedBy` is the frame's own
  capability word; `status` is derived by date and never stored.

## Rework this forced

- `PriceListStore` validates `sku` exists, tier is one of `retail`,
  `distributor`, `institution`, scope max 100, price is a non-negative minor
  amount, currency is three letters, dates are `yyyy-MM-dd` and `to ≥ from`.
- Overlap refusal is real: an inclusive window overlapping another row for the
  same `sku` + `customerTier` + `scope` is refused `422 Price list · overlaps`.
  A future price may close the prior open-ended window (effective day before
  the new start) and append its own row; a past or closed overlap is refused.
- `SetupStore.Onboard` seeds the opening retail/Opening price and records the
  owner as its actor, so the frame's `Recorded` column has a real source for a
  fresh shop.
- W1-03 added 25 design verification identities (336 total), including the
  seven columns, four status words, footer, three actions, history columns,
  nine controls and two actions on linked `34`, three tiers, five page
  placements and the credit-limit arithmetic; frame geometry and text did not
  change and `32.png`/`34.png` were re-exported at scale 2 and inspected
  2026-12-17.
