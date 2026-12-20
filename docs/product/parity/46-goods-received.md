# 46 Goods received · GR-0001 — parity with `46 Goods received · GR-0001` (frame 11530)

**Frames:** `46 Goods received · GR-0001` (frame 11530; `designs/renders/46.png`)

**Project:** Chiga · **Slice:** W2-06 · **Scope:** design-slice plus the
goods-received document read, its delivery/lot checks and lot cost. Stock count
opening (`SC-0001`), the owner-view ledger postings and the interactive screen
remain later slices.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9513 (page `06 Documents`); PNG `designs/renders/46.png` (2432 × 1392,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/stock/goods-received/:docNo`
(`Stock.GoodsReceived.Read`) in `src/Chiga.Worker/TenantDurableObject.cs` →
`src/Chiga.Core/StockStore.cs`; smoke `node scripts/smoke-stock.mjs`; tests
`StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Goods received · GR-0001` · `Film Supply Ltd · film delivery · 1 December 2026` · chip `Received 09:10 · billed` |
| Banner | `Received` `Yaw Mensah · depot gate · 1310 up · 2100 up` |
| Receipt card | `Receipt · GH¢`: `Supplier Film Supply Ltd`, `Material Film · low-density roll`, `Lot FL-2026-119`, `Quantity 32.0 kg`, `Unit cost 72.00`, `Delivery value 2,304.00`, `Bill · due FB-8841 · 10 Jan 2027` |
| Money card | `Money · GH¢`: `1310 film on hand 2,304.00`, `2100 payables 2,304.00`, `Stock value after 5,760.00`, `Cost basis lot cost at receipt` |
| Checks | `Check · 32.0 kg × 72.00 2,304.00`; `Check · delivery value = FB-8841 2,304.00`; `Check · 48.0 + 32.0 − 61.5 kg issued 18.5 kg on hand` |
| Actions | `Open the bill · FB-8841` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Receipt header, supplier, material, lot, quantity, unit cost | yes | `GoodsReceivedResponse` returns `docNo`, `businessDate`, supplier code/name snapshots, `deliveryNote`, `billRef`, `receivedBy`, `location`, `status`, `note`, `currency`, `lines[]` with `materialCode`, `description`, `lot`, `quantity`, `unit`, `unitCostMinor`, derived `valueMinor` | present |
| Delivery value and bill link | yes | `totalValueMinor` sums line values; `billRef` is stored; linked bill total is read from `payables_supplier_bills` when present | present |
| Check qty × unit cost | yes | `checks[]` carries `Check · 32.0 kg × 72.00` with value `2,304.00` and `Holds` from rounded multiplication | present |
| Check delivery value = bill | yes | `checks[]` carries `Check · delivery value = FB-8841`; it holds when the linked bill exists with equal total, and is pending (`false`) before the bill is recorded | present (pending state is explicit) |
| Per-lot issued + on-hand check | yes | `checks[]` carries the lot-scoped check `Check · 0.0 + 32.0 − 31.0 kg issued` → `1.0 kg on hand`; frame's whole-day film check needs W2-07 opening count | present (lot-scoped equivalent); missing frame's exact whole-day form |
| Money card postings to 1310/2100 | yes | receipt stores lot cost and delivery value; stock value and general-ledger postings (W2-07/W4-03) are derived by the reporting projections | present (contract) |
| `Open the bill · FB-8841` / `Open the stock position` | yes | `GET /payables/bills/:docNo` and `GET /stock/position` exist; links are UI slice | present (contract); UI deferred |
| Permissions and refusals | no separate frame | `Stock.GoodsReceived.Read`; anonymous `401 Session · signed out`; unknown document `404 Goods received · not found`; wrong method `405 Method · not available` | present |

- **Missing (recorded, owning slice):** opening count `SC-0001` (W2-07);
  whole-day film on-hand check wording (`48.0 + 32.0 − 61.5 = 18.5`) until
  stock count exists; 1310/2100 ledger postings and stock value after
  (W2-07/W4-03); interactive screen and links (UI slice).
- **Invented:** none. The document's line value and checks are computed from
  stored receipt lines and store movements; no second stock ledger is written.

## Rework this forced

- `StockStore.ReadGoodsReceived` builds a value check per line, a delivery
  value check when `billRef` is present, and a per-lot balance check using only
  store legs; duplicate documents are refused `409 Goods received · document
  exists`.
- Added store-location validation (`depot`/`quarantine`) after noticing that a
  receipt at an arbitrary location would be excluded from the store ledger;
  `Goods received · location invalid` is tested.
- `node scripts/smoke-stock.mjs` proves the linked bill check flips from pending
  to holding after `FB-8841` is recorded and that the lot check returns
  `1.0 kg on hand`.
