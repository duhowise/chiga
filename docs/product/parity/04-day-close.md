# 04 Day close — parity with `04 Day close` (frame 7798)

**Frames:** `04 Day close` (frame 7798; `designs/renders/04.png`)

**Project:** Chiga · **Slice:** W0-05, completed in W4-05 · **Scope:**
design-slice plus the full day-close read/close/reopen/proof contract. Interactive
navigation and pack documents are the UI/W4-06 slices.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7798 — score 100, 0 findings; PNG `designs/renders/04.png` (2896 × 2720,
scale 2; frame 1448 × 1360) re-exported and inspected 2026-12-18 after the
W4-05 contract pass.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`.
**Worker evidence:** authenticated
`GET /api/v1/tenants/:tenant/close/day-close/2026-12-01` (alias
`/close/day/:date`) backed by `src/Chiga.Core/CloseStore.cs`; legacy anonymous
`GET /close/day-close/:date` still serves the W0-05 fixture read for
acceptance/compatibility; 35-check proof `node scripts/run-acceptance.mjs`;
day-close proof `node scripts/smoke-close.mjs`; tests `CloseAuditTests`;
refusal proof in
`FixtureStoreTests.Load_Refuses_Unreadable_Unrecognised_And_Untied_Fixtures`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Day close · 1 December 2026` · `Production · stock · cash · debt` · `Balanced 18:40 · not yet closed` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Documents as posted`; `Status` `Balanced` |
| Bags table | `Bags · this day` `BALANCED` — `Sold to customers` `475`; `Back in the depot` `45`; `Rejected at the machine` `22`; `On the vehicles` `none`; `Waste` `none`; `Still in the depot` `458`; `Produced` `1,000` |
| Money table | `Money · GH₵` `BALANCED` — `Cash collected` `3,880.00`; `MTN MoMo confirmed` `1,495.00`; `On credit` `240.00`; `Unsold stock returned` `540.00`; `Discounts` `—`; `Accounted` `6,155.00`; `Variance · 85.00 short` `85.00`; `Value loaded out` `6,240.00` |
| Strip | `Closing depot stock` `503`; `Recalled back` `0`; `Cost per good bag` `5.60 / 5.80`; `Gross profit → Net profit` `3,036.80 → 2,951.80`; `Trips · vehicles` `2 · 2` (`planned 21 · served 19 · skipped 2`) |
| Blockers | `Trips not settled` `none`; `MoMo awaiting confirmation` `none`; `Variances awaiting approval` `none`; `Uninvoiced credit sales` `none`; `Debtors list vs in debt` `240.00 = 240.00`; `Cash box counted` `1 of 1 · 18:45`; `Counted differences · accepted` `−1.00 · Auntie Akos` |
| Actions and accepted table | `Record cash box count`, `Export the pack`, `Close day`; accepted table `Cash box` `3,879.00` / `3,880.00` / `−1.00` `Notes short at the counter` `Auntie Akos` `18:46` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Bags identity | yes | `producedBags` 1000; `bags` left 1000, right 1000, difference 0, balanced true, five terms; `closingDepotBags` 503 | present |
| Money identity | yes | `money` left 624000, right 624000, difference 0, balanced true; terms cash 388000, MoMo 149500, credit 24000, unsold 54000, variance −8500 with operator `−` | present |
| Money positions | yes | `positions` inStockMinor 424340, inCashMinor 537500, inDebtMinor 24000 | present |
| Debtors tie | yes | `debtorsRowsTotalMinor` 24000 equals `positions.inDebtMinor`; `debtors` carries both rows (`INV-0891` 14400, `INV-0892` 9600) | present |
| Blockers and counted difference | yes | `blockers[]` derives trips, MoMo, variance, uninvoiced credit, cash-box count, debtors and recall blockers; `acceptedDifferences[]` reads locked `money_reconciliation_acceptances` joined to reconciliations inside the day; the ready day has no blockers and the accepted row carries account, counted, ledger, difference, reason, acceptor and time | present; `CloseAuditTests` proves the frame's Cash box −1.00 row; `smoke-close.mjs` seeds `MTN MoMo 2` counted `599.00` vs ledger `600.00`, acceptance by `Auntie Akos`, and reads `−1.00 · Auntie Akos` with `−100` minor |
| Close / reopen / export actions; `40 Day close · closed` and `36 Day close · blocked` variants | yes | `CloseDay` freezes the attempt and reports closed labels; `ReopenDay` requires a reason and keeps attempt history; `GetDayProof` reports `Bags · attempt N` / `Money · attempt N`; `PrepareReportSignature`/`ApproveReportSignature` require two actors; the open trip variant refuses `409 Day close · blocked`; `Export the pack` target `69` is W4-06 report documents | present (contract); pack export and interactive navigation deferred to W4-06/UI |
| No second ledger | not drawn | both checks and all blockers are computed from the stored day, posted documents, cash book and settlements; closing stores only the frozen snapshot/attempt and audit rows | present |

- **Missing (recorded, owning slice):** interactive controls/navigation and
  `69 Day-close pack` document rendering (UI/W4-06).
- **Invented:** none — both identities, positions, debtors and closing stock are
  the fixture's `expected` values stored in the tenant DO; blockers and accepted
  differences are derived from the tenant's own records.
- **Divergences recorded:** the frame's header time `18:40` is a design
  snapshot; runtime formats the actual clock as `Balanced HH:mm · not yet
  closed`. The frame's accepted difference is the `Cash box` row; the fresh
  smoke exercises the same locked reconciliation/acceptance path on `MTN MoMo
  2`, while tests retain the frame row.
- **Rework:** the W0-05 design pass added explicit 35-check identities; W4-05
  added seven verification checks (605 total) and aligned `Ops · tenant health`
  to migration `0024 · close audit` (24 applied · 0 pending · 90 tables · 1060
  KB).
