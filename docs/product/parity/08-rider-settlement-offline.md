# Rider · settlement offline — parity with `08 Rider · settlement offline` (frame 10292)

**Frames:** `08 Rider · settlement offline` (frame 10292; `designs/renders/08-rider-settlement-offline.png`)

**Project:** Chiga · **Slice:** W5-01 · **Frame:** `08 Rider · settlement offline`
on page `05 Rider` (`designs/build.py`, 400 × 1832, scale-2 render
`designs/renders/08-rider-settlement-offline.png` 800 × 3664).
**Frame evidence:** rebuilt from `designs/build.py` after W5-01 verification
checks and republished through `figcraft-cli`; `design-gate.py design` reports
619 identities, 119 frames audited with 0 findings, 119 screens measured with
`heights.json` in sync and no painted overlaps. The frame was exported at scale
2 and inspected 2026-12-18.
**Surface:** `src/Chiga.Worker/public/app.js` (rider handset block) and
`src/Chiga.Worker/public/app.css` (`.rider-*`), backed by
`src/Chiga.Core/RiderHandsetStore.cs` and the tenant DO routes
`GET /dispatch/rider/today`, `POST /dispatch/rider/stops/:stopId`.

## Frame sections and labels

| Frame section | Frame's own words |
| --- | --- |
| Header | `ASH-01 · T-1201-A` · `Musah Ibrahim · GT-4521-24` |
| Chip | `12:20 · offline · 3 events queued` |
| Progress | `6 of 12 stops recorded` |
| Recorded stop | `Sister Efua` · `Recorded` · `10 bags · GH¢120.00 cash · stop 6` |
| To-record stop | `Tema Station Kiosk` · `To record` · `30 bags · GH¢360.00 · stop 7` |
| Modes | `Cash` · `MoMo` · `Credit` |
| Per-stop action | `Skip this stop` |
| Skip sheet | `Skip · Tema Station Kiosk` · `Shop closed` · `Owner absent` · `Refused delivery` · `Skip and record reason` · `Skipped · no document` |
| Capture sheet | `Record a sale` · `Tema Station Kiosk` · `Cash` `MoMo` `Credit` · `Bags` 30 · `Amount · cash` `GH¢360.00` · `Queued · 3 events` · `Record · queue offline` · `Cancel` |
| Sync card | `Sync · 3 events` · `Trip` `T-1201-A` · `Events` 3 · `Last sync` `12:20` · `Settles by` `supervisor` · `Send 3 events` |
| Money | `Cash collected` `GH¢168.00` · `MoMo` `GH¢1,020.00` · `Credit issued` `GH¢240.00` · `Stops 1–6 · trip open` |
| State | `Settlement blocked · 3 events unsynced` · `In transit · closes on supervisor` · `Sync 3 events` |
| Tabs | `Today` · `Stops` · `Cash` |

## Verdict

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Header `{route} · {tripNo}` | yes | `trip.headerLabel` from `RiderHandsetStore.BuildToday` (`routeCode · tripNo`); PWA falls back to `{routeCode} · {tripNo}` | present |
| Identity `{rider} · {vehicle}` | yes | `${trip.riderName} · ${trip.vehiclePlate}` from the loaded trip snapshot | present |
| Chip with time, offline state and queue count | `12:20 · offline · 3 events queued` | `${riderTime()} · offline · ${queue} events queued` when events are queued, `${riderTime()} · synced` at zero | present |
| `{n} of {m} stops recorded` | yes | `${recordedCount} of ${stops.length} stops recorded`; pending and skipped stops do not count as recorded | present |
| Recorded stop line | `10 bags · GH¢120.00 cash · stop 6` | server `recordedLabel` / local merge `${bags} bags · ${amount} ${mode} · stop ${sequence}` | present |
| To-record stop line | `30 bags · GH¢360.00 · stop 7` | `${plannedBags} bags · ${plannedValueLabel} · stop ${sequence}` from the load-out stop snapshot | present |
| `Cash` / `MoMo` / `Credit` per stop | three modes | three buttons open the capture sheet in the selected mode, initialised to the planned bags | present |
| `Skip this stop` | yes | opens the skip sheet for that stop | present |
| Skip sheet with three reasons | `Shop closed`, `Owner absent`, `Refused delivery`, `Skip and record reason` | the three fixed reasons from `RiderHandsetStore.SkipReasons`; selection records `skipped` with `Skipped · no document` | present |
| Skip sheet `Skipped · no document` | yes | same words as the note under the confirm action | present |
| Capture sheet `Record a sale` with editable bags and amount | yes | mode buttons, numeric `Bags` input with `aria-label="Bags"` clamped to planned, amount recomputed as bags × unit price; `Amount · cash`/`MoMo`/`credit` label follows the mode | present |
| `Queued · {n} events` before recording | yes | `Queued · ${riderState.queueCount + 1} events` | present |
| `Record · queue offline` / `Cancel` | yes | same words; `Cancel` dismisses the sheet without writing | present |
| Sync card with `Trip`, `Events`, `Last sync`, `Settles by` | yes | same four rows; `Last sync` is `—` before the device has synced | present |
| `Send {n} events` | yes | same words; best-effort replay of sealed events with the same `clientEventId` | present |
| Money rows `Cash collected`, `MoMo`, `Credit issued` | yes | `riderTotals(stops)` sums only `recorded` events; skipped and pending-approval events add nothing | present |
| `Stops 1–{n} · trip open` | yes | `Stops 1–${recordedCount} · ${trip.tripOpen === false ? 'trip settled' : 'trip open'}` | present |
| `Settlement blocked · {n} events unsynced` | yes | shown while the sealed outbox is non-empty | present |
| `In transit · closes on supervisor` | yes | same words under the blocked banner | present |
| `Sync {n} events` in the footer | yes | same action; opens the sync sheet | present |
| Three tabs | `Today` `Stops` `Cash` | `phone-tabs` render the same three tabs and `aria-current` on `Stops` while capturing | present |

## What the network and browser prove

- `node scripts/smoke-rider.mjs` (`RIDER SMOKE PASS`): fresh `workerd`, onboarding,
  owner/supervisor/QA/rider accounts, `PUT /dispatch/riders/R-001/account`
  linking `musah@nsuosika.local`, then `GET /dispatch/rider/today?date=2026-12-01`
  returns `ASH-01 · T-1201-A`, `Musah Ibrahim · GT-4521-24`, 12 stops,
  `0 of 12 stops recorded`, the three skip reasons, and Tema Station Kiosk
  (stop 7) planned 30 bags, unit `GH¢12.00`, limit `GH¢200.00`, available
  `GH¢56.00`.
- `POST /dispatch/rider/stops/T-1201-A%3A7` with 12 bags on credit answers
  `201`, `accepted: false`, `pending: true`,
  `resultCode: credit_approval_pending`, `CR-0001`, `GH¢144.00` and
  `Stop stays open · not counted as served`; a replay of the same
  `clientEventId` answers `duplicate: true` with the same request and no second
  write; a second event for the stop answers `409 Stop · already recorded`.
- `POST /dispatch/rider/stops/T-1201-A%3A6` cash 10 bags records `GH¢120.00`;
  stop 3 MoMo 2 bags records `GH¢24.00`; stop 4 skip `Shop closed` records
  `Skipped · no document`; `GET /dispatch/rider/today` then reads 2 recorded,
  1 skipped, 1 pending, `2 of 12 stops recorded`, cash `GH¢120.00`, MoMo
  `GH¢24.00`, credit `GH¢0.00`.
- Anonymous calls are `401 Session · signed out`; owner today and a rider stop
  without CSRF are `403 Access · not permitted`; malformed body is
  `400 Stop · unreadable`; validation refusals are `Stop · event required`,
  `Stop · kind invalid`, `Stop · mode invalid`, `Stop · bags invalid`,
  `Stop · reason invalid`, `Stop · note too long`, `Stop · not found`.
- `tests/e2e/specs/rider-handset.spec.mjs` runs the real browser shell against a
  route-intercepted today fixture: the PIN gate seals the trip and outbox in
  IndexedDB, the shell cold-starts offline through the service worker, unlocks
  with the PIN, records a skip-sheet open/close, a cash sale and a 12-bag credit
  capture that becomes a pending-approval card, survives a reload with sealed
  events, and the whole PWA suite (5 tests) passes.

## Divergences and deferred deliberately

- Frame `08` is a snapshot at 6 recorded / 3 queued events; runtime counts come
  from the loaded trip and the sealed outbox (the smoke's fresh trip starts at
  0 of 12).
- `Last synced`/`Last sync` prints the device's own outbox stamp, or `—` before
  the first send; the frame's `12:20` is an inspected snapshot.
- The PWA draws a `Cancel` dismiss control on the skip and sync sheets as well
  as the capture sheet (the frame draws `Cancel` only on the capture sheet);
  dismissal writes no row and does not change the ledger.
- Sync in W5-01 is a best-effort replay of sealed events that swaps the sealed
  trip for the server's refreshed `today` payload. W5-02 adds the queue sync
  handshake (`client_version`, 401/version pause, conflict suggestions, device
  revoke/wipe); see `103-105-rider-sync-states.md` and `66-devices.md`.
- `POST /dispatch/rider/stops/:stopId` accepts notes up to 500 characters and
  records `receivedBy` from the session actor; the frame does not draw a note
  control. The outbox sends `deviceId` and `localSeq` for W5-02 replay/conflict
  ordering.
- The handset UI is the PWA shell (`public/app.js`), not a separate native
  frontend; `app.js` remains a single static asset cached by `sw.js` (cache name
  bumped to `v2` so offline clients pick up the rider surface).

## Missing and invented

- **Missing:** none at the W5-01 scope; the interactive sign-in screen for `Forgot PIN · sign in` remains the access UI slice.
- **Invented:** none. `Cancel` on the skip and sync sheets is recorded in the divergences above; no ledger row is written on dismissal.
