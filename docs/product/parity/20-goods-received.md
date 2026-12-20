# 20 Goods received — parity with `20 Goods received` (frame 3958)

**Frames:** `20 Goods received` (frame 3958; `designs/renders/20.png`)

**Project:** Chiga · **Slice:** W2-06 · **Scope:** design-slice plus the material
day ledger, goods-received list and store-leg-only material movements. Stock
count opening and transfer rows remain W2-07; the interactive screen is the UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3457 (page `02 Supervisor`); PNG `designs/renders/20.png` (2896 × 1768,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/stock/materials?date=` and
`GET /api/v1/tenants/:tenant/stock/goods-received[?date=]`
(`Stock.Position.Read` / `Stock.GoodsReceived.Read`) in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock.mjs`; tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Goods received · 1 December 2026` · `Material entrance` · chip `As at 18:40 · 18.5 kg on hand` |
| Banner | `Billed` `FB-8841 · 32.0 kg at 72.00 · due 10 Jan 2027` |
| Lanes | `Opening counted` `GH¢3,456.00` `48.0 kg · SC-0001 · 06:00`; `Received today` `GH¢2,304.00` `32.0 kg · GR-0001 · 09:10`; `Issued to runs` `GH¢4,428.00` `61.5 kg across two runs`; `On hand` `GH¢1,332.00` `18.5 kg · 17.5 + 1.0 by lot` |
| Table | columns `Time`, `Document`, `Material · lot`, `Received`, `Issued`, `Bill`, `Value`; rows `SC-0001 · count`, `GR-0001 · delivery`, `R-0411 · issue`, `R-0412 · issue`; foot `On hand` · `4 movements` · `FL-2026-118 17.5 · FL-2026-119 1.0` · `80.0 kg` · `61.5 kg` · `1,332.00` |
| Balance card | `Opening count · SC-0001 3,456.00`, `Purchased · GR-0001 2,304.00`, `Issued to runs −4,428.00`, `On hand 1,332.00`; `Check · 48.0 + 32.0 − 61.5 = 18.5 kg` |
| Entrances card | `Goods received` `Lot cost`; `Stock count` `Balance` |
| Actions | `Record goods received` · `Open the delivery · GR-0001` · `Count the store` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Lanes opening / received / issued / on hand | yes | `MaterialDayResponse` returns `openingKg`, `receivedKg`, `issuedKg`, `onHandKg` plus signed minor values `openingMinor`, `receivedMinor`, `issuedMinor`, `onHandMinor` | present (contract); opening is 0 until W2-07 stock counts exist |
| Movement rows and footer | yes | `rows[]` returns `occurredAt`, `document`, `refType`, `material`, `lot`, `received`, `issued`, `bill`, `valueMinor`, `onHandAfter`; `movementCount` counts store rows only | present (contract); bill column carries the raw bill reference, not the due-date label |
| Balance check | yes | `checks[]` returns the exact label `Check · 0.0 + 32.0 − 31.0 = 1.0 kg` in the W2-06 smoke flow and `Holds` from stored store movement deltas | present (contract, no opening count yet) |
| Entrances vocabulary | yes | goods received rows carry `purchase_in` and lot cost; stock count rows carry `refType: stock_count`; stock counts are W2-07 | present for goods received; missing stock count entrance (W2-07) |
| `Record goods received` | yes | opens `84 Record goods received`; `POST /stock/goods-received` (`Stock.GoodsReceived.Write` + CSRF) returns `201 GoodsReceivedResponse` | present (contract); UI deferred |
| `Open the delivery · GR-0001` | yes | opens `46 Goods received · GR-0001`; `GET /stock/goods-received/:docNo` returns the delivery document and checks | present (contract); UI deferred |
| `Count the store` | yes | `POST /stock/counts` (W2-07) records the counted store and variance; interactive UI deferred | present (contract) |
| Permissions and refusals | no separate frame | `Stock.GoodsReceived.Read` for list/detail; `Stock.Position.Read` for material day; anonymous `401 Session · signed out`; wrong method `405 Method · not available`; bad date `422 Stock · date invalid` | present |

- **Missing (recorded, owning slice):** `SC-0001` opening count and count
  entrance rows (W2-07); exact `Bill` due-date display and time-only row
  rendering (needs presentation slice over `billRef`/`occurredAt`); interactive
  screen and links (UI slice).
- **Invented:** none. The material day reads only `depot`/`quarantine` store
  legs, so the machine in/consumed legs posted by material issues never appear
  in received or issued totals.

## Rework this forced

- `StockStore.GetMaterialDay` filters `location IN ('depot', 'quarantine')` and
  `ref_type IN ('goods_received', 'material_issue', 'stock_count')`; the smoke
  proves a `32.0 kg` receipt and `31.0 kg` issue produce **2** store movements
  (not 4), no machine legs, received `32`, issued `31`, on hand `1`, and the
  check holds.
- `StockStore.RecordGoodsReceived` validates store location (`depot` or
  `quarantine`) so a receipt cannot disappear from the store ledger.
