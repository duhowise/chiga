# Rider · credit pending — parity with `102 Rider · credit pending` (frame 11327)

**Frames:** `102 Rider · credit pending` (frame 11327; `designs/renders/102-rider-credit-pending.png`)

**Project:** Chiga · **Slice:** W5-01 · **Frame:** `102 Rider · credit pending`
on page `05 Rider` (400 × 540; scale-2 render
`designs/renders/102-rider-credit-pending.png` 800 × 1080).
**Frame evidence:** rebuilt, audited, measured and overlap-checked by
`design-gate.py design`; exported at scale 2 and inspected 2026-12-18.
**Surface:** `src/Chiga.Worker/public/app.js` (`riderRecordStop` local
pending classification, `riderMergedStops`, `renderRiderHandset` pending card,
`riderFlushQueue`) and `src/Chiga.Core/RiderHandsetStore.cs`
(`RecordStop`, `EnsurePendingCreditRequest`, `BuildToday`).

## Frame sections and labels

| Frame section | Frame's own words |
| --- | --- |
| Header | `ASH-01 · T-1201-A` · `Musah Ibrahim · GT-4521-24` |
| Chip | `12:20 · offline · 3 events queued` |
| Heading | `Pending approval` |
| Stop card | `Tema Station Kiosk` · `Pending approval` · `12 bags · GH¢144.00 credit · stop 7` · `Limit GH¢200.00 · available GH¢56.00` |
| Note | `Stop stays open · not counted as served` |
| Action | `Sync 3 events` |
| Foot | `Last synced · 12:20` · `3 events queued · 1 held` |

## Verdict

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Pending heading and stop card | `Pending approval` / `Tema Station Kiosk` | `renderRiderHandset` draws one `.rider-pending` article per server/local stop with `status === 'pending_approval'`; title `Pending approval`, stop name from the trip stop | present |
| Pending status line | `Pending approval` on the stop | `riderMergedStops` sets `statusLabel: 'Pending approval'`; server `RiderTodayStopResponse.statusLabel` is `Pending approval` | present |
| `12 bags · GH¢144.00 credit · stop 7` | yes | server `pendingLabel` / local pending label `${bags} bags · ${money} credit · stop ${sequence}`; 12 × `GH¢12.00` = `GH¢144.00` | present |
| `Limit GH¢200.00 · available GH¢56.00` | yes | `Limit ${stop.creditLimitLabel} · available ${stop.creditAvailableLabel}` from the load-out stop snapshot; 200.00 − 144.00 = 56.00 | present |
| `Stop stays open · not counted as served` | yes | same words on the pending card; server capture response message and `countedAsServed: false` | present |
| `Sync {n} events` | `Sync 3 events` | `Sync ${queue} events` button opens the sync sheet; the event remains queued while pending | present |
| Chip `{time} · offline · {n} events queued` | yes | the pending capture is an outbox event, so the chip counts it in the queue; the pending card does not claim it is served | present |
| Money totals exclude pending credit | implicit in frame (`Credit issued` is only recorded credit) | `riderTotals` skips `pending_approval`; server `BuildToday` money credit sums only `recorded` stops (`recordedValue`); credit issued stays `GH¢0.00` for a pending-only trip | present |
| Progress excludes pending | implicit (`0 of 12` until recorded) | `recordedCount` counts only `recorded`; pending count is separate `pendingCount` | present |
| Foot `Last synced · {t}` / `{n} events queued · 1 held` | `Last synced · 12:20` / `3 events queued · 1 held` | the unlocked handset's foot carries the money/settlement block and `Settlement blocked · {n} events unsynced`; `Last synced · {t}` and `{n} events queued · trip in transit` are drawn on the unlock gate (`100`). The pending card itself carries `Pending approval`. | divergence, kept — one phone footer; the held count is on the card and queue count in the chip |
| Server pending-credit request | not a field on the frame | `RecordStop` creates or reuses a `dispatch_credit_requests` row with `source: rider_offline`, `status: pending`, `requestedBags`, `requestedMinor`, `limitUsedAfterMinor` and `overLimitMinor`; `CR-0001`-style number returned as `pendingRequestNo` | present (contract) |

## What the network proves

`node scripts/smoke-rider.mjs` (`RIDER SMOKE PASS`) on a fresh tenant with
`T-1201-A` loaded and Tema Station Kiosk (stop 7) carrying 12 bags on credit:

- `POST /dispatch/rider/stops/T-1201-A%3A7` with 12 bags `paymentMode: credit`
  returns `201`, `accepted: false`, `duplicate: false`, `pending: true`,
  `resultCode: credit_approval_pending`, `resultLabel: Pending approval`,
  `amountMinor: 14400`, `amountLabel: GH¢144.00`, `pendingRequestNo: CR-0001`
  and `message: Stop stays open · not counted as served`.
- The capture's `today` payload reads `recordedCount: 0`, `pendingCount: 1`,
  `money.creditMinor: 0`; stop 7 reads `status: pending_approval`,
  `pendingBags: 12`, `pendingValueMinor: 14400`,
  `pendingLabel: 12 bags · GH¢144.00 credit · stop 7`,
  `pendingRequestNo: CR-0001`, `countedAsServed: false`; its limit is
  `GH¢200.00` and its available credit was `GH¢56.00`.
- Replaying `evt-credit-1` returns `duplicate: true`, `pending: true`, the same
  `CR-0001` request and `pendingCount: 1` (no second request write). A second
  event id for stop 7 answers `409 Stop · already recorded`.
- After cash stop 6 (`GH¢120.00`), MoMo stop 3 (`GH¢24.00`) and skip stop 4
  (`Shop closed`), today reads `recordedCount: 2`, `skippedCount: 1`,
  `pendingCount: 1`, `progressLabel: 2 of 12 stops recorded`, cash
  `GH¢120.00`, MoMo `GH¢24.00`, credit `GH¢0.00`.
- `tests/e2e/specs/rider-handset.spec.mjs` fills `12` in the capture sheet,
  sees `GH¢144.00` update, records the credit capture offline, gets a
  `Pending approval` card with `12 bags · GH¢144.00 credit · stop 2`,
  `Limit GH¢200.00 · available GH¢56.00` and
  `Stop stays open · not counted as served`, and keeps the stop out of
  `1 of 2 stops recorded` while showing `2 events unsynced` in the footer.
- The unit test `RiderHandsetTests.Stop_Capture_Records_Cash_Skip_And_Offline_Credit_Pending`
  additionally asserts `CR-0001` is `requested_bags 12`, `requested_minor
  14400`, `limit_minor 20000`, `over_limit_minor 8800`, `status pending`,
  `source rider_offline`, and a duplicate replay creates no second request.

## Divergences and deferred deliberately

- `102` is drawn as a full phone state; the PWA renders the pending card at the
  top of the live handset list and also marks the affected stop row
  `Pending approval`, so the rider can keep capturing other stops while the
  credit decision is pending.
- The `3 events queued · 1 held` foot of frame 102 is represented by the
  handset chip (`offline · n events queued`), the `Settlement blocked · n
  events unsynced` footer block and the pending card; the unlock gate carries
  `Last synced · t` / `n events queued · trip in transit`.
- The owner's credit decision (`CR-0001` approve/decline) and its approved
  projection are W3-04. Conflict, sync pause and device revoke states landed in
  W5-02; see `103-105-rider-sync-states.md`. W5-01 stops at recording the
  pending request and keeping the stop open and unserved until the server
  refreshes today.
- The PWA's local pending classification is `amountMinor > creditAvailableMinor`
  on a credit sale; the server is authoritative and returns the same
  `pending_approval` status/request number when the sealed event is replayed.

## Missing and invented

- **Missing:** none at the W5-01 scope; the owner's credit-decision screen belongs to W3-04 and the interactive navigation remains the UI slice.
- **Invented:** none. The pending card and chip words are the frame's own; no extra control is drawn.
