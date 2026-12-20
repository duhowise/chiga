# 51 Period close — parity with `51 Period close · December 2026` (frame 8710)

**Frames:** `51 Period close · December 2026` (frame 8710; `designs/renders/51.png`)

**Project:** Chiga · **Slice:** W4-05 · **Scope:** design-slice plus the month
close contract: day/wallet/trip/tax/unbilled/trial-balance/debtors blockers,
snapshot, reopen and revision. Interactive controls are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7097 (page `04 Accountant`); PNG `designs/renders/51.png` (2896 × 2128,
scale 2; frame 1448 × 1064) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/close/period?month=`,
`GET …/close/periods`, `POST …/close/period/close?month=`,
`POST …/close/period/reopen?month=` (aliases under
`/reporting/period-close`) backed by `src/Chiga.Core/CloseStore.cs` and
append-only `period_snapshots` / `period_reopens`; smoke
`node scripts/smoke-close.mjs`; tests `CloseAuditTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Period close · December 2026` · `Month end · days closed · objects reconciled` · `Open · 1 of 31 days` |
| Report bar | `Period` `1 Dec – 31 Dec 2026`; `Basis` `Documents as posted`; `Status` `Open · 30 days left` |
| Strip | `Days closed` `1 of 31` (`1 December locked 18:52`); `Trips settled` `2 of 2` (`no trip in transit`); `Wallets reconciled` `1 of 3` (`1,295.00 above target`); `Returns filed` `0 of 1` (`December opens on 1 Dec`) |
| Blockers | `Days closed` `1 of 31 · 30 remaining`; `Wallets reconciled` `1 of 3 · 2 open`; `Tax return drafted` `no · period open`; `Trips settled` `none open`; `Unbilled purchases` `0.00`; `Trial balance difference` `0.00 = 0.00`; `Debtors list vs in debt` `240.00 = 240.00` |
| Actions | `Open the day close` → `04 Day close`; `Open the tax return` → `39 Tax return · December 2026`; `Close the period` (disabled while open) |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Period, basis and chip | yes | `PeriodCloseResponse` returns `periodKey: 2026-12`, `monthLabel: December 2026`, `periodLabel: 1 Dec – 31 Dec 2026`, `basis: Documents as posted`, `status`, `statusLabel`, `statusChip`, `daysClosed` / `daysInMonth` / `daysRemaining` | present (contract); header chip is derived from the month's closed day count |
| Day and trip counts | yes | `daysClosed` counts closed `day_closes` rows in the month; `tripsSettled` / `tripsTotal` count fixture trips settled in the month; the frame's 1 of 31 / 2 of 2 is the 1 December snapshot | present; smoke closes all 31 days and proves 31/31 and 2/2 |
| Wallet and tax objects | yes | `walletsReconciled` / `walletsTotal` and `reconciliationGapMinor` derive from non-bank `money_accounts` and overlapping reconciliations; `returnsFiled` / `returnsTotal` derive from `tax_filings` for the period key; smoke files `TF-0001` and proves 1/1 | present |
| Blockers | yes | `blockers[]` exposes the seven frame checks with codes `days_closed`, `wallets_reconciled`, `tax_return_drafted`, `trips_settled`, `unbilled_purchases`, `trial_balance_difference`, `debtors_list`; each carries label, detail, state and `clear`; smoke proves every blocker clears after all days close and the return is filed | present |
| `Close the period` | yes | `POST /close/period/close?month=` requires `Close.DayClose.Write` + CSRF (accountant refused 403 in smoke; owner succeeds); refuses `409 Period close · already closed`, `409 Period close · blocked` or `409 Period close · not balanced`; stores the frozen snapshot with `mappingVersion: v2`, debit/credit/difference, receivables, document counts and revision | present; smoke proves owner close and duplicate 409 |
| Snapshot, reopen and revision | not drawn in 51 | `ReopenPeriod` requires a reason (`422 Period close · reason required`), refuses a non-closed period `409 Period close · not closed`, marks `reopened`, appends `period_reopens` and audit; re-close advances `revision` from 1 to 2 while retaining reopen history; `period_snapshots` stores documents/blockers JSON | present (contract); smoke proves reopen and revision 2 |
| Open-day / open-return links | yes | design targets `04 Day close` and `39 Tax return · December 2026`; both endpoints exist | present (design); navigation UI deferred |
| Role, CSRF and refusals | no separate frame | reads require `Close.DayClose.Read`; period writes require `Close.DayClose.Write` + CSRF; anonymous `401 Session · signed out`; bad month `422 Period close · month invalid`; missing actor `422 Period close · actor required` | present |

- **Missing (recorded, owning slice):** interactive close/reopen controls and
  navigation are the UI slice; report documents are W4-06.
- **Invented:** none. The period view is derived from closed day rows, trips,
  wallet reconciliations, tax filings, payables unbilled totals and debtors; the
  snapshot stores evidence, not a second ledger.
- **Divergences recorded:** frame 51 shows the month on 1 December (`Open · 1 of
  31 days`, `1 of 3` wallets, `0 of 1` returns) as a design snapshot; runtime
  computes counts from tenant state and reaches `ready` with 31 of 31 days, 2 of
  2 trips and 1 of 1 return once the fixture month is complete. The snapshot's
  trial debit/credit derives from the stored fixture day positions and cost so
  the tie holds without posting a second ledger.

## Rework this forced

- Migration `0024 · close audit` adds `period_snapshots` (unique period key,
  revision, mapping version, currency, debit/credit/difference, receivables,
  documents/blockers JSON, closer/reopener audit and timestamps) and append-only
  `period_reopens` with triggers.
- `CloseStore.GetPeriodClose` / `ClosePeriod` / `ReopenPeriod` implement the
  seven blockers, frozen snapshot and revisioned reopen; `smoke-close.mjs` proves
  the 31-day closure, return filing, owner close, duplicate 409, reopen reason
  refusal and revision 2 re-close.
