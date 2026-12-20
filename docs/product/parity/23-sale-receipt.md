# 23 Sale receipt — parity with `23 Sale receipt · SR-1201-A02` (frame 10151)

**Frames:** `23 Sale receipt · SR-1201-A02` (frame 10151; `designs/renders/23.png`)

**Project:** Chiga · **Slice:** W3-05 · **Scope:** design-slice plus live sale
receipt posting, batch allocation lines, cost from batch and links. Interactive
navigation remains the UI slice and rider-device sync remains W5.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
`23 Sale receipt · SR-1201-A02` (page `06 Documents`); PNG
`designs/renders/23.png` (2432 × 1288, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/sales/documents/SR-1201-A02`
and settlement posting through `src/Chiga.Core/SaleDocumentStore.cs`;
`POST .../sales/documents` repeat lookup; smoke
`node scripts/smoke-sale-documents.mjs`; tests `SaleDocumentTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Sale receipt · SR-1201-A02` · `Golden Spoon Chop Bar · T-1201-A · stop 2 · 1 Dec 2026` · chip `Posted 10:15 · synced 18:32` |
| Banner | `Posted` · `Musah Ibrahim · rider device · append-only` |
| Lines | columns `Item`, `Batch`, `Qty`, `Price`, `Amount`; row `Sachet bag · 500 ml` `B-0412-A` `20` `12.00` `240.00`; foot `Cash sale` `20` `240.00`; note `Paid in cash at the stop` |
| Money | `Sale` `240.00`; `Tax · exempt` `0.00`; `Receipt total` `240.00`; `Paid · cash` `240.00`; `To 1100 cash on hand` `240.00` |
| Cost | `20 bags of B-0412-A at 5.60` `112.00`; `Gross margin` `128.00`; note `Cost from the batch, not the day's blend` |
| Action | `Open the batch · B-0412-A` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Document head and state | yes | `SaleDocumentResponse` returns `docNo: SR-1201-A02`, `docType: sale_receipt`, `docLabel: Sale receipt`, `status: posted`, `customerName: Golden Spoon Chop Bar`, `tripNo: T-1201-A`, `stopSeq: 2`, `businessDate: 2026-12-01`, rider and vehicle snapshot | present (contract); `synced` timestamp is W5 rider sync |
| Posted banner | yes | `postedBy` stores the settlement poster (`Yaw Mensah` in the smoke); `riderName` is the rider snapshot (`Musah Ibrahim`); documents are append-only (triggers reject update/delete) | present in shape; frame's `rider device` source is W5 rider sync |
| Line and batch allocation | yes | one line with `quantity: 20`, `unitPriceMinor: 1200`, `lineTotalMinor: 24000`, product name from the batch snapshot, and `batchAllocations: [{batchCode: B-0412-A, quantity: 20, unitCostMinor: 560, costMinor: 11200}]` | present |
| Money card | yes | `subtotalMinor: 24000`, `discountMinor: 0`, `taxMinor: 0`, `taxLabel: exempt`, `totalMinor: 24000`, `paidCashMinor: 24000`, `paidMomoMinor: 0`, `creditMinor: 0`, `varianceMinor: 0`; `To 1100 cash on hand` is the chart label, not a second ledger | present (tender fields); account-code label is W4-06 |
| Cost card | yes | `costMinor: 11200` from the batch's own `cost_per_good_bag_minor` (`20 × 560`), `grossMarginMinor: 12800`, cost rows grouped by batch code | present |
| `Open the batch · B-0412-A` | yes | `batchCodes: ["B-0412-A"]`; `GET /production/batches/B-0412-A` is readable; the invoice/receipt counterpart for the stop is exposed as `invoiceDocNo` when a credit portion exists | present (contract); interactive navigation UI deferred |
| Checks | not shown as a card | response emits `Check · 20 bags × 12.00 = 240.00`, `Check · 20 bags allocated = 20 sold`, `Check · 240.00 + 0.00 = 240.00`; all hold | present (extra contract checks) |
| Permissions and refusals | no separate frame | reads use the sale read bridge (`Settlement.Trips.Read*`, `Dispatch.LoadOut.Write`, `Production.Batches.Read`, `Receivables.*`); anonymous `401 Session · signed out`; missing document `404 Sale document · not found`; malformed sale post `400 Sale document · unreadable` | present |

- **Missing:** rider device sync timestamp/source (W5); interactive batch link
  navigation (UI slice); chart account code display (`1100`, W4-06). The frame
  shows the Golden Spoon branch as cash paid at the stop; the live receipt
  carries both `paidCashMinor` and `paidMomoMinor` so a MoMo sale renders the
  same card with `Paid · MoMo`.
- **Invented:** none. The receipt is one append-only document over the posted
  settlement stop and batch allocation snapshot; no second stock or money
  ledger is created.

## Rework this forced

- `SettlementStore.Post` posts one sale receipt for every delivered stop's
  non-credit portion and one credit invoice for its credit portion; the receipt
  records the batch slices and their batch cost, never a day blend.
- `SaleDocumentStore` writes the `SR-{trip suffix}{seq:02}` number, splits the
  stop's batch allocation between the credit and cash portions, validates that
  the slices sum to the delivered bags, and emits allocation and tender checks.
- `node scripts/smoke-sale-documents.mjs` proves `SR-1201-A02` is 20 bags ×
  12.00 = 240.00, `B-0412-A` 20 bags, batch cost 112.00, gross margin 128.00,
  invoice link `INV-0892` and a repeat POST returning the first document.
