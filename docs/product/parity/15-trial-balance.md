# 15 Trial balance — parity with `15 Trial balance` (frame 7771)

**Frames:** `15 Trial balance` (frame 7771; `designs/renders/15.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the derived
trial balance, its arithmetic checks, seven-rule mapping and signature read.
The trial balance proves the projection closes; it does not claim a posted
journal.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7346 (page `04 Accountant`) — 0 findings; PNG `designs/renders/15.png`
(2896 × 2568, scale 2; frame 1448 × 1284) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/trial-balance?date=2026-12-01`
(or `?month=2026-12`; alias `/reporting/trial-balance`) backed by
`ReportingStore.GetTrialBalance`; `Reporting.TrialBalance.Read` (accountant;
owner and supervisor refused `403 Access · not permitted`; anonymous `401
Session · signed out`); smoke `node scripts/smoke-reporting.mjs`; tests
`ReportingTests.Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day`
and `ReportingTests.Payout_Keeps_The_Derived_Trial_Balance_Tied_And_Removes_Cash_And_Payables`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Page head | `Trial balance · 1 December 2026` · `1 December 2026 · 9 accounts · debit-positive` · chip `Difference GH¢0.00 · 9 accounts` |
| Accounts | Columns `Account`, `Type`, `Debit`, `Credit`, `Closing`; rows `1100 Cash on hand` asset `3,880.00` `—` `3,880.00`; `1110 MTN MoMo 0244000001` asset `1,495.00` `—` `1,495.00`; `1200 Receivables` asset `240.00` `—` `240.00`; `1300 Finished goods` asset `2,911.40` `—` `2,911.40`; `1310 Film on hand` asset `1,332.00` `—` `1,332.00`; `2100 Payables` liability `—` `6,906.60` `−6,906.60`; `4000 Sales` income `—` `5,700.00` `−5,700.00`; `5000 Cost of bags sold` expense `2,663.20` `—` `2,663.20`; `5100 Rider variance` expense `85.00` `—` `85.00`; foot `9 accounts` `12,606.60` `12,606.60` `0.00` |
| Checks | `Double entry · both sides` `12,606.60`; `Difference` `0.00`; `Revenue · from sale documents` `5,700.00`; `Payables · bills less payouts` `6,906.60`; `Rider variance · in expense` `85.00`; `Receivables · control account` `240.00`; `Derived on read` `no journal posted` (warning); `Mapping` `unproven` |
| Mapping | `Mapping · seven rules`: `Cash sale` `1100 cash or 1110 MoMo` → `4000 sales`; `Credit sale` `1200 receivables` → `4000 sales`; `Short settlement` `5100 rider variance` → `1100 or 1110`; `Run closed` `1300 finished goods` → `2150 not yet billed`; `Bill received` `2150 not yet billed` → `2100 payables`; `Payout` `2100 payables` → `1100 cash`; `Bag sold` `5000 cost of bags sold` → `1300 finished goods` |
| Action | `Export the trial balance` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, period and status | yes | `asOfDate: 2026-12-01`, `asOfLabel: 1 December 2026`, `subtitle: 1 December 2026 · 9 accounts · debit-positive`, `accountCount: 9`, `totalDebitsMinor: 1260660`, `totalCreditsMinor: 1260660`, `differenceMinor: 0`, `statusLabel: Balanced`, `chipLabel: Difference GH¢0.00 · 9 accounts` | present |
| Account rows | yes | nine rows at closing side: 1100 388000, 1110 149500, 1200 24000, 1300 291140, 1310 133200, 2100 −690660, 4000 −570000, 5000 266320, 5100 8500; debit rows show debit and credit zero label `—`; credit rows show the negative closing | present; zero-closing clearing account `2150` is excluded from the nine rows, while the mapping still names it |
| Arithmetic and tie checks | yes | `checks[]` carries the frame's six value checks plus `Derived on read` / `no journal posted` and `Mapping` / `unproven`; every check has `holds` and tone, and the smoke proves revenue, payables and receivables checks hold | present |
| Mapping | yes | `mappingVersion: v3`; seven `TrialBalanceMappingRuleResponse` rows with `name`, `debit`, `credit`; `Bill received` debit names `2150 not yet billed`; mapping is described as derived and unproven in the contract | present |
| Signatures | not on this frame | `signatures` reads `CloseStore.GetReportSignatures("trial_balance", null, periodKey)` for prepared/approved actors and labels | present (contract); frame 70 carries the sign-off |
| Refusals and role gates | no separate frame | invalid date `422 Report · date invalid`; invalid month `422 Report · month invalid`; anonymous `401 Session · signed out`; owner/supervisor `403 Access · not permitted`; accountant `200` | present; smoke proves owner/supervisor 403 and invalid month 422; the session/date guards are shared by the reporting handler |
| Export action | yes | links to frame 70 through `GET /reports/trial-balance?month=…&format=html|csv|pdf|json`; no modal on this frame | present; the link is drawn; export is served by the document route |

- **Missing:** row drill-through and interactive date/month controls are the UI
  slice; the export route is served from the same trial balance builder.
- **Invented:** none. Every row is a closing-side account balance derived from
  posted tenant documents; the totals are the sums of the nine displayed rows.
- **Divergences recorded:** the frame's chip says `Difference GH¢0.00` while
  the contract returns `differenceMinor: 0` plus `differenceLabel`; the
  clearing account `2150` is intentionally omitted from rows (its closing is
  zero after runs and bills) but remains in the seven-rule map. A payout on
  2 December keeps debits = credits and moves cash/payables, proved by the
  payout test.
- **Rework this forced:** `ReportingStore` builds a cumulative snapshot through
  the period end so November bills and runs appear in the December trial
  balance; W4-06 design checks assert 12,606.60 on both sides and the nine
  account rows; frame 15 was re-audited, re-measured, re-rendered and
  inspected.
