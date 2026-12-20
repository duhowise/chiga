# 56 Utilities · bills — parity with `56 Utilities · bills` (frame 7257)

**Frames:** `56 Utilities · bills` (frame 7257; `designs/renders/56.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
utility-month ledger for an open month: received bills, expected schedule rows
and the service-period lane. Interactive schedule button is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7257 (page `04 Accountant`); PNG `designs/renders/56.png` (2896 × 2048,
scale 2; frame 1448 × 1024) exported and inspected 2026-12-18.
**Worker evidence:** `GET /api/v1/tenants/:tenant/utilities?month=2026-12&asOf=`
backed by `PayablesStore.GetUtilityMonth`; smoke `node scripts/smoke-payables.mjs`;
tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Utilities · December 2026` · `Water · electricity · service month` · `480.00 · 1 bill · 1 expected` |
| Cards | `Period` `1 – 31 Dec 2026`; `Basis` `Expense in period`; `Status` `December · open · 1 expected`; `Utilities · December` `GH¢480.00` `electricity 420.00 · pumping 60.00`; `Water supply · December` `—` `bill due January`; `Water · per bag` `—` `978 bags · bill pending` |
| Rows | Columns `Month`, `Utility`, `Bill`, `Quantity`, `Amount`, `Due`, `Status`; `Dec 2026` `Electricity` `FB-8901` `300 kWh` `420.00` `15 Dec 2026` `Received`; `Dec 2026` `Pumping · borehole` `FB-8901` `500 kWh` `60.00` `15 Dec 2026` `Received`; `Dec 2026` `Water supply` `—` `—` `—` `Jan 2027` `Expected`; foot `3 lines` `1 bill · 2 utilities` `1 bill` `800 kWh` `480.00` `2 received · 1 expected` |
| Check card | `Check · GH¢`: `Bill lines · 300 kWh × 1.40 + 500 kWh × 0.12` `480.00`; `December · received + accrued` `480.00`; `Months · 1 · missing 0 · waived 0` |
| Action | `Record a schedule` → `87 Record a utility schedule` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, period and status | yes | `monthLabel`, `periodLabel: 1 – 31 Dec 2026`, `monthWord: December`, `statusLine: December 2026 · open · 1 expected`, `subtitle: 480.00 · 1 bill · 1 expected`; open when `asOf` is on/before period end | present |
| Expense-in-period lanes | yes | `lanes[0]` = `Utilities · December`, `value: 480.00`, `basis: electricity 420.00 · pumping 60.00`; water lane `—` with `bill due January`; third lane `Water · per bag`, value `—`, basis `bill pending` | present, except the illustrative `978 bags` caption is not computed by the Worker (recorded divergence; no bag count is invented) |
| Bill-line rows | yes | FB-8901 splits into `Electricity` (300 kWh, 420.00) and `Pumping · borehole` (500 kWh, 60.00), both `Received`, due `15 Dec 2026`; schedule adds `Water supply` `—` `Jan 2027` `Expected`; 3 rows total | present |
| Foot totals | yes | `receivedCount: 0` (water coverage only), `expectedCount: 1`, `rowCount: 3`, `utilityTotalMinor: 48000`; rows carry two `Received` and one `Expected` status so the UI foot reads `2 received · 1 expected`; bill lines sum 42,000 + 6,000 = 48,000 | present (contract); foot counts derive from rows |
| Check card | yes | `Check · bill lines = 480.00`; `Check · accruals 0.00 + bills 480.00 − reversal 0.00 = 480.00 utility expense`; months check holds; the closed-period expected-coverage check is omitted on this open month, matching the frame's check card | present |
| `Record a schedule` | yes | opens `87`; `POST /utilities/schedules` appends only the schedule | present (contract); UI deferred |
| Refusals | no separate frame | read bridge permissions; anonymous 401, QA 403; invalid month/date `422 Utilities · …` | present |

- **Missing:** the schedule button/navigation (UI slice) and the derived
  `978 bags` water-per-bag count (not present in this slice; deferred rather
  than invented).
- **Invented:** none. December's 480.00 comes from two bill lines; the water row
  is derived from the append-only schedule, never seeded as a stored row.
- **Divergences recorded:** third lane basis omits the illustrative bag count.

## Rework this forced

- `PayablesStore.GetUtilityMonth` reads the service-period bill lines, derives
  `Received`/`Expected`/`Accrued`/`Missing` rows and lanes, and checks the
  bill-lines and expense identities; `smoke-payables.mjs` proves the exact
  December status, subtitle, lane basis, three rows and checks.
- Migration `0022 · payables_utilities` stores `utility_schedules` append-only
  so the `Expected` row is a read-derived schedule projection.
