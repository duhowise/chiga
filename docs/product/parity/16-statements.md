# 16 Statements — parity with `16 Statements` (frame 9881)

**Frames:** `16 Statements` (frame 9881; `designs/renders/16.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the derived
statement read contract: profit and loss, balance sheet, cash flow and the
three balance checks. The statement is a reading of the ledger; no journal is
posted.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7683 (page `04 Accountant`) — 0 findings; PNG `designs/renders/16.png`
(2896 × 2208, scale 2; frame 1448 × 1104) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/statements?date=2026-12-01`
(or `?month=2026-12`; alias `/reporting/statements`) backed by
`ReportingStore.GetStatements`; `Reporting.Statements.Read` (owner and
accountant; supervisor and QA refused `403 Access · not permitted`; anonymous
`401 Session · signed out`); smoke `node scripts/smoke-reporting.mjs`; tests
`ReportingTests.Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day`
and `ReportingTests.Payout_Keeps_The_Derived_Trial_Balance_Tied_And_Removes_Cash_And_Payables`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Page head | `Statements · 1 December 2026` · `1 December 2026 · unclosed period` · chip `As of 18:40 · unclosed period` |
| Profit and loss | `Profit and loss · 1 Dec 2026 · GH¢` `Balanced`; `Sales` `5,700.00`; `Cost of bags sold` `(2,663.20)`; `Gross profit` `3,036.80`; `Rider variance` `(85.00)`; `Net profit` `2,951.80`; note `Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20` |
| Balance sheet | `Balance sheet · as of 18:40 · GH¢` `Balanced`; `ASSETS` — `1100 Cash on hand` `3,880.00`, `1110 MTN MoMo` `1,495.00`, `1200 Receivables` `240.00`, `1300 Finished goods` `2,911.40`, `1310 Film on hand` `1,332.00`, `Total assets` `9,858.40`; `LIABILITIES AND EQUITY` — `2100 Payables` `6,906.60`, `EQUITY`, `Net profit` `2,951.80`, `Total liabilities and equity` `9,858.40` |
| Cash flow | `Cash flow · 1 Dec 2026 · GH¢` `Balanced`; `Opening cash` `0.00`; `Operating · receipts from routes` `5,375.00`; `Operating · payouts` `0.00`; `Investing` `0.00`; `Financing` `0.00`; `Closing cash` `5,375.00`; note `No payout posted` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head and period status | yes | `asOf: 2026-12-01`, `asOfLabel: 1 December 2026`, `subtitle: 1 December 2026 · unclosed period`, `periodStatus: unclosed period`; after a close the smoke reads `closed period` | present; status is derived from the day-close record |
| Profit and loss | yes | `salesMinor: 570000`, `cogsMinor: 266320`, `grossMinor: 303680`, `riderVarianceMinor: −8500`, `netMinor: 295180`, `profitAndLossBalanced: true`, `costOfBagsSoldCheck: Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20`; `profitAndLossLines[]` carries each line's amount and label | present; COGS comes from batch allocation of sold bags, variance is shown separately and never netted into gross |
| Balance sheet | yes | `assets[]` and `liabilitiesAndEquity[]` rows; assets total 985840, liabilities + equity 985840, `balanceSheetDifferenceMinor: 0`, `balanceSheetBalanced: true`; `equity` heading and `Net profit` line | present; assets = cash + MoMo + receivables + finished goods + film; right side = payables + net profit |
| Cash flow | yes | `cashFlowLines[]` (`Investing` and `Financing` both `0.00`), `cashOpeningMinor: 0`, `cashReceiptsMinor: 537500`, `cashPayoutsMinor: 0`, `cashClosingMinor: 537500`, `cashFlowDifferenceMinor: 0`, `cashFlowBalanced: true`, `cashFlowNote: No payout posted` | present; after a payout the test reads `230400` payouts and a payout note instead of `No payout posted` |
| Checks | yes | `checks[]` covers `Profit and loss`, `Balance sheet` and `Cash flow`, each with `balanced: true`; smoke asserts all checks balanced | present |
| Refusals and role gates | no separate frame | invalid date `422 Report · date invalid`; invalid month `422 Report · month invalid`; anonymous `401 Session · signed out`; supervisor/QA `403 Access · not permitted`; owner/accountant read allowed by `Reporting.Statements.Read` | present; smoke proves accountant read before and after close; the session/period/role guards are shared by the reporting handler |
| Statement export | not drawn | W4-06 renders the three report documents in frame 13 (`customer_statement`, `day_close_pack`, `trial_balance`); the statement screen's cards link to trial balance and cash book | divergence recorded: no separate P&L/BS/CF PDF is in this slice |

- **Missing:** interactive period selectors, card links and any print action for
  the full statement set are the UI slice.
- **Invented:** none. Sales, COGS, variance, balance sheet and cash flow all
  derive from posted documents, settlements, cash movements and cost
  allocations; no balance is stored.
- **Divergences recorded:** the frame's `As of 18:40` is its design snapshot;
  the live response uses the request date and the server clock. The card links
  to `15 Trial balance` and `10 Cash book` are drawn but interactive navigation
  is the UI slice. The `No payout posted` note is the zero-payout state; after
  a payout the cash-flow payouts line and note change, proved by the payout
  test.
- **Rework this forced:** `ReportingStore.GetStatements` projects the
  trial-balance snapshot into profit and loss, balance sheet and cash flow and
  exposes the three checks; W4-06 design checks assert assets = liabilities +
  equity and net profit = equity; frame 16 was re-audited, re-measured,
  re-rendered and inspected.
