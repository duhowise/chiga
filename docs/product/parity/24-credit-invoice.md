# 24 Credit invoice — parity with `24 Credit invoice · INV-0891` (frame 10224)

**Frames:** `24 Credit invoice · INV-0891` (frame 10224; `designs/renders/24.png`)

**Project:** Chiga · **Slice:** W3-05 · **Scope:** design-slice plus live
credit invoice posting, batch allocation lines, limit-after bound, links to
receipt, credit note and payment. Interactive navigation is the UI slice and
the live debtors register is W4-02.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
`24 Credit invoice · INV-0891` (page `06 Documents`); PNG
`designs/renders/24.png` (2432 × 1344, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/sales/documents/INV-0891`
through `src/Chiga.Core/SaleDocumentStore.cs`; credit note and payment links
through `/credit-notes` and `/payments`; smoke `node scripts/smoke-sale-documents.mjs`;
tests `SaleDocumentTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Credit invoice · INV-0891` · `Maame Serwaa Provisions · T-1201-A · stop 1 · due 8 Dec 2026` · chip `Posted 16:50 · 7-day terms` |
| Banner | `Posted` · `Musah Ibrahim · rider device · 1200 receivables` |
| Lines | columns `Item`, `Batch`, `Qty`, `Price`, `Amount`; row `Sachet bag · 500 ml` `B-0412-A` `12` `12.00` `144.00`; foot `Credit sale` `12` `144.00`; note `Due 8 Dec 2026 · aging from due date` |
| Money | `Sale` `144.00`; `Tax · exempt` `0.00`; `Discount` `0.00`; `Invoice total` `144.00`; `To 1200 receivables` `144.00`; `Limit · after this` `56.00` |
| Cost | `12 bags of B-0412-A at 5.60` `67.20`; `Gross margin` `76.80`; note `Settlement · the trip` |
| Actions | `Open the batch · B-0412-A` · `Open the debtors list` · `Open the credit note · CN-0001` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Document head and due date | yes | `docNo: INV-0891`, `docType: invoice`, `docLabel: Credit invoice`, `status: posted`, `customerName: Maame Serwaa Provisions`, `tripNo: T-1201-A`, `stopSeq: 1`, `businessDate: 2026-12-01`, `dueDate: 2026-12-08` from the load-out stop's 7-day credit terms, rider/vehicle snapshot | present (contract); `postedBy` is the settlement poster, rider device sync is W5 |
| Line and batch allocation | yes | one line `quantity: 12`, `unitPriceMinor: 1200`, `lineTotalMinor: 14400`, product and batch `B-0412-A`, `batchAllocations[0].quantity: 12` | present |
| Money card | yes | `totalMinor: 14400`, `creditMinor: 14400`, `paidCashMinor: 0`, `paidMomoMinor: 0`, `taxMinor: 0`, `taxLabel: exempt`, `discountMinor: 0`, `creditLimitMinor: 20000`, `limitAfterMinor: 5600`; `To 1200 receivables` is the chart label | present (amounts and limit); `1200` chart prefix is W4-06 |
| Limit-after check | not shown as a card | `Check · 200.00 − 144.00 = 56.00` holds; `creditLimitMinor` and `limitAfterMinor` are snapshots of the posting | present (extra contract check) |
| Cost card | yes | `costMinor: 6720` (`12 × 560`), `grossMarginMinor: 7680` from batch cost, not the day's blend | present |
| `Open the batch · B-0412-A` | yes | `batchCodes: ["B-0412-A"]`; batch trace route is readable | present (contract); UI navigation deferred |
| `Open the debtors list` | yes | the invoice exposes `outstandingMinor`, `creditNotes[]` and `payments[]`; the live ageing register/statement is W4-02 | present in response shape; debtors screen W4-02/UI |
| `Open the credit note · CN-0001` | yes | `creditNotes[]` lists posted notes against the invoice (`CN-0001`, 2 bags, 24.00) and `outstandingMinor` falls to 120.00 after the note; `receiptDocNo` links the same stop's cash receipt `SR-1201-A01` | present (contract); interactive link UI deferred |
| Checks | not shown as a card | `Check · 12 bags × 12.00 = 144.00`, `Check · 12 bags allocated = 12 credited`, `Check · 144.00 − 0.00 − 0.00 = 144.00`; all hold before note/payment and update with their links | present (extra contract checks) |
| Permissions and refusals | no separate frame | sales read bridge for reads; credit-note write is `Receivables.CreditNotes.Write` + CSRF; malformed/unknown documents keep their document-specific refusals; append-only triggers reject edits | present |

- **Missing:** live debtors list/ageing endpoint (W4-02); chart account prefix
  `1200` (W4-06); rider device sync banner (W5); interactive navigation (UI
  slice). The frame shows an invoice for the credit portion (12 bags, 144.00);
  a mixed stop also has a separate cash receipt for the remaining 13 bags
  (`SR-1201-A01`, 156.00), and `receiptDocNo` is that link.
- **Invented:** none. The invoice is an append-only document over the credit
  portion of the posted settlement stop and its batch allocation; it does not
  mutate the load-out or create a second ledger.

## Rework this forced

- Credit invoices post for the credit bags only (`12` bags here), with a due
  date from the load-out's credit days and a `limitAfterMinor` snapshot; the
  first invoice number is `INV-0891` so the Ashaiman fixture day matches its
  invoice book.
- `SaleDocumentStore` resolves the linked receipt, credit notes and payment
  allocations on read so the invoice is the hub of the document links.
- `node scripts/smoke-sale-documents.mjs` proves `INV-0891` is 12 × 12.00 =
  144.00, 12 allocated bags, limit 200.00 − 144.00 = 56.00, due 8 Dec 2026,
  link to `SR-1201-A01`, and that it carries `CN-0001` and `PAY-0001` after
  those documents post.
