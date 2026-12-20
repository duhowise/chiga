# 01 Owner money view — parity with `01 Owner money view` (frame 1204)

**Frames:** `01 Owner money view` (frame 1204; `designs/renders/01.png`)

**Project:** Chiga · **Slice:** W4-06 (design introduced in W0-05) · **Scope:**
design-slice plus the live owner money view backed by derived double-entry
projections (`GET /overview`). Interactive links and controls remain the UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1094 (page `01 Owner`) — 0 findings; PNG `designs/renders/01.png`
(2896 × 2912, scale 2; frame 1448 × 1456) re-exported and inspected 2026-12-20.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/overview?date=2026-12-01`
(aliases `/close/overview` and `/reporting/overview`) backed by
`src/Chiga.Core/ReportingStore.cs` (`GetOwnerOverview`); `Overview.Read`
(owner; accountant refused `403 Access · not permitted`; anonymous `401
Session · signed out`); fresh-tenant smoke `node scripts/smoke-reporting.mjs`;
tests `ReportingTests.Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day`
and `ReportingTests.Payout_Keeps_The_Derived_Trial_Balance_Tied_And_Removes_Cash_And_Payables`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Money` · `Ashaiman Pure Water · Tuesday 1 December 2026` · `As of 18:40 · synced events only` |
| Banner | `BAGS AND MONEY CHECK OUT` · `1 Dec 2026 · checked 18:40 · ready to close` |
| Positions | `In stock` `GH₵4,243.40` — `30 bags at 5.60 + 473 bags at 5.80 + 18.5 kg film at 72.00` · `Valued at each batch's own cost, never a blended average`; `In cash` `GH₵5,375.00` — `Cash 3,880.00 · MTN MoMo 1,495.00` · `Cash + MoMo + bank account balances`; `In debt` `GH₵240.00` — `2 customers · oldest due 8 Dec 2026` · `Equals the debtors list total` |
| Production card | `Production` — `Produced` `1,000`, `Rejected` `22`, `Good bags` `978`; `Cost per good bag · GH₵` — `B-0412-A` `489 bags` `5.60`, `B-0412-B` `489 bags` `5.80`; `Cost per good bag · blended 5.70 reporting only` |
| Money in today | `Value loaded out` `6,240.00`; `Cash collected` `3,880.00`; `MoMo confirmed` `1,495.00`; `Credit invoiced` `240.00`; `Unsold returned` `540.00`; `Variance` `−85.00`; `Gross profit` `3,036.80` (`5,700.00 sold − 2,663.20 cost of bags sold`); `Gross margin` `53.3%`; `Net profit` `2,951.80` |
| Blockers | `Trips settled` `2 of 2`; `MoMo wallets reconciled` `1 of 1`; `Variances approved` `1 of 1`; `Cash box counted` `1 of 1` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head date / shop / currency | yes | `businessDate` `2026-12-01`, `dateLabel` `1 December 2026`, `subtitle` `Ashaiman Pure Water · Tuesday 1 December 2026`, `shopName` `Ashaiman Pure Water`, `currency` `GHS`, `currencyMark` `GH¢` | present |
| Banner and status | yes | `bannerTitle` `Bags and money check out`, `bannerDetail` `1 Dec 2026 · checked HH:mm · ready to close`, `identitiesBalance`, `readyToClose`, `statusChip`, `bagsIdentityLabel`, `moneyIdentityLabel`; close state is read from `CloseStore.GetDayClose` | present; runtime checked time comes from the tenant clock, while the frame's `18:40` is its inspected snapshot |
| Positions | yes | `positions[]` (`stock` 424340, `cash` 537500, `debt` 24000) with `valueLabel`, `detail`, `basis`, `note`; stock = finished goods + film from derived 1300/1310, cash = cash accounts from 1100/1110/1120, debt = `ReceivablesStore.GetDebtors`; detail strings are `30 bags at 5.60 + 473 bags at 5.80 + 18.5 kg film at 72.00`, `Cash 3,880.00 · MTN MoMo 1,495.00`, `2 customers · oldest due 8 Dec 2026` | present; `note` on cash reads `1 of 1 accounts counted` and basis reads `Cash + MoMo + bank account balances` |
| Production and batch cost | yes | `production` produced 1000, rejected 22, goodBags 978; `runs` `R-0411`/`B-0412-A` 489 @ 560 and `R-0412`/`B-0412-B` 489 @ 580; blended 570; `blendedLabel` `Cost per good bag · blended 5.70 reporting only`, `blendedWithheld: false` | present |
| Money in and result | yes | `moneyIn` valueLoadedMinor 624000, cashMinor 388000, momoConfirmedMinor 149500, creditInvoicedMinor 24000, unsoldValueMinor 54000, varianceMinor −8500, revenueMinor 570000, cogsMinor 266320, grossMinor 303680, netMinor 295180, grossMarginPercent 53.28 | present |
| Blockers | yes | `blockers[]` (trips 2/2, MoMo wallets 1/1, variances 1/1, cash boxes 1/1) derived from settled trips, reconciliations, approvals and `CloseStore` | present |
| Position links (`18 Stock position`, `10 Cash book`, `02 Debtors`) | yes | those screens exist on the owner/supervisor rail; interactive navigation is deferred to the owner UI slice | present (design) |
| Permissions and refusals | no separate frame | `GET /overview` requires `Overview.Read`; anonymous `401 Session · signed out`; accountant without the grant `403 Access · not permitted`; non-GET `405 Method · not available`; missing day `404 Report · day not found`; invalid date `422 Report · date invalid` | present; smoke proves owner 200, accountant 403 and anonymous 401 |

- **Missing:** interactive position links and live refresh are the UI slice; no
  content is invented on the owner view.
- **Invented:** none. Every position, production figure, money-in figure and
  blocker is read from posted tenant documents, fixture day facts or the
  derived ledger; no mutable summary balance is stored.
- **Divergences recorded:** the frame's `As of 18:40` and `checked 18:40` are
  design snapshots; the live route uses the request date and the server clock.
  The W4-06 frame copy was corrected to the live derived wording (stock and
  cash detail/basis) so frame and contract read the same sentence.
- **Rework this forced:** `ReportingStore.GetOwnerOverview` replaced the old
  fixture-only projection for this route, deriving stock from 1300/1310, cash
  from money accounts, debt from the receivables register and production from
  run rows; the frame was re-audited, re-measured, re-rendered and inspected;
  `ReportingTests` and `scripts/smoke-reporting.mjs` prove the exact frame
  figures and the role gates.
- **Earlier provenance:** the W0-05 fixture read contract and its 35 acceptance
  checks remain covered by `run-acceptance.mjs` and `FixtureStoreTests`.
