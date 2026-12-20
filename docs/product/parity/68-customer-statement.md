# 68 Customer statement · Maame Serwaa — parity with `68 Customer statement · Maame Serwaa` (frame 12212)

**Frames:** `68 Customer statement · Maame Serwaa` (frame 12212; `designs/renders/68.png`)

**Project:** Chiga · **Slice:** W4-02 · **Scope:** design-slice plus the live
customer statement read contract (period opening/closing, invoiced/paid/
credited/written-off lines, aging, payment instruction, prepared-by and footer).
Interactive report controls/print are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11157 (page `06 Documents`); PNG `designs/renders/68.png` (2432 × 2320,
scale 2; frame 1216 × 1160) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/receivables/customers/:code/statement?from=…&to=…`
backed by `src/Chiga.Core/ReceivablesStore.cs`; smoke
`node scripts/smoke-receivables.mjs`; tests
`ReceivablesTests.Fixture_Debtors_Register_And_Statement_Tie_To_Posted_Invoices`
and `ReceivablesTests.Write_Off_Reduces_Receivables_Without_Cash_And_Refuses_Over_Write_Off`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Masthead | `Adom Nsuo Pure Water` · `Sachet water · Ashaiman · GH¢` · `STATEMENT OF ACCOUNT` · `1 Dec – 13 Dec 2026` · `As of 13 Dec 2026 · page 1 of 1` |
| Control strip | `Period` `1 Dec – 13 Dec 2026`; `Customer` `C-001 · Maame Serwaa`; `Terms` `Net 7`; `Currency` `GH¢` |
| Account | `Customer` `Maame Serwaa Provisions`; `Code` `C-001`; `Route` `ASH-01 Ashaiman`; `Terms` `Net 7`; `Limit` `200.00`; `Available` `56.00` |
| Summary | `Statement summary · GH¢`: `Opening` `0.00`; `Invoiced` `144.00`; `Paid` `0.00`; `Credited` `0.00`; `Credit balance` `0.00`; `Closing` `144.00` |
| Invoices | Columns `Invoice`, `Date`, `Due`, `Invoiced`, `Paid`, `Credited`, `Outstanding`; row `INV-0891` `1 Dec 2026` `8 Dec 2026` `144.00` `0.00` `0.00` `144.00`; foot `1 invoice` `144.00` `0.00` `0.00` `144.00` |
| Aging | Columns `Receivable`, `Current`, `1–30`, `31–60`, `61–90`, `90+`, `Total`; row `Outstanding` `0.00` `144.00` `0.00` `0.00` `0.00` `144.00`; note `Current = not yet due · other columns = days past due` |
| Payment and preparer | `MTN MoMo · merchant 0244000001`; `Quote the invoice number`; `Prepared by` `Comfort Boateng · 13 Dec 2026`; `Aging from due date · reprints from posted documents` |
| Footer | `NsuoSika · Adom Nsuo Pure Water`; `Statement · C-001 · page 1 of 1` |

## Verdict

| Section / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Period, customer and terms | yes | `documentType: Statement of account`, `customerCode: C-001`, `customerName: Maame Serwaa Provisions`, `periodLabel: 1 Dec – 13 Dec 2026`, `asOfLabel: As of 13 Dec 2026 · page 1 of 1`, `termsLabel: Net 7`, `currencyMark: GH¢`, `limitMinor: 20000`, `availableMinor: 5600`, `routeName: ASH-01 Ashaiman` | present; `available = max(0, limit − closing)` |
| Summary identity | yes | `openingMinor: 0`, `invoicedMinor: 14400`, `paidMinor: 0`, `creditedMinor: 0`, `writtenOffMinor: 0`, `creditBalanceMinor: 0`, `closingMinor: 14400`; checks prove `opening + invoiced − paid − credited − written off = closing` and `closing = aging total` | present; `writtenOffMinor` is an additive contract field (no write-off in this frame) |
| Invoice row | yes | `invoices[]`: `INV-0891`, `dateLabel: 1 Dec 2026`, `dueLabel: 8 Dec 2026`, `invoicedMinor: 14400`, `paidMinor: 0`, `creditedMinor: 0`, `writtenOffMinor: 0`, `outstandingMinor: 14400`; `invoiceCount: 1` | present; row includes write-off link fields for the write-off case |
| Aging row | yes | `aging`: `currentMinor: 0`, `days1To30Minor: 14400`, `days31To60Minor: 0`, `days61To90Minor: 0`, `over90Minor: 0`, `totalMinor: 14400` | present; as-of 13 Dec is 5 days past the 8 Dec due date, so 1–30 is correct |
| Payment instruction and footer | yes | `paymentTitle: MTN MoMo · merchant 0244000001`, `paymentHint: Quote the invoice number`, `preparedBy: Comfort Boateng · 13 Dec 2026`, `footerLeft: NsuoSika · Adom Nsuo Pure Water`, `footerRight: Statement · C-001 · page 1 of 1` | present; footer trading name comes from the effective `shop.name` setting, falling back to tenant meta |
| Unapplied credit is not netted | yes (`Credit balance 0.00`) | `creditBalanceMinor` sums unapplied payments up to `to`; it is shown separately and never reduces an invoice or `closingMinor`; after a 200.00 payment on 144.00, the statement shows paid 144.00, credit balance 56.00 and closing 0.00 | present; smoke proves the 56.00 credit balance while the debt register still shows the other debtor's 96.00 |
| Write-offs and credit notes | implied by `Credited` | period `creditedMinor`/`writtenOffMinor` and per-invoice lines derive from append-only credit notes and write-offs; `writeOffs[]` lists write-off documents and checks hold | present via W4-02 write-off contract; the frame shows the zero case |
| Permissions and refusals | no separate frame | `GET …/statement` requires `Reporting.Statements.Read` or `Receivables.Debtors.Read`; anonymous `401 Session · signed out`; supervisor `403 Access · not permitted`; unknown customer `404 Customer · not found`; bad period `422 Statement · period invalid` | present |

- **Missing:** interactive period/customer controls, print/export and navigation
  (UI slice); no content is invented on the statement.
- **Invented:** none. Opening, invoiced, paid, credited, written-off, credit
  balance and aging all derive from posted documents; nothing is stored as a
  mutable balance.

## Rework this forced

- **Frame correction:** the pre-W4-02 frame showed invoice `INV-ASH-01-04` and
  put `144.00` in `Current` while using an as-of date of 13 Dec 2026 and a due
  date of 8 Dec 2026. Five days past due belongs in `1–30`; the live invoice
  numbering is `INV-0891`. Frame 68 was corrected to `INV-0891` and
  `Current 0.00 / 1–30 144.00`, regenerated, re-audited and re-inspected
  2026-12-18; W4-02 design checks assert the identity and 1–30 aging.
- `ReceivablesStore.GetStatement` computes the period roll-forward from the
  transaction ledger, adds the write-off list and aging, resolves terms through
  `CreditTermsStore.GetInForce`, reads the MoMo merchant instruction from the
  named account and uses the shop trading name from settings/meta.
- `node scripts/smoke-receivables.mjs` proves the exact frame 68 facts before
  payment, then proves the paid/credit-balance/zero-closing statement and the
  Golden statement with credit note + write-off (closing `74.00`).
- Migration `0021 · receivables` adds the append-only `receivable_write_offs`
  table; schema health is `21 applied · 0 pending · 77 tables`.
