# Replenishment · materials and purchase orders — parity with `Replenishment · materials and purchase orders` (frame 4404)

**Frames:** `Replenishment · materials and purchase orders` (frame 4404; `designs/renders/replenishment-materials-purchase-orders.png`)

**Project:** Chiga · **Slice:** R-48 (go-live queue) · **Scope:** supervisor
Operations screen for material cover, the replenishment settings, purchase
orders and the goods-received link that clears a low-cover alert.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4404 — score 100, 0 findings; PNG
`designs/renders/replenishment-materials-purchase-orders.png` (2896 × 3280,
scale 2; frame 1448 × 1640) exported and inspected 2026-12-20 (three stats, the
nine-column materials table with its footer, the nine-column purchase orders
table, the alert note and the four cards).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`; supervisor rail.
**Worker evidence:** `GET /api/v1/tenants/:tenant/replenishment`,
`GET/POST /api/v1/tenants/:tenant/replenishment/settings`,
`GET/POST /api/v1/tenants/:tenant/replenishment/orders`,
`GET /api/v1/tenants/:tenant/replenishment/orders/:poNo`,
`POST /api/v1/tenants/:tenant/replenishment/orders/:poNo/send`,
`POST /api/v1/tenants/:tenant/replenishment/orders/:poNo/receive` in
`src/Chiga.Worker/Worker.cs` → `HandleReplenishmentAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `ReplenishmentStore`; unit coverage
in `tests/Chiga.Tests/ReplenishmentTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderReplenishment`) and the supervisor
`Operations` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Replenishment sets cover, raises, sends and receives a purchase order and
clears the low-cover alert` — issues 90 kg of 100 kg film, sets 7 cover days,
reads the low material, raises `PO-0001`, sends it, records goods received
`GR-0002` and receives the order against it, then reads the covered material
and the cleared alert.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Replenishment` |
| Subtitle | `Supervisor · material cover · purchase orders · goods received` |
| Chip | `1 material · 1 low · 1 open order` |
| Rail | Supervisor: Operations `Production`, `Batches`, `Goods received`, `Replenishment` (active), `Load-out`, `Dispatch`, `Settlement`, `Stock`, `Devices`, `Consignments` · `Not in this role · day close · cash book · limit edits` |
| Stats | `Materials` `1` (`film · kg`) · `Low cover` `1` (`cover below 7 days`) · `Open orders` `1` (`100 kg · PO-0001`) |
| Materials | Caption `Materials · cover as of 9 Dec 2026`; columns `Material`, `Unit`, `On hand`, `Reorder point`, `Cover days`, `Avg daily use`, `Days cover`, `On order`, `State`; row `film · kg · 10.00 · 0.00 · 7 · 3.00 · 3.3 · 100.00 · Low`; footer `1 material` · `100.00` · `1 low` |
| Purchase orders | Caption `Purchase orders · 1 order`; columns `PO`, `Supplier`, `Material`, `Quantity`, `Unit cost`, `Order date`, `Expected`, `Status`, `Goods received`; row `PO-0001 · PolyPack Ghana · film · 100.00 kg · 72.00 · 9 Dec 2026 · 15 Dec 2026 · Sent · —`; footer `1 order` · `Sent` · `—` |
| Alert note | `Alerts never write stock: a low-cover alert clears only when the goods received is recorded` |
| Set cover card | `Set cover`; fields `Material`, `Reorder point`, `Cover days`, `Unit`; action `Save cover` |
| Raise purchase order card | `Raise purchase order`; fields `PO no`, `Supplier code`, `Supplier name`, `Material`, `Quantity`, `Unit`, `Unit cost`, `Order date`, `Expected date`, `Note`; action `Raise order` |
| Send order card | `Send order`; field `Purchase order` (select); action `Send order` |
| Receive order card | `Receive order`; fields `Purchase order` (select), `Goods received`; action `Receive order` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Replenishment`; the screen subtitle line is `Replenishment · materials and purchase orders` | present |
| Chip `1 material · 1 low · 1 open order` | yes | `ReplenishmentDashboardResponse.count`, `lowCount` and the draft/sent orders from `/replenishment/orders` | present |
| Rail item | yes | `Replenishment` is the fourth supervisor `Operations` item, after `Goods received` (`ROLES` in `app.js`, `NAV["supervisor"]` in `designs/build.py`); withheld note unchanged | present |
| `Materials` stat | yes | `count` with note `{material} · {unit}` when one material is watched, else `{n} materials` | present |
| `Low cover` stat | yes | `lowCount` with note `cover below {coverDays} days` from the low item, `all at cover` when none is low | present |
| `Open orders` stat | yes | draft/sent orders; note `{qty} {unit} · {poNo}` for one open order, `{n} orders` above one | present |
| Materials caption `Materials · cover as of {date}` | yes | `ReplenishmentDashboardResponse.asOf` through `dateLabel` | present |
| Materials — `Material`, `Unit`, `On hand`, `Reorder point`, `Cover days` | yes | `material`, `unit`, `onHandQuantity` (`num` 2 places), `reorderPointQuantity`, `coverDays` | present |
| Materials — `Avg daily use`, `Days cover`, `On order` | yes | `averageDailyUse` (2 places), `daysCover` (1 place, `—` when null), `openOrderQuantity` (2 places) | present |
| Materials — `State` | yes | `stateLabel` `Low` / `Covered`; footer `{n} material(s)`, the `On order` sum and `{n} low` | present |
| Purchase orders caption `Purchase orders · {n} order(s)` | yes | `PurchaseOrderListResponse.count` | present |
| Orders — `PO`, `Supplier`, `Material`, `Quantity`, `Unit cost` | yes | `poNo`, `supplierName`, `material`, `{quantity} {unit}`, `unitCostMinor` through `plainMoney` | present |
| Orders — `Order date`, `Expected`, `Status`, `Goods received` | yes | `orderDate`, `expectedDate` (`—` when null), `statusLabel` `Draft` / `Sent` / `Received`, `goodsReceivedDocNo` (`—` when null) | present |
| Orders footer | yes | `{n} order(s)`; with a single order the footer repeats that order's `statusLabel` and `goodsReceivedDocNo ?? '—'` | present |
| Alert note | yes | `ReplenishmentTests`: the daily sweep raises `low_stock:film` (`Low stock`) while cover is low and resolves it only after `GR-0002` is recorded and the order received — alerts never post stock | present |
| `Set cover` card | yes | `ReplenishmentSettingRequest`: `material`, `reorderPointQuantity`, `coverDays`, `unit` → `POST /replenishment/settings` | present |
| `Raise purchase order` card | yes | `PurchaseOrderCreateRequest`: `poNo` (blank lets the store number `PO-{n}`), `supplierCode`, `supplierName`, `material`, `quantity`, `unit`, `unitCostMinor`, `orderDate`, `expectedDate`, `note`; `currency` is sent as `GHS` | present |
| `Send order` card | yes | `PurchaseOrder` select over draft orders → `POST /replenishment/orders/:poNo/send`; renders only when a draft order exists | present |
| `Receive order` card | yes | `PurchaseOrder` select over sent orders plus `Goods received` → `PurchaseOrderReceiveRequest.goodsReceivedDocNo` → `POST /replenishment/orders/:poNo/receive`; renders only when a sent order exists | present |
| Refusals | yes | `Replenishment · unreadable`, `material required`, `reorder point invalid`, `cover days invalid`, `unit too long`, `PO number too long`, `order exists` (409), `quantity required`, `unit cost invalid`, `expected before order`, `order state invalid` (409), `goods received not found` (422), `material mismatch` (422), `supplier not found`, `order not found` (404), `date invalid`; all render in the feedback banner | present |
| Empty states | yes | `No materials watched`, `No purchase orders`; the cards render for a write grant | present |
| Permissions and CSRF | yes | `Stock.GoodsReceived.Read` on every GET, `Stock.GoodsReceived.Write` on every POST and the `X-CSRF-Token` header on mutations; the four cards render only with the write grant | present |

- **Missing:** none at R-48 scope; the live screen draws every section, column,
  field and action on frame 4404.
- **Invented:** none literal. Three live states are derived from the contract
  rather than drawn on the frame: the empty register (`0` counts, `—` dates,
  `No materials watched`), plural notes (`{n} materials`, `{n} orders`), and
  the `Send order` / `Receive order` cards, which render only when a draft or
  sent order exists. The frame's purchase-order fixture is the test's mid-flow
  state (`PO-0001` `Sent`, no goods received yet); the live flow continues to
  `Received` with `GR-0002` and the material state `Covered`.
- **Currency:** `PurchaseOrderResponse.currency` is drawn only as the
  `CURRENCY_MARK` on `Unit cost`; the `currency` request field is sent as
  `GHS` (the store default) because the frame carries no currency field.

## Rework this forced

- Adding `Replenishment` to the supervisor `Operations` group moves the
  supervisor rail one row: `05 Daily dispatch` and `66 Devices · rider
  handsets` grew 604 → 644 and their renders were re-exported at 2896 × 1288;
  both records follow the new frame ids and sizes. All 133 frames were
  re-audited and the 117 parity records citing frame ids were re-synced.
- The screen sits on the supervisor rail because the replenishment write
  routes require `Stock.GoodsReceived.Write`, which only the supervisor role
  seed holds (the owner holds `Stock.GoodsReceived.Read` only); the frame sits
  after `screen_goods` in the build order, matching its rail rank 3 on
  `02 Supervisor`.
- `00-map.md` and `consignments-distributor-stock.md` now quote the ten-item
  supervisor rail with `Replenishment` after `Goods received`.
