# Finance · recurring · assets · loans — parity with `Finance · recurring · assets · loans` (frame 10179)

**Frames:** `Finance · recurring · assets · loans` (frame 10179; `designs/renders/finance-recurring-assets-loans.png`)

**Project:** Chiga · **Slice:** R-49 (go-live queue) · **Scope:** accountant
Books screen for recurring templates and their posted occurrences, fixed
assets with depreciation, and loans with their instalment schedule.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10179 — score 100, 0 findings; PNG
`designs/renders/finance-recurring-assets-loans.png` (2896 × 5184, scale 2;
frame 1448 × 2592) exported and inspected 2026-12-20 (three stats, the four
tables with their footers, the no-auto-post note and the six posting cards).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`; accountant rail.
**Worker evidence:** `GET/POST /api/v1/tenants/:tenant/recurring`,
`POST /api/v1/tenants/:tenant/recurring/:templateNo/post`,
`GET/POST /api/v1/tenants/:tenant/fixed-assets`,
`POST /api/v1/tenants/:tenant/fixed-assets/depreciation`,
`GET/POST /api/v1/tenants/:tenant/loans`,
`POST /api/v1/tenants/:tenant/loans/:loanNo/payments` in
`src/Chiga.Worker/Worker.cs` → `HandleRecurringAsync`, `HandleFixedAssetsAsync`,
`HandleLoansAsync` in `src/Chiga.Worker/TenantDurableObject.cs` →
`FinanceStore`; unit coverage in `tests/Chiga.Tests/FinanceTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderFinance`) and the accountant
`Books` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Finance raises a recurring rent, registers an asset, posts depreciation and
pays the first loan instalment` — posts a recurring occurrence (`RECB-0001`,
next due pushed a month), registers `FA-0001` and posts December depreciation,
raises `LN-0001` and pays instalment 1 (`Repaying`, `500.00` outstanding), and
checks the refusals `Recurring · already posted`,
`Depreciation · already posted` and `Loan · installment already paid`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Finance` |
| Subtitle | `Accountant · recurring templates · fixed assets · loans` |
| Chip | `1 template · 1 asset · 1 loan` |
| Rail | Accountant: Money `Cash book`, `Returnables`, `Debtors`, `Payables`, `Utilities`, `Day close`, `Period close` · Books `Reports`, `Management reports`, `Ledger`, `Trial balance`, `Audit trail`, `Statements`, `Rider variance`, `Finance` (active) · Tax `Tax return`, `Tax register`, `Tax filings` · Read only `Settlement` · `Not in this role · production · QA actions` |
| Stats | `Recurring` `1` (`1 active · 200.00 monthly`) · `Fixed assets` `1` (`cost 1,200.00 · net 1,100.00`) · `Loans` `1` (`outstanding 500.00`) |
| Recurring | Caption `Recurring templates · 1 template`; columns `Template`, `Name`, `Category`, `Supplier`, `Expected`, `Frequency`, `Next due`, `State`, `Last bill`; row `REC-0001 · Shop rent · rent · SUP-RENT · 200.00 · Monthly · 5 Jan 2027 · Active · RECB-0001`; footer `1 template` · `200.00` · `1 active` |
| Fixed assets | Caption `Fixed assets · 1 asset`; columns `Asset`, `Name`, `Category`, `Acquired`, `Cost`, `Life`, `Monthly`, `Accumulated`, `Net book`, `Status`; row `FA-0001 · Sealing machine #3 · machinery · 2 Dec 2026 · 1,200.00 · 12 · 100.00 · 100.00 · 1,100.00 · Active`; footer `1 asset` · `1,200.00` · `100.00` · `1,100.00` |
| Loans | Caption `Loans · 1 loan`; columns `Loan`, `Lender`, `Principal`, `Rate`, `Term`, `Start`, `Outstanding`, `Status`; row `LN-0001 · Ghana SME Bank · 1,000.00 · 12.00% · 2 · 1 Dec 2026 · 500.00 · Repaying`; footer `1 loan` · `1,000.00` · `500.00` · `1 repaying` |
| Schedule | Caption `Schedule · LN-0001`; columns `Installment`, `Due`, `Principal`, `Interest`, `Total`, `State`; rows `1 · 1 Jan 2027 · 500.00 · 10.00 · 510.00 · Paid`, `2 · 1 Feb 2027 · 500.00 · 5.00 · 505.00 · Due`; footer `2 installments` · `1,000.00` · `15.00` · `1,015.00` · `1 paid` |
| No-auto-post note | `Templates never auto-post: an occurrence posts a supplier bill only when it is recorded` |
| Raise recurring template card | `Raise recurring template`; fields `Name`, `Category`, `Supplier code`, `Account ref`, `Expected`, `Frequency` (select), `Next due`, `Evidence`; action `Raise template` |
| Post occurrence card | `Post occurrence`; fields `Template` (select), `Business date`, `Actual`, `Evidence`; action `Post occurrence` |
| Register fixed asset card | `Register fixed asset`; fields `Acquisition date`, `Name`, `Category`, `Cost`, `Residual`, `Useful life months`, `Account code`, `Evidence`; action `Register asset` |
| Post depreciation card | `Post depreciation`; fields `Period key`, `Business date`, `Evidence`; action `Post depreciation` |
| Raise loan card | `Raise loan`; fields `Lender`, `Principal`, `Annual rate (bps)`, `Term months`, `Start date`, `Account code`, `Evidence`; action `Raise loan` |
| Pay installment card | `Pay installment`; fields `Loan` (select), `Installment`, `Business date`, `Account code`, `Evidence`; action `Pay installment` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Finance`; the screen subtitle line is `Finance · recurring · assets · loans` | present |
| Chip `1 template · 1 asset · 1 loan` | yes | `RecurringTemplateListResponse.total`, `FixedAssetListResponse.total`, `LoanListResponse.total` | present |
| Rail item | yes | `Finance` is the seventh accountant `Books` item, after `Rider variance` (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`); withheld note unchanged | present |
| `Recurring` stat | yes | `total` with note `{n} active · {sum} monthly` from `active` and the templates' `expectedMinor` | present |
| `Fixed assets` stat | yes | `total` with note `cost {costMinor} · net {netBookValueMinor}` | present |
| `Loans` stat | yes | `total` with note `outstanding {outstandingPrincipalMinor}` | present |
| Recurring — `Template`, `Name`, `Category`, `Supplier` | yes | `templateNo` (`REC-0001`), `name`, `category`, `supplierCode` | present |
| Recurring — `Expected`, `Frequency`, `Next due`, `State`, `Last bill` | yes | `expectedMinor`, `frequency` `weekly` / `monthly` / `quarterly` / `annual` rendered capitalised, `nextDue` through `dateLabel`, `state` rendered `Active`, `lastBillDocNo` (`—` when unset); footer sums `expectedMinor` and counts active | present |
| Fixed assets — `Asset`, `Name`, `Category`, `Acquired`, `Cost`, `Life` | yes | `assetNo` (`FA-0001`), `name`, `category`, `acquisitionDate`, `costMinor`, `usefulLifeMonths` | present |
| Fixed assets — `Monthly`, `Accumulated`, `Net book`, `Status` | yes | `monthlyDepreciationMinor`, `accumulatedDepreciationMinor`, `netBookValueMinor`, `status` `active` / `depreciated` rendered `Active` / `Depreciated`; footer sums cost, accumulated and net book | present |
| Loans — `Loan`, `Lender`, `Principal`, `Rate`, `Term`, `Start` | yes | `loanNo` (`LN-0001`), `lenderName`, `principalMinor`, `annualRateBps` rendered as a percent (`12.00%`), `termMonths`, `startDate` | present |
| Loans — `Outstanding`, `Status` | yes | `outstandingPrincipalMinor`, `status` `active` / `repaying` / `settled` rendered `Active` / `Repaying` / `Settled`; footer sums principal and outstanding and counts repaying | present |
| Schedule — `Installment`, `Due`, `Principal`, `Interest`, `Total`, `State` | yes | the first loan's `schedule[]`: `installmentNo`, `dueDate`, `principalMinor`, `interestMinor`, `totalMinor`, `state` `due` / `paid` rendered `Due` / `Paid`; footer `{n} installments` and the three sums and `{n} paid` | present |
| No-auto-post note | yes | `FinanceTests`: a created template leaves `payables_supplier_bills` at 0; the occurrence posts `RECB-0001` only when recorded, and the duplicate is refused `409 Recurring · already posted` | present |
| `Raise recurring template` card | yes | `RecurringTemplateCreateRequest`: `name`, `category`, `supplierCode`, `accountRef`, `expectedMinor`, `frequency`, `nextDue`, `evidence` → `POST /recurring` | present |
| `Post occurrence` card | yes | `RecurringOccurrenceRequest`: `businessDate`, `actualMinor`, `evidence` on the selected template → `POST /recurring/:templateNo/post` (`RECB-0001`, `nextDue` pushed by frequency) | present |
| `Register fixed asset` card | yes | `FixedAssetCreateRequest`: `acquisitionDate`, `name`, `category`, `costMinor`, `residualMinor`, `usefulLifeMonths`, `accountCode`, `evidence` → `POST /fixed-assets` | present |
| `Post depreciation` card | yes | `DepreciationPostRequest`: `periodKey`, `businessDate`, `evidence` → `POST /fixed-assets/depreciation`; the rows accumulate into each asset's `accumulatedDepreciationMinor` / `netBookValueMinor`; duplicate refused `409 Depreciation · already posted` | present |
| `Raise loan` card | yes | `LoanCreateRequest`: `lenderName`, `principalMinor`, `annualRateBps`, `termMonths`, `startDate`, `accountCode`, `evidence` → `POST /loans` (`LN-0001`, schedule built from the stored `annualRateBps`) | present |
| `Pay installment` card | yes | `LoanPaymentRequest`: `installmentNo`, `businessDate`, `accountCode`, `evidence` on the selected loan → `POST /loans/:loanNo/payments`; the response `movementNo` is the cash movement, `outstandingPrincipalMinor` and `status` follow | present |
| Refusals | yes | `Recurring · unreadable`, `name required`, `category required`, `supplier required`, `expected amount required`, `frequency invalid`, `template exists` (409), `next due invalid`, `evidence required`, `not found` (404), `template paused` (409), `already posted` (409), `amount required`; `Fixed asset · unreadable`, `acquisition date invalid`, `name required`, `category required`, `cost required`, `residual invalid`, `useful life invalid`, `evidence required`, `account not found`; `Depreciation · unreadable`, `period closed` (409), `period invalid`, `already posted` (409); `Loan · unreadable`, `start date invalid`, `lender required`, `principal required`, `rate invalid`, `term invalid`, `evidence required`, `account not found`, `installment required`, `not found` (404), `installment not found` (422), `installment already paid` (409), `installment out of order` (409); all render in the feedback banner | present |
| Empty states | yes | `No recurring templates`, `No fixed assets`, `No loans`, `No schedule yet`; `Post occurrence` / `Pay installment` render only when a template / loan exists | present |
| Permissions and CSRF | yes | `Cash.CashBook.Read` on every GET, `Cash.CashBook.Write` on every POST and the `X-CSRF-Token` header on mutations; the six cards render only with the write grant | present |

- **Missing:** none at R-49 scope; the live screen draws every section, column,
  field and action on frame 10179.
- **Invented:** none literal. Four live states are derived from the contract
  rather than drawn on the frame: the empty register (`0` counts, `—` dates),
  plural notes (`{n} templates`, `{n} installments`), the `Post occurrence` and
  `Pay installment` cards rendering only when a template or loan exists, and
  `DepreciationPostResponse.rows` (the frame shows the posted totals through
  the assets table's `Accumulated` and `Net book` columns rather than a
  depreciation-row table). The frame's fixture is the end state of
  `FinanceTests`: one occurrence posted, one depreciation period posted, the
  first loan instalment paid.
- **Rate on the frame:** `annualRateBps` 1200 is drawn as `12.00%`; the live
  screen does the same (`bps / 100` with two places).

## Rework this forced

- Adding `Finance` to the accountant `Books` group moves the accountant rail
  one row: the ten rail-driven accountant frames (`10`, `14`, `16`, `17`, `19`,
  `41`, `51`, `56`, `67`, `116`) grew 984 → 1024 and were re-exported at
  2896 × 2048; their parity records follow the new dimensions and frame ids.
  All 134 frames were re-audited and the 117 parity records citing frame ids
  were re-synced (132 ids shifted after `01 Owner money view`).
- The screen sits on the accountant rail because every finance write route
  checks `Cash.CashBook.Write`, which the accountant role seed holds and the
  owner does not; the frame is inserted after `screen_variance` in the build
  order, matching its rail rank 13 on `04 Accountant`.
- `00-map.md` and `returnables-customer-deposits.md` now quote the accountant
  `Books` rail with `Finance` after `Rider variance`.
