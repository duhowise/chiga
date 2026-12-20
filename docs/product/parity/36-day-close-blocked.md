# 36 Day close · blocked — parity with `36 Day close · blocked` (frame 8641)

**Frames:** `36 Day close · blocked` (frame 8641; `designs/renders/36.png`)

**Project:** Chiga · **Slice:** W4-05 · **Scope:** design-slice plus the blocked
day-close contract. An open trip keeps the close refused; the interactive
screens and the pack export are the UI/report-document slices.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 6697 (page `04 Accountant`); PNG `designs/renders/36.png` (2896 × 2208,
scale 2; frame 1448 × 1060) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/close/day-close/:date` and
`POST /api/v1/tenants/:tenant/close/day-close/:date/close` backed by
`src/Chiga.Core/CloseStore.cs`; `Close.DayClose.Read` / `Close.DayClose.Write`;
smoke `node scripts/smoke-close.mjs`; tests `CloseAuditTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Day close · 1 December 2026` · `Production · stock · cash · debt` · `Blocked 18:40 · T-1201-A open` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Documents as posted`; `Status` `Blocked · T-1201-A open` |
| Bags table | `Bags · this day` `BALANCED` — `Sold to customers` `205`; `Back in the depot` `45`; `Rejected at the machine` `22`; `On the vehicles` `270`; `Waste` `none`; `Still in the depot` `458`; `Produced` `1,000` |
| Money table | `Money · GH₵` `WITHHELD · T-1201-A IN TRANSIT` — rows `Cash collected`, `MTN MoMo confirmed`, `On credit`, `Unsold stock returned`, `Discounts`, `Accounted` all `—` |
| Strip | `Trips settled` `1 of 2` (`T-1201-B settled 18:05`); `Events queued` `3` (`T-1201-A · since 18:32`); `Closing depot stock` `503`; `Recalled back` `0`; `Cash box` `1 of 1` (`counted 18:45`) |
| Blockers | `Trips not settled` `T-1201-A · 3 events`; `MoMo awaiting confirmation` `T-1201-A · 1 event`; `Variances awaiting approval` `none`; `Uninvoiced credit sales` `T-1201-A · 8 stops`; `Cash box counted` `1 of 1 · 18:45` |
| Actions | `Review T-1201-A` → `27 Settlement · T-1201-A`; `Record cash box count` → `10 Cash book`; `Close day` (disabled) |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Blocked status labels | yes | `status: blocked`, `statusLabel: Blocked HH:mm · T-1201-A open`, `statusBarLabel: Blocked · T-1201-A open`; derived from open trip rows rather than a stored status | present; smoke proves the labels include `T-1201-A open` |
| Bags identity | yes | `bags` always derives produced = sold + returned + rejected + on vehicle + undispatched from the stored day; the frame's 205/270 split illustrates the trip still out with the day row intact | present (contract) |
| Money withheld | yes | `money` and `positions` are returned from the stored day; a live open trip is a blocker rather than a second withheld identity | present (contract); the frame's withheld money cells are design emphasis |
| Trips and cash counts | yes | `tripsSettled` `1` / `tripsTotal` `2` with trip A open in the smoke; `cashAccountsCounted` / `cashAccountsTotal` and `lastCountedLabel` | present |
| Blockers | yes | `blockers[]` contains `trips_not_settled` with detail naming `T-1201-A`, plus MoMo, variance, uninvoiced-credit and cash-box checks derived from the stored day and settlements | present; smoke asserts the trip blocker detail contains `T-1201-A` |
| `Close day` refused | yes | `POST /close/day-close/:date/close` returns `409 Day close · blocked` and writes neither `day_closes` nor `day_close_attempts`; `CloseAuditTests` proves no frozen day row is created | present |
| `Review T-1201-A`, `Record cash box count` | yes | design targets `27 Settlement · T-1201-A` and `10 Cash book`; both endpoints exist | present (design); navigation is the UI slice |
| Role and CSRF gates | no separate frame | reads require `Close.DayClose.Read`; writes require `Close.DayClose.Write` + CSRF; anonymous `401 Session · signed out`; owner/supervisor/accountant/QA bundle gates unchanged | present |

- **Missing (recorded, owning slice):** interactive links and controls are the UI
  slice; the frame's `WITHHELD` presentation is an illustrative blocked variant
  while the contract keeps both identities readable and names the open trip as a
  blocker.
- **Invented:** none. The blocker list is derived from the stored fixture day,
  trip settlement state and cash-book rows; closing creates no second ledger.
- **Divergences recorded:** the frame's `Events queued` count is a design
  snapshot; runtime exposes the trip blocker detail and settled count. Frame
  values `205`/`270` illustrate the open-trip split while the canonical fixture
  day's stored identity remains `475` sold and `270` on vehicles once the trip is
  in transit. No refusal writes a close attempt.

## Rework this forced

- `CloseStore.GetDayClose` computes blockers from open `fixture_trips`/load-outs
  and settlement status, so an open `T-1201-A` blocks the day with
  `trips_not_settled` and the close action refuses `409 Day close · blocked`.
- `smoke-close.mjs` proves a second tenant with `T-1201-A` unsettled returns
  `status: blocked`, `tripsSettled: 1`, a blocker naming `T-1201-A` and a
  refused close; `CloseAuditTests` proves the refused close leaves no frozen
  day.
