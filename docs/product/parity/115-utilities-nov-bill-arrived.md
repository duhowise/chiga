# 115 Utilities · November 2026 · bill arrived — parity with `115 Utilities · November 2026 · bill arrived` (frame 7602)

**Frames:** `115 Utilities · November 2026 · bill arrived` (frame 7602; `designs/renders/115.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
bill-arrived view: the accrual is reversed by the water bill, a separate
difference document records the 4.00 variance and the utility expense ties.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 6573 (page `06 Decision detail`); PNG `designs/renders/115.png`
(2896 × 2656, scale 2; frame 1448 × 1328) exported and inspected 2026-12-18.
**Worker evidence:** `POST /payables/bills` FB-8921 triggers
`EnsureAccrualReversal`; `GET /utilities?month=2026-11&asOf=2027-01-10`;
smoke `node scripts/smoke-payables.mjs`; tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Utilities · November 2026` · `Water · electricity · service month` · `514.00 · 2 bills · 1 reversed` |
| Cards | `Period` `1 – 30 Nov 2026`; `Basis` `Expense in period`; `Status` `November · closed · received`; `Utilities · November` `GH¢514.00` `electricity 446.00 · water 68.00`; `Water supply · November` `GH¢68.00` `FB-8921 · 17 m³ · issued 10 Jan 2027`; `Difference · GH¢` `+4.00` `bill above accrual · UD-2611-01` |
| Rows | `Nov 2026` `Electricity` `FB-8891` `280 kWh` `392.00` `15 Dec 2026` `Paid`; `Nov 2026` `Pumping · borehole` `FB-8891` `450 kWh` `54.00` `15 Dec 2026` `Paid`; `Nov 2026` `Water supply` `FB-8921` `17 m³` `68.00` `10 Feb 2027` `Received`; foot `3 lines` `2 bills · 2 utilities` `2 bills` `730 kWh · 17 m³` `514.00` `2 paid · 1 received` |
| Accrual card | `Accrual · November 2026 · GH¢`: `Utility` `Water supply`; `Supplier` `GWCL · 04-1182`; `Cost kind` `water`; `Period` `1 – 30 Nov 2026`; `Basis` `last bill`; `Source` `October 2026 bill · 16 m³ · 64.00`; `Amount` `64.00`; `Raised by` `Period close · 30 Nov 2026`; `Reversed by` `FB-8921 · 10 Jan 2027`; `State` `Reversed`; note `Append-only · reversed by the bill; the accrual is never edited` |
| Bill card | `Bill · FB-8921 · GH¢`: `Supplier` `GWCL · 04-1182`; `Issued` `10 Jan 2027`; `Period` `Nov 2026`; `Due` `10 Feb 2027`; `Quantity` `17 m³`; `Bill lines` `17 m³ × 4.00 = 68.00`; `Actual` `68.00`; `Reverses accrual` `64.00`; `Difference` `+4.00`; `Difference document` `UD-2611-01`; note `New document · 10 Jan 2027 · sign positive = bill above accrual` |
| Check card | `Check · GH¢`: `Bill lines · 17 m³ × 4.00` `68.00`; `Bill lines · 280 kWh × 1.40 + 450 kWh × 0.12` `446.00`; `Accrual · Water supply · last bill` `64.00`; `Reversal · FB-8921 · 10 Jan 2027` `−64.00`; `Bills · FB-8891 + FB-8921` `514.00`; `November · utility expense` `514.00`; `Check · accruals 64.00 + bills 514.00 − reversal 64.00 = 514.00 utility expense` `514.00`; `Check · accrual 64.00 + difference 4.00 = 68.00 bill` `68.00`; `Check · 1 received + 0 accrued + 0 missing = 1 expected` `1 of 1`; `Months · 1 · missing 0 · waived 0` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head and status | yes | `statusLine: November 2026 · closed · 1 reversed`, `subtitle: 514.00 · 2 bills · 1 reversed`, `periodLabel: 1 – 30 Nov 2026` | present |
| Lanes | yes | `Utilities · November` `514.00` `electricity 446.00 · water 68.00`; `Water supply · November` `68.00` `FB-8921 · 17 m³ · issued 10 Jan 2027`; `Difference · GH¢` `+4.00` `bill above accrual · UD-2611-01` | present |
| Rows and paid state | yes | FB-8891 rows appear `Paid` after payout PV-0008; FB-8921 water row `Received` 17 m³ / 68.00 / due 10 Feb 2027; totals 514.00, 2 bills, 3 lines | present (proved after `PV-0008` in smoke; before payout the row is `Received`, matching the cash not yet paid) |
| Accrual reversal document | yes | `UA-0001` becomes `Reversed`, `reversedByBillDoc: FB-8921`, `differenceDocNo: UD-2611-01`, `differenceMinor: 400`, original 64.00 and source FB-8821 unchanged; append-only triggers block update/delete | present; `Raised by` stores the actual actor |
| Difference document | yes | `utility_difference_docs` row `UD-2611-01` links accrual UA-0001 and bill FB-8921, same period/supplier/kind, `amountMinor: 400` (bill actual − accrual) | present |
| Check card | yes | checks hold: bill lines 68.00 + 446.00, accruals 64 + bills 514 − reversal 64 = 514 utility expense, accrual 64 + difference 4 = 68 bill, expected count 1, months line | present |
| No second ledger or editable accrual | yes | accrual, reversal and difference document are three append-only rows; the utility expense is derived from bills plus open accruals minus reversals | present |
| Refusals | no separate frame | duplicate FB-8921 `409 Supplier bill · document exists`; append-only trigger blocks edits/deletes; wrong role/CSRF 403 | present |

- **Missing:** interactive payout/link controls (UI slice); no content invented.
- **Invented:** none. The +4.00 difference is computed from actual 68.00 −
  accrual 64.00 and frozen in its own document.
- **Divergences recorded:** before the power bill is paid, its rows read
  `Received`; the frame's `Paid` state appears once payout `PV-0008` posts.

## Rework this forced

- `StockStore.RecordBill` calls `PayablesStore.EnsureAccrualReversal` after a
  bill posts; it matches an open supplier/kind/period accrual, writes the
  append-only reversal and a new difference document, and leaves the accrual
  row untouched. Migration `0022` adds both tables and append-only triggers.
- `smoke-payables.mjs` and `PayablesTests` prove UA-0001 Reversed, UD-2611-01
  +4.00, 514.00 expense, 446 + 68 bill lines and paid power rows after PV-0008.
