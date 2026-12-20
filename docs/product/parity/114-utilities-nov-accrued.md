# 114 Utilities · November 2026 · accrued — parity with `114 Utilities · November 2026 · accrued` (frame 7407)

**Frames:** `114 Utilities · November 2026 · accrued` (frame 7407; `designs/renders/114.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
closed-month utility view with a service-period accrual open and a received
power bill.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5830 (page `06 Decision detail`); PNG `designs/renders/114.png`
(2896 × 2256, scale 2; frame 1448 × 1128) exported and inspected 2026-12-18.
**Worker evidence:** `GET /utilities?month=2026-11&asOf=2026-12-01`,
`POST/GET /utilities/accruals` backed by `PayablesStore`; smoke
`node scripts/smoke-payables.mjs`; tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Utilities · November 2026` · `Water · electricity · service month` · `510.00 · 1 bill · 1 accrued` |
| Cards | `Period` `1 – 30 Nov 2026`; `Basis` `Expense in period`; `Status` `November · closed · 1 accrued`; `Utilities · November` `GH¢510.00` `bills 446.00 · accrual 64.00`; `Electricity · November` `GH¢446.00` `FB-8891 · 730 kWh · received`; `Water supply · November` `GH¢64.00` `accrued · basis last bill · due Jan 2027` |
| Rows | `Nov 2026` `Electricity` `FB-8891` `280 kWh` `392.00` `15 Dec 2026` `Received`; `Nov 2026` `Pumping · borehole` `FB-8891` `450 kWh` `54.00` `15 Dec 2026` `Received`; `Nov 2026` `Water supply` `—` `—` `64.00` `Jan 2027` `Accrued`; foot `3 lines` `1 bill · 2 utilities` `1 bill` `730 kWh` `510.00` `2 received · 1 accrued` |
| Accrual card | `Accrual · November 2026 · GH¢`: `Utility` `Water supply`; `Period` `1 – 30 Nov 2026`; `Basis` `last bill`; `Amount` `64.00`; `Raised by` `Period close · 30 Nov 2026`; `Reversed by` `—`; `State` `Open`; note `Append-only · the bill reverses it; the difference is a new document` |
| Source card | `Source · last bill · GH¢`: `Supplier` `GWCL · 04-1182`; `Cadence` `monthly · due Jan 2027`; `Last bill` `October 2026`; `Last quantity` `16 m³`; `Last amount` `64.00`; `Accrual` `64.00`; `Check · accrual 64.00 = last bill 64.00` `64.00`; note `Raised by the period close · the estimate is not typed` |
| Check card | `Check · GH¢`: `Bill lines · 280 kWh × 1.40 + 450 kWh × 0.12` `446.00`; `Accrual · Water supply · last bill` `64.00`; `November · utility expense` `510.00`; `Check · accruals 64.00 + bills 446.00 = 510.00 utility expense` `510.00`; `Check · 0 received + 1 accrued + 0 missing = 1 expected` `1 of 1`; `Months · 1 · missing 0 · waived 0` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, period and status | yes | `statusLine: November 2026 · closed · 1 accrued`, `subtitle: 510.00 · 1 bill · 1 accrued`, `periodLabel: 1 – 30 Nov 2026` | present |
| Lanes | yes | `lanes[0]` `Utilities · November` `510.00` `bills 446.00 · accrual 64.00`; `Electricity · November` `446.00` `FB-8891 · 730 kWh · received`; `Water supply · November` `64.00` `accrued · basis last bill · due Jan 2027` | present |
| Rows and foot | yes | FB-8891 lines 280 kWh (39,200) + 450 kWh (5,400) = 44,600 Received; water accrual line 64.00 Accrued; 3 rows, 1 bill, 2 utilities | present (contract); foot derived from rows |
| Accrual document | yes | `UtilityAccrualResponse` returns `accrualNo: UA-0001`, `costKind: water`, `periodStart/End`, `basis: last_bill`, `amountMinor: 6400`, `raisedBy` (session actor), `state: Open`, `reversedByBillDoc: null`, `differenceMinor: 0`, checks | present; frame's `Period close · 30 Nov 2026` is the UI trigger label, actor is stored |
| Source-last-bill card | yes | `sourceBillDoc: FB-8821`, `sourceQuantity: 16`, `sourceUnit: m³`, `sourceAmountMinor: 6400`, supplier `GWCL`, account `04-1182`, source period October 2026; schedule cadence from `utility_schedules` | present; schedule is created in `US-0001` and supplies `monthly · due Jan 2027` |
| Check card | yes | checks for bill lines 446.00, accruals 64 + bills 446 = 510 utility expense, expected count 1 and months line all hold; bill-lines and expense values match | present |
| Append-only rule | yes | `utility_accruals` is append-only by trigger; the bill does not edit it; reversal writes a new document | present (proved in `smoke-payables.mjs` attempt to update/delete accrual fails) |
| Refusals | no separate frame | duplicate open accrual `409 Utility accrual · already raised`; no prior bill `404 Utility accrual · no source bill`; malformed `400 Utility accrual · unreadable`; wrong role/CSRF 403 | present |

- **Missing:** interactive `Record`/`Reverse` controls (UI slice); no content
  invented.
- **Invented:** none. The 64.00 accrual is derived from the October water bill
  (16 m³ × 4.00), never typed freehand; the source bill is stored as a link.
- **Divergences recorded:** `Raised by` shows the actual session actor, not
  the illustrative `Period close` UI label.

## Rework this forced

- `PayablesStore.PostAccrual` looks up the latest prior supplier utility bill,
  refuses a duplicate open accrual for the same supplier/kind/period, writes
  append-only `UA-0001`; `GetUtilityMonth` derives the accrued row and lanes.
- `smoke-payables.mjs` proves source bill FB-8821 64.00, duplicate 409, November
  510.00 view, and the append-only trigger.
