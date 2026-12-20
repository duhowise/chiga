# 116 Utilities · November 2026 · missing — parity with `116 Utilities · November 2026 · missing` (frame 7868)

**Frames:** `116 Utilities · November 2026 · missing` (frame 7868; `designs/renders/116.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
closed-month view when the water bill and accrual are both absent: the missing
state is derived on read and blocks the close.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 6292 (page `06 Decision detail`); PNG `designs/renders/116.png`
(2896 × 2048, scale 2; frame 1448 × 1024) exported and inspected 2026-12-18.
**Worker evidence:** `GET /utilities?month=2026-11&asOf=2026-12-01` with
FB-8891 present and no water bill/accrual, backed by
`PayablesStore.GetUtilityMonth`; smoke `node scripts/smoke-payables.mjs`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Utilities · November 2026` · `Water · electricity · service month` · `446.00 · 1 bill · 1 missing` |
| Cards | `Period` `1 – 30 Nov 2026`; `Basis` `Expense in period`; `Status` `November · close blocked · 1 missing`; `Utilities · November` `GH¢446.00` `bills 446.00 · water missing`; `Water supply · November` `—` `no bill · no accrual · due Jan 2027`; `Missing · November` `1` `water supply · close blocked` |
| Rows | `Nov 2026` `Electricity` `FB-8891` `280 kWh` `392.00` `15 Dec 2026` `Received`; `Nov 2026` `Pumping · borehole` `FB-8891` `450 kWh` `54.00` `15 Dec 2026` `Received`; `Nov 2026` `Water supply` `—` `—` `—` `Jan 2027` `Missing`; foot `3 lines` `1 bill · 2 utilities` `1 bill` `730 kWh` `446.00` `2 received · 1 missing` |
| Missing card | `Missing · Water supply`: `Supplier` `GWCL · 04-1182`; `Period` `1 – 30 Nov 2026`; `Cadence` `monthly · due Jan 2027`; `Bill` `—`; `Accrual` `—`; `Waiver` `—`; `State` `Missing`; note `Derived on read · never stored · no bill, no accrual, no waiver` |
| Check card | `Check · GH¢`: `Bill lines · 280 kWh × 1.40 + 450 kWh × 0.12` `446.00`; `Bill · FB-8891` `446.00`; `Accrual · Water supply` `—`; `Bills only · November` `446.00`; `Check · 0 received + 0 accrued + 1 missing = 1 expected` `1 missing`; `Check · accruals 0.00 + bills 446.00 = 446.00 utility expense` `Blocked`; `Months · 1 · missing 1 · waived 0` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head and status | yes | `statusLine: November 2026 · close blocked · 1 missing`, `subtitle: 446.00 · 1 bill · 1 missing`, `periodLabel: 1 – 30 Nov 2026` | present |
| Lanes | yes | `Utilities · November` `446.00` `bills 446.00 · water missing`; `Water supply · November` `—` `no bill · no accrual · due Jan 2027`; `Missing · November` `1` `water supply · close blocked` | present |
| Rows | yes | FB-8891 lines 280 kWh 392.00 + 450 kWh 54.00 both Received; schedule-derived water row `—` `—` `—` `Jan 2027` `Missing`; 3 lines, 1 bill, 2 utilities | present |
| Missing card | yes | supplier GWCL / account 04-1182, period 1–30 Nov, cadence `monthly · due Jan 2027` from the schedule, bill/accrual/waiver `—`, state Missing; missing is computed on read, never a stored row | present (contract); notes static design copy, fields derived |
| Check card | yes | bill-lines 446.00; accruals 0 + bills 446 = 446 utility expense (blocked by missing); `0 received + 0 accrued + 1 missing = 1 expected`; months check reports 1 missing, 0 waived | present |
| Close blocked, not an error | yes | `missingCount: 1`, `waivedCount: 0`, status `close blocked`, checks hold; no bill, accrual or waiver is written | present |
| Refusals | no separate frame | read bridge permissions; wrong role 401/403; invalid month/date 422 | present |

- **Missing:** interactive close/waiver controls (owning slice/UI); no content
  invented.
- **Invented:** none. `Missing` is a derived read state from schedule absence
  plus closed period; there is no stored missing row and no silent waiver.
- **Divergences recorded:** none material; the frame's check-card styling is
  rendered by the UI slice.

## Rework this forced

- `PayablesStore.GetUtilityMonth` computes `closed`, schedule coverage and
  `Missing`; `firstBasis` reports `bills 446.00 · water missing`; smoke
  `smoke-payables.mjs` proves the November closed missing view (status line,
  446.00 total, 1 missing, lanes, expected check) before the October/November
  water evidence is posted.
