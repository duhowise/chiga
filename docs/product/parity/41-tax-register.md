# 41 Tax register — parity with `41 Tax register · December 2026` (frame 10519)

**Frames:** `41 Tax register · December 2026` (frame 10519; `designs/renders/41.png`)

**Project:** Chiga · **Slice:** W4-04 · **Scope:** design-slice plus the tax
register read contract: the posted document families behind the return and the
three tie checks. The interactive table and links are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 8143 (page `04 Accountant`); PNG `designs/renders/41.png` (2896 × 2128,
scale 2; frame 1448 × 1064) exported and inspected 2026-12-18. Frame `41` was
corrected from the earlier `455` cash-receipt count to `19` receipt documents
and `21` documents in the footer; the bags figure stays `455`.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/tax/register?period=` backed
by `src/Chiga.Core/TaxReturnStore.cs`; smoke `node scripts/smoke-tax.mjs`;
tests `TaxReturnTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Tax register · December 2026` · `Documents carrying tax · 1 Dec – 31 Dec 2026` · `Open · 1 Dec 2026` |
| Report bar | `Period` `1 Dec – 31 Dec 2026`; `Basis` `Documents as posted`; `Status` `Open · ties to the return` |
| Table | columns `Document`, `Range`, `Designation`, `Count`, `Bags`, `Base`, `VAT`, `NHIL`, `GETFund`, `Total tax`; rows `Sale receipts · cash` `SR-1201-*` `exempt` `19` `455` `0.00` (parts `0.00`); `Credit invoices` `INV-0891 · INV-0892` `exempt` `2` `20` `0.00` (parts `0.00`); foot `2 types` `21` `475` `0.00` (parts `0.00`) |
| Checks card | `Check · 455 + 20 bags = 475 sold` `475`; `Check · 5,460.00 + 240.00 = 5,700.00` `5,700.00`; `Check · register tax = return tax` `0.00` |
| Actions | `Open the return` → `39 Tax return · December 2026`; `Open the ledger` → `14 General ledger` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, period, basis and status | yes | `TaxRegisterResponse` returns `period`, `periodName`, `periodLabel: 1 Dec – 31 Dec 2026`, `basis: Documents as posted`, `statusLabel: Open · ties to the return`, `filed: false` until filed | present (contract) |
| Document families, count and range | yes | `families[]` derives one row per posted document family in the period: sale receipts (`SR-1201-*` — common prefix of 19 receipt numbers), credit invoices (`INV-0891 · INV-0892` — two stored invoice documents), with `designation`, `count`, `bags`, `valueMinor`, `taxableBaseMinor`, `parts[]` and `totalTaxMinor`; fixture totals are `2 types`, `21` documents, `475` bags, `5,700.00` | present; `smoke-tax.mjs` proves the corrected `19` receipt count and all family totals |
| Tax part columns | yes | each family returns ordered `parts[]` with name, posting key, percent and tax; the fixture's exempt rate parts are zero, so all part columns and totals are `0.00` | present; runtime keeps parts dynamic rather than compiling the frame's three column labels |
| Register checks | yes | `checks[]` returns the three frame labels with `Holds: true`: `455 + 20 bags = 475 sold` (`475`), `5,460.00 + 240.00 = 5,700.00` (`5,700.00`), and `register tax = return tax` (`0.00`); `tiesToReturn` compares the register total to the return output tax | present |
| `Open the return` | yes | links to `39 Tax return · December 2026`; the return endpoint exists | present (design); navigation UI deferred |
| `Open the ledger` | yes | links to `14 General ledger`; the design target exists and full ledger postings are W4-06 | present (design); UI/ledger slice deferred |
| Role, CSRF and refusals | no separate frame | reads require `Reporting.TaxReturn.Read`; anonymous `401 Session · signed out`; owner/supervisor/QA `403 Access · not permitted`; bad period `422 Tax return · period invalid` | present |

- **Missing (recorded, owning slice):** interactive links, row actions and
  ledger navigation (UI slice / W4-06 for the ledger surface).
- **Invented:** none. Document families are derived from posted sale documents;
  no receipt row is manufactured per bag or per day. Credit notes are included
  dynamically when present as a negative family, while the fixture period has
  none, so the frame's two families remain exact.
- **Divergences recorded:** frame 41's header chip `Open · 1 Dec 2026` is a
  design date snapshot; runtime exposes period and filing status. The cash
  family count is corrected from design's earlier `455` to the `19` posted
  receipt documents, with footer `21`; the bags figure remains `455` and the
  frame's check labels stay unchanged.

## Rework this forced

- `TaxReturnStore.DocumentRange` derives `SR-1201-*` from the common receipt
  prefix and joins two invoice numbers as `INV-0891 · INV-0892`.
- `ReceivablesStore.SeedFixture` seeds the 19 fixture receipts alongside the 2
  invoices so the register is computed from the same posted documents as the
  debtors and sale-document registers.
- Design check `tax register documents = receipts + invoices` now verifies
  `19 + 2 = 21` while the bag check remains `455 + 20 = 475 sold`.
