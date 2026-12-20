# 39 Tax return — parity with `39 Tax return · December 2026` (frame 10009)

**Frames:** `39 Tax return · December 2026` (frame 10009; `designs/renders/39.png`)

**Project:** Chiga · **Slice:** W4-04 · **Scope:** design-slice plus the tax
return read contract, configured ordered parts, input tax and filing lock. The
interactive screen and links are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7965 (page `04 Accountant`); PNG `designs/renders/39.png` (2896 × 2128,
scale 2; frame 1448 × 1028) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/tax/return?period=` and
`POST /api/v1/tenants/:tenant/tax/filings` backed by
`src/Chiga.Core/TaxReturnStore.cs`; `Reporting.TaxReturn.Read` /
`Reporting.TaxReturn.File`; fixture sale receipts and invoices seeded from
`operations.saleReceipts` and `operations.documents`; smoke
`node scripts/smoke-tax.mjs`; tests `TaxReturnTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Tax return · December 2026` · `Exempt supplies · one configured line` · `Open · day 1 of 31` |
| Report bar | `Period` `1 Dec – 31 Dec 2026`; `Basis` `Documents as posted`; `Status` `Open · not filed` |
| Table | columns `Line`, `Rate code`, `Designation`, `Value`, `Taxable base`, `VAT`, `NHIL`, `GETFund`, `Total tax`; row `Sachet · 500 ml` `SACHET-EXEMPT` `exempt` `5,700.00` `0.00` `0.00` `0.00` `0.00` `0.00`; foot `1 line` `5,700.00` `0.00` `0.00` `0.00` `0.00` `0.00` |
| Input card | `Input tax · GH¢`: `Charged on the period's bills` `0.00`; `Claimable` `0.00`; `Not claimable · exempt outputs` `0.00`; `Check 0.00 − 0.00 = 0.00` |
| Regime card | `Regime · one base, ordered parts`: `VAT · 2200` `15.0 %`; `NHIL · 2201` `2.5 %`; `GETFund · 2202` `2.5 %`; `Sum of parts` `20.0 %`; `Rate in force · sachet` `0.0 % · exempt` |
| Position card | `Position for the period · GH¢`: `Output tax · all parts` `0.00`; `Less claimable input` `(0.00)`; `Net payable` `0.00`; `Withholding tax withheld` `0.00`; `Filed` `no · period open` |
| Checks card | `Check · supplies 5,700.00 · taxable base 0.00` `0.00`; `Check · taxable base × the parts = output tax` `0.00`; `Check · register = return` `0.00` |
| Actions | `Open the tax register` → `41 Tax register · December 2026`; `Mark as filed` (disabled) |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, period, basis and status | yes | `TaxReturnResponse` returns `period: 2026-12`, `periodName: December 2026`, `periodLabel: 1 Dec – 31 Dec 2026`, `basis: Documents as posted`, `status: open`, `statusLabel: Open · not filed`, `subtitle: Exempt supplies · one configured line`; `statusLine` derives `Open · day N of 31` from the as-of day | present (contract); `statusLine` is date-derived, so the 1 Dec frame shows day 1 |
| Return row and totals | yes | `lines[]` carries `line`, `productLine`, `rateCode`, `designation`, `valueMinor`, `taxableBaseMinor`, `quantity`, `parts[]` and `totalTaxMinor`; fixture row is `Sachet · 500 ml`, `SACHET-EXEMPT`, `exempt`, `570,000` minor, base `0`, parts `0`; totals sum lines | present (contract); smoke fixture proves the frame row and foot exactly |
| Ordered tax parts, never blended | yes | `regime.parts` exposes configured part names, posting keys and percents in configured order; `lines[].parts[]` carries each part's own rounded `taxMinor` and its own base/quantity; `TaxRateStore.ComputeTaxMinor`-equivalent rounding is applied per part, not to a blended total | present; `TaxReturnTests` proves 15/2.5/2.5 on 10,100 minor gives 1,515 + 253 + 253 = 2,021, not a blended 2,020 |
| Input tax and position | yes | `input` returns `chargedMinor`, `claimableMinor`, `notClaimableMinor`, `billCount`, `checkLabel` and `holds`; input is the sum of `tax_minor` on supplier bills issued in the period, claimable only when a taxable supply exists; `position` returns output, claimable input, net payable, withholding and filed label | present; fixture period has no taxed bills, so all three figures are `0.00` and the check holds |
| Checks | yes | `checks[]` returns `Check · supplies 5,700.00 · taxable base 0.00`, `Check · taxable base × the parts = output tax` and `Check · register = return`, all `Holds: true` on the fixture period | present |
| `Open the tax register` | yes | links to `41 Tax register · December 2026`; the register endpoint exists | present (design); navigation UI deferred |
| `Mark as filed` | yes | `POST /tax/filings` (or `POST /tax/return/file`) requires `Reporting.TaxReturn.File` + CSRF; body `{ period, note? }`; returns `201 TaxFilingResponse`; a second filing for the period is refused `409 Tax return · already filed`; `tax_filings` is append-only and unique per `period_key` | present (contract); the frame's disabled control is the UI slice |
| Role, CSRF and refusals | no separate frame | read requires `Reporting.TaxReturn.Read`; write requires `Reporting.TaxReturn.File` + CSRF; anonymous `401 Session · signed out`; owner/supervisor/QA `403 Access · not permitted`; malformed `400 Tax return · unreadable`; bad period `422 Tax return · period invalid`; missing filing period `422 Tax return · period required` | present |

- **Missing (recorded, owning slice):** interactive row links/buttons and
  navigation (UI slice); the filed state's screens are future UI.
- **Invented:** none. The return is computed from posted sale receipts, credit
  invoices and credit notes plus supplier bills; there is no second ledger. A
  filing stores only the append-only snapshot and lock record.
- **Divergences recorded:** frame 39's header `Open · day 1 of 31` is a design
  date snapshot; runtime derives the day of the period from its clock. The
  frame's standard regime card (`VAT/NHIL/GETFund` 15/2.5/2.5) is configured
  tenant data, not compiled rates; the smoke configures a future standard rate
  and an exempt sachet rate so the dynamic parts re-add to `20.0 %` while the
  sachet line remains `0.0 % · exempt`. The frame's `Mark as filed` is drawn
  disabled; the contract exposes the filing action as a permission-gated POST.

## Rework this forced

- Migration `0023 · tax return` adds append-only `tax_filings` with one unique
  `period_key` per filed period and update/delete triggers (schema 23 / 83
  tables).
- `ReceivablesStore.SeedFixture` now seeds both `operations.saleReceipts` (19
  receipts) and `operations.documents` (2 credit invoices), so the register's
  document families match the fixture without inventing rows per receipt.
- `TaxReturnTests` and `smoke-tax.mjs` prove the exempt return, ordered parts,
  input identity, register tie and duplicate filing refusal.
