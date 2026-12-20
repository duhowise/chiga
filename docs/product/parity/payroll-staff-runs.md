# Payroll · staff and runs — parity with `Payroll · staff and runs` (frame 17084)

**Frames:** `Payroll · staff and runs` (frame 17084; `designs/renders/payroll-staff-runs.png`)

**Project:** Chiga · **Slice:** R-44 (go-live queue) · **Scope:** owner Staff
screen for the staff register, advances outstanding, posted payroll runs and
the three posting cards (employee, advance, run).

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 17084 — score 100, 0 findings; PNG `designs/renders/payroll-staff-runs.png`
(2896 × 3632, scale 2; frame 1448 × 1816) exported and inspected 2026-12-20
(three stats, staff table, advances table, runs table, three posting cards
with the run line editor).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`; owner rail group `Staff`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/payroll`,
`GET/POST /payroll/employees`, `GET/POST /payroll/advances`,
`GET/POST /payroll/runs`, `GET /payroll/runs/:runNo` in
`src/Chiga.Worker/Worker.cs` → `HandlePayrollAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `PayrollStore`; unit coverage in
`tests/Chiga.Tests/PayrollTests.cs`; runtime smoke `scripts/smoke-payroll.mjs`;
UI in `src/Chiga.Worker/public/screens.js` (`renderPayroll`) and the owner
`Staff` rail group in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Payroll adds staff, pays an advance, posts a two-line run and refuses a
duplicate period` — signs in, reads the empty screen, adds two employees,
records an advance, posts a two-line run from the line editor, reads the run
totals, observes a `Payroll · already posted` refusal in `.screen-feedback`,
and is included in the axe sweep (`product-ui.spec.mjs`).

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Payroll` |
| Subtitle | `Owner · staff register · advances · posted runs` |
| Chip | `2 staff · 1 run posted` |
| Rail | Owner: Money `Overview`, `Approvals`, `Debtors`, `Cash book`, `Statement imports`, `Day close`, `Reports` · Operations `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books `Statements`, `Stock`, `Rider variance` · Setup `Product lines`, `Price list`, `Pricing guardrails`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles`, `Opening balances` · Staff `Payroll` (active) · `Not in this role · ledger reports · accountant` |
| Stats | `Staff on payroll` `2` (`1 daily · 1 monthly`) · `Advances outstanding` `50.00` (`1 advance · ADV-0001`) · `Net paid` `820.00` (`1 run · 2026-12`) |
| Staff table | Columns `Code`, `Name`, `Pay basis`, `Rate`, `Advance balance`, `Active`; rows `E-DAILY · Ama Packer · Daily · 40.00 · 50.00 · Active`, `E-MONTH · Yaw Supervisor · Monthly · 800.00 · 0.00 · Active`; footer `2 staff` · `50.00` · `2 active` |
| Advances table | Columns `Advance no`, `Employee`, `Date`, `Amount`, `Outstanding`, `Pay account`, `Evidence`; row `ADV-0001 · Ama Packer · 15 Dec 2026 · 100.00 · 50.00 · CASH-01 · signed advance slip`; footer `1 advance` · `100.00` · `50.00` |
| Payroll runs table | Columns `Run no`, `Period`, `Date`, `Gross`, `Deductions`, `Advance`, `Net`, `Employer`, `Tax`, `Status`; row `PAY-2026-12 · 2026-12 · 31 Dec 2026 · 1,000.00 · 130.00 · 50.00 · 820.00 · 75.00 · 120.00 · Posted`; footer `1 run` · `1,000.00` · `130.00` · `50.00` · `820.00` · `75.00` · `120.00` · `Posted` |
| Record employee card | `Record employee`; fields `Code`, `Name`, `Pay basis` (`Daily`), `Rate`, `Active` (`Yes`); action `Add employee` |
| Record advance card | `Record advance`; fields `Employee` (select), `Business date`, `Amount`, `Pay account` (select), `Evidence`; action `Post advance` |
| Post payroll run card | `Post payroll run`; fields `Run no`, `Period key`, `Business date`, `Pay account` (select), `Note`; `Lines` with `Add line`, columns `Employee`, `Days worked`, `Gross override`, `Advance repayment`, `Deductions`, `Employer`; rows `E-DAILY · 5 · — · 50.00 · PAYE 20.00 · SSNIT-EE 10.00 · SSNIT-ER 25.00`, `E-MONTH · — · 800.00 · 0.00 · PAYE 100.00 · SSNIT-ER 50.00`; footer `2 lines` · `1,000.00` · `50.00` · `130.00` · `75.00`; action `Post run` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Payroll`; the screen subtitle line is `Payroll · staff register · advances · posted runs` | present |
| Chip `2 staff · 1 run posted` | yes | the Staff panel chip reads `{count} staff · {count} run(s) posted` from the employee and run list envelopes | present |
| Rail item and withheld note | yes | `Payroll` is the owner `Staff` group item (`ROLES` in `app.js`, `NAV["owner"]` in `designs/build.py`); the Setup disclosure still reads `Setup · 11`; withheld note unchanged; shell spec 1 | present |
| `Staff on payroll` stat | yes | `PayrollEmployeeListResponse.count` with note `{daily} daily · {monthly} monthly` from the pay basis of each row | present |
| `Advances outstanding` stat | yes | `PayrollAdvanceListResponse.outstandingMinor` with note `{count} advance(s)` | present |
| `Net paid` stat | yes | `PayrollRunListResponse.netMinor` with note `{count} run(s)` | present |
| Staff table — `Code`, `Name` | yes | `PayrollEmployeeResponse.code`, `name` | present |
| Staff table — `Pay basis`, `Active` | yes | `payBasis` `daily`/`monthly` rendered `Daily`/`Monthly`; `active` rendered `Active`/`Inactive` | present |
| Staff table — `Rate`, `Advance balance` | yes | `rateMinor`, `advanceBalanceMinor` through `plainMoney`; the footer sums the balances and counts the active rows | present |
| Advances table — `Advance no`, `Employee`, `Date` | yes | `advanceNo` (`ADV-0001`), `employeeName` (falls back to `employeeCode`), `businessDate` through `dateLabel` | present |
| Advances table — `Amount`, `Outstanding` | yes | `amountMinor`, `outstandingMinor`; footer carries `outstandingMinor` from the list envelope | present |
| Advances table — `Pay account`, `Evidence` | yes | `payAccountCode`, `evidence` | present |
| Runs table — `Run no`, `Period`, `Date` | yes | `runNo`, `periodKey`, `businessDate` through `dateLabel` | present |
| Runs table — `Gross`, `Deductions`, `Advance`, `Net`, `Employer`, `Tax` | yes | `grossMinor`, `deductionMinor`, `advanceRepaymentMinor`, `netMinor`, `employerCostMinor`, `taxWithheldMinor` | present |
| Runs table — `Status` | yes | `status` `posted` rendered `Posted`; footer carries the list envelope `grossMinor` and `netMinor` | present |
| Record employee card | yes | fields map to `PayrollEmployeeCreateRequest`: `Code`, `Name`, `Pay basis` (`daily`/`monthly`), `Rate · GH¢` → `rateMinor` (minor units), `Active` → `active` boolean | present |
| Record advance card | yes | fields map to `PayrollAdvanceRequest`: `Employee` from the staff list, `Business date`, `Amount · GH¢` → `amountMinor`, `Pay account` from `GET /money/accounts`, `Evidence` | present |
| Post payroll run card | yes | fields map to `PayrollRunPostRequest`: `Run no`, `Period key`, `Business date`, `Pay account`, `Note`, `Lines` | present |
| Run line editor | yes | each line row maps to `PayrollRunLineRequest`: `Employee` → `employeeCode`, `Days worked` → `daysWorked`, `Gross override · GH¢` → `grossMinor` (blank lets the store derive from the rate), `Advance repayment · GH¢` → `advanceRepaymentMinor`, `Deductions` (`CODE AMOUNT; CODE AMOUNT`) → `deductions[]`, `Employer` → `employerContributions[]` | present |
| Refusals | yes | `Payroll · already posted` (duplicate run number or period, observed in the UI test), `Payroll · rate required`, `Payroll · employee exists`, `Payroll · employee not found`, `Payroll · employee inactive`, `Payroll · amount required`, `Payroll · run number required`, `Payroll · period invalid`, `Payroll · lines required`, `Payroll · employee repeated`, `Payroll · gross invalid`, `Payroll · days required`, `Payroll · advance repayment invalid`, `Payroll · advance exceeds balance`, `Payroll · net invalid`, `Payroll · account not found`, `Payroll · pay basis invalid`; client refusals `Payroll · lines required`, `Payroll · deduction reads CODE AMOUNT`, `Payroll · employer reads CODE AMOUNT` | present |
| Empty states | yes | `No staff on payroll`, `No advances`, `No payroll runs`; the advance and run cards render only once a staff row exists (a run needs at least one line) | present |
| Permissions and CSRF | yes | every payroll route requires `Configuration.Settings.Read` on GET, `Configuration.Settings.Write` on POST and the `X-CSRF-Token` header on mutations; the three posting cards render only when the session holds `Configuration.Settings.Write` | present |
| Statutory rates | — | no PAYE, SSNIT or other statutory rate is computed in the client: deduction and employer amounts are typed per line and posted verbatim | present |
| Ledger backing | — | `POST /payroll/advances` writes the advance cash movement; `POST /payroll/runs` posts the run with a net-pay cash movement, the deduction and employer legs and the advance repayment (`PayrollTests`, `smoke-payroll` trial balance and statements tie) | present |

- **Missing:** none at R-44 scope; the live screen draws every section, column,
  field and action on frame 17084.
- **Invented:** none. Two live states are derived from the contract rather than
  drawn on the frame: the `0` counts and `—` dates of an empty register, and
  the `Payroll · lines required`, `deduction reads CODE AMOUNT` and `employer
  reads CODE AMOUNT` client refusals before a request is sent. Deduction and
  employer lines are typed as `CODE AMOUNT` pairs separated by `;` so a line
  can carry the many deduction and contribution rows `PayrollRunLineRequest`
  accepts without hardcoding a statutory schedule in the client.

## Rework this forced

- Adding the `Staff` rail group to the owner rail grew every owner frame's rail:
  heights were re-measured and re-pinned (`heights.json`: 13 owner frames
  1344 → 1416, the four map frames 1132 → 1196 and 1068 → 1136), the three
  shell rail frames were raised to 1136 so the rail content (1103 px) clears
  the frame, all 129 frames were re-audited, 17 renders were re-exported and
  their parity records re-synced to the new sizes.
- The frame was appended at the end of the build order and the `Staff` group
  sits last in `NAV["owner"]`, so no existing frame id moved.
