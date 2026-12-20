# Tax filings · PAYE and corporate — parity with `Tax filings · PAYE and corporate` (frame 10901)

**Frames:** `Tax filings · PAYE and corporate` (frame 10901; `designs/renders/tax-filings-paye-corporate.png`)

**Project:** Chiga · **Slice:** R-50 (go-live queue) · **Scope:** accountant Tax
screen for the PAYE return drawn from the period's payroll runs, the corporate
tax return drawn from the year's profit, the filed returns, and the two filing
cards.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10901 — score 100, 0 findings; PNG
`designs/renders/tax-filings-paye-corporate.png` (2896 × 3360, scale 2; frame
1448 × 1680) exported and inspected 2026-12-20 (three stats, the PAYE and
corporate return cards, the PAYE and corporate filings tables, the lock note
and the two filing cards).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`; accountant rail.
**Worker evidence:** `GET/POST /api/v1/tenants/:tenant/tax-breadth/paye`,
`GET/POST /api/v1/tenants/:tenant/tax-breadth/corporate`,
`GET /api/v1/tenants/:tenant/tax-breadth/filings` in
`src/Chiga.Worker/Worker.cs` → `HandleTaxBreadthAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `TaxBreadthStore`; unit coverage in
`tests/Chiga.Tests/TaxBreadthTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderTaxFilings`) and the accountant
`Tax` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Tax filings draw PAYE from the payroll runs and corporate tax from profit, then
file and lock both returns` — posts a December payroll run with a PAYE
deduction, reads the PAYE return (`120.00` withheld on `1,000.00` gross), files
`PAYE-0001`, reads the corporate return at `25%` (`−1,075.00` taxable,
`0.00` tax: the year has the payroll expense and no revenue yet), files
`CIT-0001`, and checks the duplicates
`Payroll tax · already filed` and `Corporate tax · already filed` plus the
filed-rate lock.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Tax filings` |
| Subtitle | `Accountant · PAYE from payroll · corporate tax from profit · filings` |
| Chip | `1 PAYE period · 1 corporate year` |
| Rail | Accountant: Money `Cash book`, `Returnables`, `Debtors`, `Payables`, `Utilities`, `Day close`, `Period close` · Books `Reports`, `Management reports`, `Ledger`, `Trial balance`, `Audit trail`, `Statements`, `Rider variance`, `Finance` · Tax `Tax return`, `Tax register`, `Tax filings` (active) · Read only `Settlement` · `Not in this role · production · QA actions` |
| Stats | `PAYE tax withheld` `120.00` (`2026-12 · 1 run · gross 1,000.00`) · `Corporate tax` `481.25` (`2026 · 25% · taxable 1,925.00`) · `Filings` `2` (`1 PAYE · 1 corporate`) |
| PAYE return | `PAYE return · 2026-12`: `Period` `1 Dec 2026 – 31 Dec 2026`; `Gross` `1,000.00`; `Tax withheld` `120.00`; `Deductions` `120.00`; `Employer cost` `75.00`; `Runs` `1`; `Filing` `PAYE-0001 · filed` |
| Corporate tax return | `Corporate tax · 2026`: `Period` `1 Jan 2026 – 31 Dec 2026`; `Revenue` `3,000.00`; `Expenses` `1,075.00`; `Taxable profit` `1,925.00`; `Rate` `25%`; `Tax` `481.25`; `Filing` `CIT-0001 · filed`; `Note` `annual return` |
| PAYE filings | Caption `PAYE filings · 1 filing`; columns `Filing`, `Period`, `Gross`, `Tax withheld`, `Filed by`, `Filed at`; row `PAYE-0001 · 2026-12 · 1,000.00 · 120.00 · Comfort Boateng · 31 Dec 2026`; footer `1 filing` · `1,000.00` · `120.00` |
| Corporate filings | Caption `Corporate filings · 1 filing`; columns `Filing`, `Year`, `Revenue`, `Expenses`, `Taxable`, `Rate`, `Tax`, `Note`; row `CIT-0001 · 2026 · 3,000.00 · 1,075.00 · 1,925.00 · 25% · 481.25 · annual return`; footer `1 filing` · `3,000.00` · `1,075.00` · `1,925.00` · `481.25` |
| Lock note | `PAYE comes from the posted payroll runs of the period; corporate tax comes from the year's profit — a filed return is locked` |
| File PAYE card | `File PAYE`; field `Period key`; action `File PAYE` |
| File corporate tax card | `File corporate tax`; fields `Year`, `Rate (bps)`, `Note`; action `File corporate tax` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Tax filings`; the screen subtitle line is `Tax filings · PAYE and corporate` | present |
| Chip `1 PAYE period · 1 corporate year` | yes | one PAYE period key and one corporate year derived from the screen's period and year (the current month and year, both filed) | present |
| Rail item | yes | `Tax filings` is the third accountant `Tax` item, after `Tax register` (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`); withheld note unchanged | present |
| `PAYE tax withheld` stat | yes | `PayrollTaxReturnResponse.taxWithheldMinor` with note `{periodKey} · {runCount} run(s) · gross {grossMinor}` | present |
| `Corporate tax` stat | yes | `CorporateTaxReturnResponse.taxMinor` with note `{year} · {rateLabel} · taxable {taxableProfitMinor}` | present |
| `Filings` stat | yes | `payeFilings.length + corporateFilings.length` with note `{n} PAYE · {n} corporate` | present |
| PAYE return — `Period`, `Gross`, `Tax withheld`, `Deductions`, `Employer cost`, `Runs` | yes | `periodStart`–`periodEnd` through `dateLabel`, `grossMinor`, `taxWithheldMinor`, `deductionMinor`, `employerCostMinor`, `runCount` | present |
| PAYE return — `Filing` | yes | `filed ? `${filingNo} · filed` : 'Not filed'` (`PAYE-0001 · filed`) | present |
| Corporate return — `Period`, `Revenue`, `Expenses`, `Taxable profit` | yes | `periodStart`–`periodEnd`, `revenueMinor`, `expensesMinor`, `taxableProfitMinor` | present |
| Corporate return — `Rate`, `Tax`, `Filing`, `Note` | yes | `rateLabel` (`25%` from `taxRateBps`), `taxMinor`, `filed ? `${filingNo} · filed` : 'Not filed'`, `note ?? '—'` | present |
| PAYE filings table | yes | `payeFilings[]`: `filingNo`, `periodKey`, `grossMinor`, `taxWithheldMinor`, `filedBy`, `filedAt` through `dateLabel`; footer `{n} filing(s)` and the two sums | present |
| Corporate filings table | yes | `corporateFilings[]`: `filingNo`, `year`, `revenueMinor`, `expensesMinor`, `taxableProfitMinor`, `taxRateBps` as a percent, `taxMinor`, `note ?? '—'`; footer `{n} filing(s)` and the three sums and tax | present |
| Lock note | yes | `TaxBreadthStore.GetCorporate` returns the filed record's revenue, expenses, taxable profit, rate and tax once `filed`, and `FileCorporate` / `FilePaye` refuse a second filing; `TaxBreadthTests` asserts the filed rate wins over a later request rate | present |
| `File PAYE` card | yes | period key → `POST /tax-breadth/paye?period=…`; `PayrollTaxFilingResponse` feeds the PAYE filings table | present |
| `File corporate tax` card | yes | `CorporateTaxFilingRequest`: `year`, `taxRateBps`, `note` → `POST /tax-breadth/corporate` | present |
| Refusals | yes | `Payroll tax · already filed` (409), `Payroll tax · no payroll runs` (422), `Payroll tax · period invalid` (422), `Payroll tax · actor required`; `Corporate tax · unreadable` (400), `Corporate tax · rate invalid` (422), `Corporate tax · already filed` (409), `Corporate tax · year invalid` (422); `Tax return · not found` (404); all render in the feedback banner | present |
| Empty states | yes | `Not filed` in place of a filing number, `No PAYE filings`, `No corporate filings`; a filed return still renders the file card (the refusal explains why) | present |
| Permissions and CSRF | yes | `Reporting.TaxReturn.Read` on every GET, `Reporting.TaxReturn.File` on both POSTs and the `X-CSRF-Token` header on mutations; the two filing cards render only with the file grant | present |

- **Missing:** none at R-50 scope; the live screen draws every section, column,
  field and action on frame 10901.
- **Invented:** none literal. Three live states are derived from the contract
  rather than drawn on the frame: the empty register (`0` counts, `Not filed`,
  `—` note), plural notes (`{n} filings`), and the period / year defaults (the
  screen's business date's month and year). The frame's fixture is the end state
  of `TaxBreadthTests`: PAYE `2026-12` and corporate `2026` both filed. Before a
  filing the corporate return is queried without a rate and the store answers
  `0%` / `0.00` tax; the rate on the frame (`25%`) is the filed record's.
- **Deductions:** `PayrollTaxReturnResponse.deductionMinor` equals the run's
  total deductions; `taxWithheldMinor` is the `PAYE`-coded deduction only (both
  `120.00` in the fixture because PAYE is the only deduction line).

## Rework this forced

- Adding `Tax filings` to the accountant `Tax` group moves the accountant rail
  one row: ten rail-driven accountant frames grew 1024 → 1064 and were
  re-exported at 2896 × 2128, and two frames whose content sat just under the
  rail (`36 Day close · blocked` 1060 → 1064, `39 Tax return · December 2026`
  1028 → 1064) grew with it. All 135 frames were re-audited and the 119 parity
  records citing frame ids were re-synced.
- The screen sits on the accountant rail because both filing routes check
  `Reporting.TaxReturn.File`, which only the accountant role seed holds; the
  frame is inserted after `screen_taxregister` in the build order, matching its
  rail rank 16 on `04 Accountant`.
- `00-map.md`, `returnables-customer-deposits.md` and
  `finance-recurring-assets-loans.md` now quote the accountant `Tax` rail with
  `Tax filings` after `Tax register`.
