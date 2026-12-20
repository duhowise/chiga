# 25 Supplier bill · FB-8841 — parity with `25 Supplier bill · FB-8841` (frame 11078)

**Frames:** `25 Supplier bill · FB-8841` (frame 11078; `designs/renders/25.png`)

**Project:** Chiga · **Slice:** W2-06, completed in W4-03 · **Scope:** design-slice
plus supplier bills, supplier register, per-lot bill evidence and the derived
2100 payables tie/payout clearing. The interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 8799 (page `06 Documents`); PNG `designs/renders/25.png` (2432 × 1384,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/payables/bills` and
`GET /api/v1/tenants/:tenant/payables/bills/:docNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock.mjs`; tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Supplier bill · FB-8841` · `Film Supply Ltd · GR-0001 delivery · 1 Dec 2026 · due 10 Jan 2027` · chip `Received 09:10 · payable` |
| Banner | `Billed` `Yaw Mensah · depot device · 2100 payables` |
| Lines | `Lines · GH¢`; columns `Item`, `Lot`, `Qty`, `Unit cost`, `Amount`; row `Film · low-density roll FL-2026-119 32.0 kg 72.00 2,304.00`; foot `Delivery GR-0001` · `32.0 kg` · `2,304.00`; `Valuation · lot cost at receipt` |
| Money card | `Money · GH¢`: `Billed 2,304.00`, `Input tax 0.00` `not charged on this bill`, `Bill total 2,304.00`, `To 2100 payables 2,304.00`, `Due 10 Jan 2027` |
| Issue card | `Issue · GH¢`: `Issued to R-0412 · 31.0 kg 2,232.00`, `On hand · 1.0 kg 72.00`, `Bill 2,304.00`; `Check · issued + on hand = received` |
| Actions | `Open goods received` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Supplier snapshot and bill header | yes | `SupplierBillResponse` returns `docNo`, `supplierCode`, `supplierName` snapshotted at posting, `supplierInvoiceNo`, `goodsReceivedDocNo`, `description`, `issuedDate`, `dueDate`, `basis`, `serviceFrom`/`serviceTo`, `currency`, `status` | present (contract) |
| Lines, net, tax and total | yes | lines return `item`, `costKind`, `lot`, `quantity`, `unit`, `unitPriceMinor`, derived `netMinor`, `taxMinor`, `valueMinor`; totals sum lines and are checked for overflow | present (contract); `Item` is the document's own description, not a catalog lookup |
| Goods-received link and supplier match | yes | `RecordBill` requires an existing supplier (`422 Supplier bill · supplier not found`), an existing linked delivery (`422 Supplier bill · goods received not found`), and a matching supplier (`422 Supplier bill · supplier mismatch`) | present |
| Input tax and payable value | yes | `taxMinor` is stored per line, defaults 0 and refuses negatives; `totalMinor = net + tax`; a bill never computes VAT from a global rate | present (contract, no hardcoded tax) |
| Per-lot issue/on-hand evidence | yes | `GET /payables/bills/:docNo` returns `lots[]` with `lot`, `received`, `issued`, `onHand`, `unitCostMinor`, `billedQuantity`, `balances`, `coveredByBill`; `Check · issued + on hand = received` holds and returns the lot count | present |
| `Open goods received` / `Open the stock position` | yes | navigation targets `20 Goods received` and `18 Stock position`; both reads exist; UI links deferred | present (contract); UI deferred |
| Payables posting to 2100 | yes | W4-03: `GET /payables/register` derives open payables from posted bills less append-only payouts and ties account 2100; `GET /payables/bills/:docNo` returns `paidMinor`, `outstandingMinor` and derived `open` / `partially_paid` / `paid`; `POST /payables/payouts` clears against the bill | present (contract); interactive payout UI deferred |
| Permissions, CSRF and refusals | no separate frame | read bridge `Reporting.Payables.Read` / `Receivables.Debtors.Read` / `Stock.GoodsReceived.Read`; write bridge `Payables.Bills.Write` / `Receivables.CreditNotes.Write` + CSRF; malformed `400 Supplier bill · unreadable`; duplicate `409 Supplier bill · document exists`; `Supplier bill · due before issue`, `basis invalid`, `period inverted`, line refusals; anonymous `401 Session · signed out` | present |

- **Missing (recorded, owning slice):** links and rendered document UI (UI
  slice). 2100 payables register and payout clearing are delivered in W4-03.
- **Invented:** none. The bill's lot evidence is derived from store movements
  and the bill's own line quantity, not a second stock ledger; no amount is
  posted to cash or payables stores that do not exist yet.

## Rework this forced

- `StockStore.RecordBill` validates the supplier, optional linked delivery,
  dates, basis (`actual`/`estimated`), service period, currency, reference,
  note and each line, rounds net money half-up once and stores line values.
- `StockStore.GetBillDocument` walks store movements for the bill's lots:
  received = positive deltas, issued = negative deltas, on hand = received −
  issued, then checks both `received = issued + on hand` and billed quantity =
  issued + on hand.
- Smoke proves the frame arithmetic: 32.0 kg × 72.00 = 2,304.00; 31.0 kg issued
  at 72.00 = 2,232.00; 1.0 kg on hand = 72.00; 2,232.00 + 72.00 = 2,304.00; lot
  evidence `received 32 / issued 31 / onHand 1 / balances true / coveredByBill
  true`.
