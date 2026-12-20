# 18 Stock position — parity with `18 Stock position` (frame 5657)

**Frames:** `18 Stock position` (frame 5657; `designs/renders/18.png`)

**Project:** Chiga · **Slice:** W2-06, extended in W2-07 · **Scope:** design-slice plus the stock
position read contract, stock counts, custody lanes and transfers.
Owner-view tie wording and full ledger remain W4-03/W4-06; the interactive screen is the
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4615 (page `02 Supervisor`); PNG `designs/renders/18.png` (2896 × 1560,
scale 2) re-exported and inspected 2026-12-17 after the W2-07 alignment.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/stock/position[?date=]`
(`Stock.Position.Read`) in `src/Chiga.Worker/TenantDurableObject.cs` →
`src/Chiga.Core/StockStore.cs`; unit tests `StockLedgerTests` and
`StockCountTransferTests`; smokes `node scripts/smoke-stock.mjs` and
`node scripts/smoke-stock-count.mjs`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Stock · 1 December 2026` · `1 December 2026 · 5 lots` · chip `As at 18:40 · 4,243.40 on hand` |
| Lanes | `Raw materials` `GH¢1,332.00` `film 18.5 kg in 2 lots at 72.00/kg`; `Work in progress` `GH¢0.00` `0.0 kg on the machines · 4 issue lines, all drawn`; `Finished goods` `GH¢2,911.40` `503 bags at each batch's own cost`; `Returnables` `n/a` `the sachet line has none` |
| Table | columns `Item`, `Batch / lot`, `Best before`, `Custody`, `On hand`, `Cost each`, `Value`; rows finished `B-0412-A 30 bags`, `B-0412-B 473 bags`, film lots `17.5 kg` and `1.0 kg`, salt `0.0 kg`; foot `5 lines` · `2 batches · 2 lots` · `1 expiry` · `depot + store` · `503 bags · 18.5 kg` · `4,243.40` |
| Custody strip | `Custody lanes` `Depot 503 bags` `On vehicle 0` `Quarantine 0`; `Custody · not a disposition` |
| Checks | `Check · stock value 4,243.40 = owner view in stock 4,243.40`; `Returnables · none on the sachet line` |
| Actions | `Transfer stock` · `Count the store` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header date, lots and on-hand value | yes | `StockPositionResponse` returns `asOfDate`, `currency`, `totals.lots` and `totals.valueMinor`; `?date=` selects the business date | present (contract) |
| Four lanes with basis and live state | yes | `lanes[]` carries `key`, `label`, `valueMinor`, `basis`, `live`: `raw` from store movement net quantity × latest lot cost, `wip` from issue WIP × unit cost, `finished` from released batches less allocations at batch CPGB, `returnables` from configured returnable lines | present (contract) |
| Table rows, cost each and values | yes | `rows[]` carries `item`, `batchLot`, `bestBefore`, `custody`, `quantity`, `unit`, `unitCostMinor`, `valueMinor`; finished batches carry expiry and physical custody, raw lots carry store custody and latest unit cost; zero-quantity lots with history remain visible (`Salt 0.0 kg`) while value/basis uses positive lots | present (contract) |
| Footer totals | yes | `totals` carries `lines`, `batches`, `lots`, `expiries`, `custody` (`depot + store`), `onHand` and `valueMinor`; finished bag count (depot + quarantine) and positive raw kg are packed into `onHand` | present (contract) |
| Custody strip | yes | `custody` returns `depotBags`, `onVehicleBags`, `quarantineBags`; finished custody reads physical depot/quarantine transfers from the append-only movement ledger, never a disposal inference | present (contract) |
| Check tie | yes | `checks[]` returns `Holds` for raw + WIP + finished = position value; the frame's exact owner-view tie wording waits on the owner money view | present (contract, equivalent identity); missing exact wording |
| `Transfer stock` / `Count the store` | yes | `POST /stock/transfers` and `GET`/`POST /stock/counts` (+ GET by document) implement the paired custody transfer and count/variance document; links target `76 Post a stock transfer` and `44 Stock count · SC-0002` | present (contract); UI deferred |
| Permissions, CSRF and refusals | no separate frame | `Stock.Position.Read`; anonymous `401 Session · signed out`; missing permission `403 Access · not permitted`; bad date `422 Stock · date invalid`; wrong method `405 Method · not available` | present |

- **Missing (recorded, owning slice):** owner-view wording of the tie check
  (W4-06); interactive screen and links (UI slice). Stock count opening `SC-0001`,
  zero-quantity shelf rows, custody lanes and transfers are now present.
- **Invented:** none. `basis` strings explain the source of each lane; finished
  value uses each batch's own CPGB and raw value uses each lot's receipt/count
  cost; custody counts come only from stored facts.

## Rework this forced

- `StockStore.GetPosition` reads raw lots only from store-location movements
  (`depot`, `quarantine`), never from machine issue legs, so a kilogram moved to
  a run is not counted twice; finished goods subtract delivered, on-vehicle and
  wasted allocations from released good bags and then apply finished custody
  movements (transfers/count adjustments), splitting rows as `depot + quarantine`
  while keeping the batch total unchanged.
- W2-06 added 31 design verification checks (492 identities total); W2-07 adds
  19 more (511 identities total) covering `44`/`50`/`75`/`76` and the migration
  0015 health frame; `18.png`, `44.png`, `50.png`, `75.png`, `76.png` and
  `ops-tenant-health.png` were exported at scale 2 and inspected 2026-12-17.
- `node scripts/smoke-stock.mjs` proves a received lot at `72.00/kg`, a `31.0 kg`
  issue at inherited lot cost, raw lane `72.00`, one row `1.0 kg`, equal totals
  and a holding lane check; `node scripts/smoke-stock-count.mjs` proves the
  fixture stock position `4,243.40` (5 lines, 2 batches, 2 lots, `503 bags ·
  18.5 kg`), variance-adjusted `4,207.40` (`18.0 kg`), and physical custody
  `473` depot / `30` quarantine after `ST-0001`; fresh smoke schema
  `15/0 · 57 tables · SQLite 600 KB`.
