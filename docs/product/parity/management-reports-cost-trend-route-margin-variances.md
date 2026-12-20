# Management reports · cost trend · route margin · variances — parity with `Management reports · cost trend · route margin · variances` (frame 9178)

**Frames:** `Management reports · cost trend · route margin · variances` (frame 9178; `designs/renders/management-reports-cost-trend-route-margin-variances.png`)

**Project:** Chiga · **Slice:** R-52 (go-live queue) · **Scope:** accountant
`Management reports` screen: the cost trend per production run, the route
margin per route and the open-variance dashboard.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9178 — score 100, 0 findings; PNG
`designs/renders/management-reports-cost-trend-route-margin-variances.png`
(2896 × 2272, scale 2; frame 1448 × 1136) exported and inspected 2026-12-20
(three stats, the cost-trend table, the route-margin table, the open-variance
table and the two rule notes).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`; accountant rail (Books group,
after `Reports`).
**Worker evidence:** `GET /api/v1/tenants/:tenant/reports/cost-trend`,
`GET /api/v1/tenants/:tenant/reports/route-margin`,
`GET /api/v1/tenants/:tenant/reports/open-variances` in
`src/Chiga.Worker/Worker.cs` → reporting dispatch in
`src/Chiga.Worker/TenantDurableObject.cs` → `ReportingStore.GetCostTrend`,
`GetRouteMargin` and `GetOpenVarianceDashboard` in
`src/Chiga.Core/ReportingStore.cs`; unit coverage in
`tests/Chiga.Tests/ManagementReportingTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderManagementReports`) and the
accountant `Books` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/ui/screens-reports.test.mjs` tests `management reports
draws cost trend, route margin and open variances from the report endpoints`
and `management reports renders its empty registers when there is nothing to
report` — render the screen in jsdom over the `ManagementReportingTests` end
state, read every stat, row, footer and rule note, and assert the three GET
queries (`from=2026-12-01&to=2026-12-31` on cost trend and route margin,
`asOf=2026-12-31` on open variances); `scripts/ui-contract.py` confirms the
three client paths match the declared worker routes and the rail item resolves
to a registered screen. Playwright was removed in CHIGA-D-105, so this row has
no browser spec.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Management reports` |
| Subtitle | `Accountant · cost trend · route margin · open variances` |
| Chip | `2 runs · 2 routes · 1 open variance` |
| Rail | Accountant: Money `Cash book`, `Returnables`, `Debtors`, `Payables`, `Utilities`, `Day close`, `Period close` · Books `Reports`, `Management reports` (active), `Ledger`, `Trial balance`, `Audit trail`, `Statements`, `Rider variance`, `Finance` · Tax `Tax return`, `Tax register`, `Tax filings` · Read only `Settlement` · `Not in this role · production · QA actions` |
| Stats | `Cost per good bag` `6.40` (`2 runs · 150 good bags`) · `Route gross margin` `420.00` (`2 routes · revenue 840.00`) · `Open variance` `−50.00` (`1 open · 1 resolved`) |
| Cost trend | Caption `Cost trend · 1–31 Dec 2026`; columns `Run`, `Batch`, `Date`, `Product`, `Produced`, `Rejected`, `Good`, `Cost`, `Per good bag`; rows `R-M1 · B-M1 · 1 Dec 2026 · SACHET-BAG · 100 · 0 · 100 · 600.00 · 6.00`, `R-M2 · B-M2 · 1 Dec 2026 · SACHET-BAG · 50 · 0 · 50 · 360.00 · 7.20`; footer `2 runs` · `150` · `0` · `150` · `960.00` · `6.40` |
| Route margin | Caption `Route margin · 1–31 Dec 2026`; columns `Route`, `Trips`, `Sold`, `Returned`, `Revenue`, `COGS`, `Margin`, `Margin %`; rows `ASH-01 · 1 · 70 · 10 · 840.00 · 420.00 · 420.00 · 50.00%`, `ASH-02 · 1 · 40 · 0 · 0.00 · 0.00 · 0.00 · 0.00%`; footer `2 routes` · `2` · `110` · `10` · `840.00` · `420.00` · `420.00` · blank |
| Open variances | Caption `Open variances · as of 31 Dec 2026`; columns `Trip`, `Date`, `Route`, `Rider`, `Variance`, `Reason`, `State`, `Decision`, `Decided by`; rows `T-M1 · 1 Dec 2026 · ASH-01 · Musah Ibrahim · −50.00 · cash short · open · — · —`, `T-M2 · 2 Dec 2026 · ASH-02 · Kofi Mensah · 20.00 · overage · resolved · AD-M2 · Auntie Akos`; footer `2 variances` · `1 open` |
| Cost trend rule | `Cost trend reads production runs and their cost lines; route margin reads posted sale documents and their batch costs` |
| Variance rule | `An open variance has no approval decision; a resolved variance names the decision that closed it` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Management reports`; the page subtitle line is `Management reports · cost trend · route margin · open variances` | present |
| Chip `2 runs · 2 routes · 1 open variance` | yes | derived from `CostTrendResponse.runCount`, `RouteMarginResponse.rows.length` and `OpenVarianceDashboardResponse.openCount` — the same three counts that head the stat notes | present |
| Rail item | yes | `Management reports` is the second accountant `Books` item, after `Reports` (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`); the withheld note reads `production · QA actions` | present |
| `Cost per good bag` stat | yes | `CostTrendResponse.blendedCostPerGoodBagMinor` through `plainMoney`, note `{runCount} run(s) · {goodBags} good bags` | present |
| `Route gross margin` stat | yes | `RouteMarginResponse.grossMarginMinor` through `plainMoney`, note `{rows.length} route(s) · revenue {revenueMinor}` | present |
| `Open variance` stat | yes | `OpenVarianceDashboardResponse.openMinor` through `plainMoney` (negative signed `−`), note `{openCount} open · {resolvedCount} resolved` | present |
| Cost trend — `Run`, `Batch`, `Date`, `Product` | yes | `runNo` (`R-M1`), `batchCode` (`B-M1`), `businessDate` through `dateLabel`, `productSku` | present |
| Cost trend — `Produced`, `Rejected`, `Good`, `Cost`, `Per good bag` | yes | `producedBags`, `rejectedBags`, `goodBags` (produced − rejected), `totalCostMinor` and `costPerGoodBagMinor` through `plainMoney`; the row cost sums `production_run_cost_lines` per run and the per-bag figure rounds `cost / good` away from zero | present |
| Cost trend — footer | yes | `{runCount} run(s)`, produced and rejected summed from the rows, `goodBags`, `totalCostMinor`, `blendedCostPerGoodBagMinor` (blended over the period, `960.00 / 150 = 6.40`) | present |
| Route margin — `Route`, `Trips`, `Sold`, `Returned` | yes | `routeName` (from `dispatch_load_outs`), `trips` (`COUNT(DISTINCT trip_no)` over `trip_settlements`), `soldBags`, `returnedBags` | present |
| Route margin — `Revenue`, `COGS`, `Margin`, `Margin %` | yes | `revenueMinor` from posted `sale_documents`, `cogsMinor` from `sale_document_batches` (`quantity × unit_cost_minor`), `grossMarginMinor` (revenue − COGS), `grossMarginPercent` rendered with two decimals (`50.00%`, `0.00%` when revenue is zero) | present |
| Route margin — footer | yes | `{rows.length} route(s)`, `trips`, `soldBags`, returned summed from the rows, `revenueMinor`, `cogsMinor`, `grossMarginMinor`; `Margin %` stays blank because the contract carries no blended percentage | present |
| Open variances — `Trip`, `Date`, `Route`, `Rider` | yes | `tripNo` (`T-M1`), `businessDate` through `dateLabel`, `routeName`, `riderName`; rows are `trip_settlements` with `variance_minor <> 0` and `business_date <= asOf` | present |
| Open variances — `Variance`, `Reason`, `State` | yes | `varianceMinor` through `plainMoney`; `reasonLabel` (reason with `_` replaced by a space, falling back to `reason`, `—` when absent); `state` `open` or `resolved` from the `approval_decisions` outcome (`approved` / `resolved` closes it) | present |
| Open variances — `Decision`, `Decided by` | yes | `decisionNo` (`AD-M2`; `—` while open), `decidedBy` (`Auntie Akos`; `—` while open) from the `kind = 'variance'` decision on the trip; footer `{varianceCount} variance(s)` and `{openCount} open` | present |
| Cost trend rule | yes | `GetCostTrend` reads `production_runs` with their `production_run_cost_lines`; `GetRouteMargin` reads posted `sale_documents` and their `sale_document_batches`; both default `from` to the first of the month of `to` | present |
| Variance rule | yes | `GetOpenVarianceDashboard` LEFT JOINs `approval_decisions` (`kind = 'variance'`, subject `trip_no`); a row with no decision — or a decision that is not `approved` / `resolved` — stays `open` and names no decision or decider | present |
| Empty states | yes | `No production runs`, `No routes with settlements`, `No variances`; zero registers render `0.00`, `0 runs · 0 good bags`, `0 routes · revenue 0.00`, `0 open · 0 resolved` | present |
| Permissions | yes | `Reporting.Reports.Read` on all three GETs (`Require(session, "Reporting.Reports.Read")`); the screen is read-only — no forms, no cards, no CSRF mutation | present |
| Refusals | yes | `Report · date invalid` (422) from `NormalizeReportDate` on a malformed `from`, `to` or `asOf`; `403 Access · not permitted` from the grant check; the save route is not called | present |

- **Missing:** none at R-52 scope; the live screen draws every section, column,
  stat and rule note on frame 9178.
- **Invented:** none literal. States derived from the contract rather than drawn
  on the frame: the empty register (`0` counts and the three empty words), the
  plural footer labels (`{n} run(s)`, `{n} route(s)`, `{n} variance(s)`), and
  `—` for an open variance's decision and decider. The frame fixture is the end
  state of `ManagementReportingTests`: runs `R-M1`/`R-M2` (`B-M1`/`B-M2`),
  routes `ASH-01`/`ASH-02`, variances `T-M1` open and `T-M2` resolved as
  `AD-M2` by `Auntie Akos`.
- **Deductions:** the chip is the three register counts, not a stored field; the
  `Margin %` footer is blank because the contract has no blended percentage
  (the frame leaves it blank too); the returned footer sums the row
  `returnedBags` because `RouteMarginResponse` carries no returned total; the
  captions render the compact month range (`1–31 Dec 2026`) through
  `compactRangeLabel`, falling back to `dateLabel(from) – dateLabel(to)` when
  the range crosses months. `Reporting.Reports.Read` is held by both the
  accountant and the owner seed, but R-52 places the item on the accountant
  `Books` rail only — the owner's `Reports` item stays the document catalogue,
  and adding a second owner rail row would grow fourteen more owner frames for
  no new capability; the router admits any holder of the grant.

## Rework this forced

- Adding `Management reports` to the accountant `Books` group moves the
  accountant rail one row: the twelve rail-driven accountant frames (`10`,
  `116`, `14`, `16`, `17`, `19`, `36`, `39`, `41`, `51`, `56`, `67`) grew
  1064 → 1104 and were re-exported at `2896 × 2208`, plus the new frame
  (`2896 × 2272`). All 137 frames were re-audited and the 121 parity records
  citing frame ids were re-synced (135 of 136 frame ids moved).
- The screen sits on the accountant rail because the management reports read
  the accountant's books (`Reporting.Reports.Read`), which the accountant role
  seed holds; the frame is inserted after `screen_period` and before
  `screen_ledger` in the build order, matching its rail rank 10 on
  `04 Accountant`. The UI gate now reads 69 rail items · 50 `SCREENS` entries
  and 16 jsdom tests.
