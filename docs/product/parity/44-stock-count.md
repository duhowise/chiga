# 44 Stock count · SC-0002 — parity with `44 Stock count · SC-0002` (frame 10390)

**Frames:** `44 Stock count · SC-0002` (frame 10390; `designs/renders/44.png`)

**Project:** Chiga · **Slice:** W2-07 · **Scope:** design-slice plus the stock
count document, count-tie checks and append-only adjustment. The interactive
count screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9335 (page `06 Documents`); PNG `designs/renders/44.png` (2432 × 1464,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/stock/counts` and
`GET /api/v1/tenants/:tenant/stock/counts/:docNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock-count.mjs`; tests `StockCountTransferTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Stock count · SC-0002` · `Store and depot · closing count · 1 December 2026` · chip `Posted 18:50 · Yaw Mensah` |
| Report bar | `Count` `SC-0002 · closing count`; `Scope` `store + depot`; `Variance` `0 lines` |
| Table | columns `Item`, `Lot / batch`, `Book`, `Counted`, `Variance`, `Value`; rows `Finished goods B-0412-A 30 bags 30 bags 0 168.00`, `Finished goods B-0412-B 473 bags 473 bags 0 2,743.40`, `Film FL-2026-118 17.5 kg 17.5 kg 0 1,260.00`, `Film FL-2026-119 1.0 kg 1.0 kg 0 72.00`, `Salt SALT-2026-11 0.0 kg 0.0 kg 0 0.00`; foot `5 lines` · `2 batches · 2 lots` · `0.0` · `4,243.40` |
| Checks | `Check · count value = stock position` → `4,243.40`; `Check · counted bags = depot finished goods` → `503` |
| Actions | `Post the count` · `Re-count the store` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, actor, scope and posted state | yes | `StockCountResponse` returns `docNo`, `businessDate`, `countedBy`, `location`, derived `scope` (`store + depot` for depot), `status: posted`, `countedAt` and optional `note` | present (contract) |
| Columns, rows and footer totals | yes | lines return `seq`, `item`, `itemKind`, `lot`, `bookQuantity`, `countedQuantity`, derived `variance`, `unit`, `unitCostMinor`, derived `valueMinor`, `currency`; `totals` returns lines, counted batches/lots, variance lines, counted bags, book/counted/variance value | present (contract) |
| Book versus counted per lot/batch | yes | material book reads the append-only store movement balance at the location; finished book reads released batch good bags less delivered/on-vehicle/wasted allocations plus finished custody adjustments; a first count at a location opens the lot/book at the supplied lot cost | present |
| `Check · count value = stock position` | yes | response `checks[]` returns exact label and value `4,243.40`, holding when booked and counted totals tie; opening counts establish the book without false variance | present |
| `Check · counted bags = depot finished goods` | yes | response carries the counted finished bags (`503`) against the booked depot finished bags; holds when equal | present |
| `Post the count` | yes | `POST /stock/counts` (`Stock.Position.Read` read; write bridge `Stock.Counts.Write` / `Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write` + CSRF) returns `201 StockCountResponse`; no movement is written when every variance is zero | present (contract); UI deferred |
| `Re-count the store` / `Cancel` | yes | navigation targets `50 Stock count · SC-0002 · variance` and `18 Stock position` in design; both read surfaces exist | present (design); UI deferred |
| Permissions and refusals | no separate frame | owner/accountant write 403; missing CSRF 403; anonymous 401; malformed `400 Stock count · unreadable`; duplicate `409 Stock count · document exists`; missing `404 Stock count · not found`; count and line tables are append-only (`stock counts are append-only`, `stock count lines are append-only`) | present |

- **Missing (recorded, owning slice):** interactive count screen, line editing
  and navigation (UI slice); no new fields are drawn on the frame.
- **Invented:** none. The count document and its lines are append-only; the
  movement ledger remains the single stock ledger.

## Rework this forced

- `StockStore.RecordStockCount` reads all book quantities before writing,
  validates duplicate lines and lot cost, computes variance per line, and
  writes one `stock_count` document plus zero/one append-only movement per line.
- `ReadGoodsReceived` and `GetMaterialDay` distinguish `opening_balance` from
  `adjustment_count`, so a later count adjustment does not rewrite the opening.
- `node scripts/smoke-stock-count.mjs` proves `SC-0002` 5 lines, book/counted
  `4,243.40`, `503` bags, both checks holding and zero movements written.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
