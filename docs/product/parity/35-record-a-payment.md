# 35 Record a payment — parity with `35 Record a payment` (frame 12008)

**Frames:** `35 Record a payment` (frame 12008; `designs/renders/35.png`)

**Project:** Chiga · **Slice:** W3-05, extended W4-02 · **Scope:** design-slice
plus live customer payment posting with oldest-due-first invoice allocation,
invoice and credit-note links, before/after debtor snapshots and cash-book
posting. The interactive draft form is the UI slice; the full debtors
register/ageing, statements, write-offs and money movement are W4-02.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9742, `35 Record a payment` (page `06 Documents`); PNG
`designs/renders/35.png` (2432 × 1728, scale 2; frame 1216 × 864) exported and
inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST`/`GET /api/v1/tenants/:tenant/payments` backed by
`src/Chiga.Core/SaleDocumentStore.cs`; smoke
`node scripts/smoke-sale-documents.mjs`; tests `SaleDocumentTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Record a payment` · `Owner · 2 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `DRAFT` · `On submit · 1200 −120.00 · 1110 +120.00` |
| Customer card | `Customer · GH¢`: `Customer` `Maame Serwaa Provisions`, `Invoice open · INV-0891` `144.00`, `Credited` `(24.00)`, `Owes` `120.00`, `Oldest due` `8 Dec 2026`, `Invoices open` `1 · INV-0891` |
| Payment card | `Payment · GH¢`: `Amount` `120.00`, `Method` `MoMo wallet`, `Wallet` `MTN MoMo 0244000001`, `Reference` `MM-4502`, `Received` `2 Dec 2026` |
| Effect card | `Debtors after` `1 customer · 96.00`; `Effect · 1200 down · 1110 up` `120.00`; note `Pays the oldest bill first`; note `Customers owing today · 2` |
| Actions | `Record · MM-4502` (primary) · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Draft vs posted state | yes (draft) | live `POST /payments` records immediately as append-only `PAY-0001` with `status: posted` and `receivedAt`/`receivedBy`; the draft screen itself is the UI slice | present (contract); draft form UI deferred |
| Customer and invoice facts | yes | `customerCode: C-001`, `customerName: Maame Serwaa Provisions`, `invoiceOpenMinor: 14400`, `creditedMinor: 2400`, `owesBeforeMinor: 12000`, `owesAfterMinor: 0`, `oldestDueDate: 2026-12-08`, `openInvoiceCount: 1`, `openInvoiceDocNos: ["INV-0891"]` | present |
| Payment card | yes | `paymentNo: PAY-0001`, `amountMinor: 12000`, `method: momo`, `accountCode: momo`, `accountName: MTN MoMo`, `accountMsisdn: 024 400 0001` (the frame concatenates the msisdn), `reference: MM-4502`, `businessDate: 2026-12-02`; MoMo requires a reference and a MoMo account | present (contract); wallet display formatting is UI/W4-01 |
| Effect card | yes | `receivableEffectMinor: 12000`, `cashEffectMinor: 12000` (the full cash received; when a payment overpays, receivable effect is the applied portion and cash effect is the amount), `debtorsBeforeCount: 2`, `debtorsBeforeMinor: 21600`, `debtorsAfterCount: 1`, `debtorsAfterMinor: 9600`, `allocations: [{invoiceDocNo: INV-0891, appliedMinor: 12000}]`, `unappliedMinor: 0`; the oldest-due-first allocation loop runs across open invoices | present (W4-02); `1200`/`1110` chart account codes are W4-06; money is posted in the cash book against the named momo/cash account |
| Links | yes | `invoiceDocNos: ["INV-0891"]` and `creditNoteDocNos: ["CN-0001"]` link the invoice and credit note; `GET /sales/documents/INV-0891` lists `PAY-0001` in `payments[]` with outstanding `0` | present (contract); interactive links UI deferred |
| Checks | not shown as a card | `Check · 144.00 − 24.00 = 120.00`, `Check · 120.00 allocated + 0.00 unapplied = 120.00 paid`, `Check · 120.00 − 120.00 = 0.00`, `Check · 216.00 debtors − 120.00 = 96.00`; all hold | present (extra contract checks) |
| `Record · MM-4502` | yes | `POST /payments` requires `Receivables.Payments.Write` or the owner's `Close.DayClose.Write` bridge + CSRF; owner succeeds, supervisor is `403 Access · not permitted`; records `PAY-0001` | present (contract); button UI deferred |
| Permissions and refusals | no separate frame | anonymous `401 Session · signed out`; missing CSRF/wrong role `403 Access · not permitted`; malformed `400 Payment · unreadable`; invalid customer/amount/method/date/account/note/reference fields use `422 Payment · …`; missing payment `404 Payment · not found`; append-only triggers reject edits | present |

- **Missing:** draft form/UI controls and `Cancel` navigation (UI slice); chart
  account codes (`1200 down · 1110 up` is W4-06). The cash-book movement is now
  posted (W4-02), the full debtors register/ageing shows unapplied credit
  without netting it (W4-02), and statements/write-offs are live (W4-02). The
  live response records customer pre-payment facts and after-payment debtors so
  the oldest-first rule is provable.
- **Invented:** none. A payment is one append-only receipt document whose
  allocations point at existing invoices; it does not edit an invoice, net a
  credit note or create a second ledger.

## Rework this forced

- `SaleDocumentStore.RecordPayment` validates method (`cash`/`momo`), account
  kind and MoMo reference, snapshots open-invoice facts and customer/debtor
  before/after totals, allocates the oldest due invoice first, leaves any
  remainder unapplied and stores `PAY-0001` plus `payment_allocations`.
- `GetPayment`, `GetSaleDocument` and `GetCreditNote` cross-link the payment,
  invoice and credit note; snapshots make the payment document repeatable even
  after later postings.
- `node scripts/smoke-sale-documents.mjs` proves owner payment write, supervisor
  refusal, CSRF/malformed/missing-reference/wrong-account refusals, exact frame
  facts, `PAY-0001` allocation of 120.00 to `INV-0891`, debtors moving from 2 /
  216.00 to 1 / 96.00, and invoice/credit-note links and balances.
- **W4-02 update:** `SaleDocumentStore.RecordPayment` now validates the cash-book
  period through `CashBookStore.EnsurePostable` (locked period refuses `409
  Cash book · period locked`) and posts an append-only `money_movements` row
  `PAY-0001` with kind `receivable_payment` after the payment/allocations insert;
  `GetPayment` reports the full amount as `cashEffectMinor` while
  `receivableEffectMinor` is the applied portion. `node
  scripts/smoke-receivables.mjs` proves a 200.00 payment against 144.00 (applied
  144.00, unapplied 56.00) leaves the register showing the other debtor's 96.00
  without netting the 56.00 credit, and proves the day's cash-book row and
  `PAY-0001` movement.
