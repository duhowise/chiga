# 45 Credit note — parity with `45 Credit note · CN-0001` (frame 10063)

**Frames:** `45 Credit note · CN-0001` (frame 10063; `designs/renders/45.png`)

**Project:** Chiga · **Slice:** W3-05, extended W4-02 · **Scope:** design-slice
plus live append-only credit note posting against a posted invoice, with
invoice, payment, write-off and debtor links. Interactive form/navigation is
the UI slice; the full debtors register, statements and write-offs are W4-02.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
`45 Credit note · CN-0001` (page `06 Documents`); PNG
`designs/renders/45.png` (2432 × 1336, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST`/`GET /api/v1/tenants/:tenant/credit-notes` backed by
`src/Chiga.Core/SaleDocumentStore.cs`; smoke
`node scripts/smoke-sale-documents.mjs`; tests `SaleDocumentTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Credit note · CN-0001` · `Maame Serwaa Provisions · against INV-0891 · 2 December 2026` · chip `Posted 09:40 · 2 December 2026` |
| Banner | `Posted` · `Comfort Boateng · office device · 1200 down` |
| Credit card | `Credit · GH¢`: `Customer` `Maame Serwaa Provisions`, `Against · INV-0891` `144.00`, `Credit · 2 bags` `24.00`, `Discount` `0.00`, `Credit note total` `24.00`, `Invoice left open` `120.00` |
| Money card | `Money · GH¢`: `1200 receivables` `(24.00)`, `Sales · returned` `24.00`, `Receivables after` `120.00`, `Cash moved` `0.00`, `Debtors after · 1 customer` `96.00` |
| Checks | `Check · 144.00 − 24.00 = 120.00` `120.00`; `Check · 2 bags × 12.00` `24.00`; `Check · payment due = 120.00` `120.00` |
| Actions | `Open the invoice · INV-0891` · `Record the payment · 120.00` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Document head and posting | yes | `docNo: CN-0001`, `status: posted`, `businessDate: 2026-12-02`, `postedBy: Comfort Boateng` from the session actor, customer snapshot `Maame Serwaa Provisions`, `invoiceDocNo: INV-0891` | present (contract); `postedAt` is the live clock, frame's time is illustrative |
| Credit card | yes | `invoiceInvoicedMinor: 14400`, `bags: 2`, `unitPriceMinor: 1200`, `creditMinor: 2400`, `discountMinor: 0`, `taxMinor: 0`, `creditNoteTotalMinor: 2400`, `invoiceLeftOpenMinor: 12000`, `creditBalanceMinor: 12000`, `paymentDueMinor: 12000` | present |
| Money card | yes | `receivableAccount: Receivables` (frame's `1200` chart prefix is W4-06), `revenueAccount: Sales · returned`, `receivablesAfterMinor: 12000`, `cashMovedMinor: 0`, `otherDebtorsCount: 1`, `otherDebtorsMinor: 9600` (the other debtor after this customer settles; `openDebtorsCount: 2` and `openDebtorsMinor: 21600` expose the actual post-note position) | present (contract); `1200` chart prefix is W4-06 and `Debtors after` is the other-debtor view |
| Checks | yes | `Check · 144.00 − 24.00 = 120.00`, `Check · 2 bags × 12.00 = 24.00`, `Check · payment due = 120.00`; all hold; after `PAY-0001` the payment-due and left-open fields move to `0.00` while the credit balance remains `120.00` | present |
| `Open the invoice · INV-0891` | yes | `invoiceDocNo: INV-0891` and `GET /sales/documents/INV-0891` are readable | present (contract); UI navigation deferred |
| `Record the payment · 120.00` | yes | `paymentDueMinor: 12000`, `paymentDocNos[]` links posted payments; `POST /payments` records the oldest-first payment and the credit note read updates to `paymentDocNos: ["PAY-0001"]` and left open `0.00` after payment | present (contract); interactive form UI deferred |
| Permissions and refusals | no separate frame | `POST /credit-notes` requires `Receivables.CreditNotes.Write` + CSRF (accountant; owner refused `403 Access · not permitted`); anonymous `401 Session · signed out`; malformed `400 Credit note · unreadable`; unknown invoice `404 Invoice · not found`; missing invoice `422 Credit note · invoice required`; bags invalid `422 Credit note · bags invalid`; bags exceed `422 Credit note · bags exceed`; amount exceeds `422 Credit note · exceeds invoice`; bad date `422 Credit note · date invalid`; append-only triggers reject update/delete | present |

- **Missing:** chart account code prefix `1200` (W4-06); interactive form and
  links (UI slice). The full debtors register/ageing and write-offs are live
  in W4-02. The
  frame's `Debtors after · 1 customer` labels the other debtor remaining after
  Maame clears; the live response exposes both the other-debtor figure
  (`otherDebtors*` = 1 / 96.00) and the actual open-debtor figures
  (`openDebtors*` = 2 / 216.00 before payment) so no figure is hidden.
- **Invented:** none. A credit note is a new append-only document that reduces
  the invoice's outstanding balance; it never edits the invoice, moves cash, or
  creates a second ledger.

## Rework this forced

- `SaleDocumentStore.PostCreditNote` requires one posted credit invoice, derives
  `amount = bags × invoice unit price`, validates bag and outstanding limits,
  allocates the next `CN-0001` number and writes an append-only credit note
  with customer, invoice, bags, price and reason/note snapshot.
- `GetCreditNote` derives the credit balance, invoice left open, payment due,
  customer receivables and other-debtor figures from the invoice, credit notes
  and payment allocations; `GetSaleDocument("INV-0891")` exposes the note under
  `creditNotes[]`.
- `node scripts/smoke-sale-documents.mjs` posts `CN-0001` for 2 bags against
  `INV-0891`, proves every frame check and the zero cash movement, proves
  owner/CSRF/malformed refusals, then proves `PAY-0001` links back and closes
  the note's payment-due figure to `0.00`.
- **W4-02 update:** credit notes now subtract append-only write-offs in the
  outstanding balance and validation (`SaleDocumentStore.PostCreditNote`,
  `GetCreditNote`, `GetSaleDocument`), and invoices expose `writeOffs[]` links.
  `node scripts/smoke-receivables.mjs` proves `CN-0001` (1 bag = 12.00) on
  `INV-0892`, then write-off `WO-0001` (10.00), leaving `74.00` outstanding and
  the Golden statement closing `74.00` with credited `12.00` and written off
  `10.00`.
