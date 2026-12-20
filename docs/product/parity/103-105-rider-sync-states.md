# Rider · sync paused, device revoked and stop conflict — parity with `103 Rider · sync paused` (frame 10774) and `104 Rider · device revoked` (frame 10795) and `105 Rider · stop conflict` (frame 10822)

**Frames:** `103 Rider · sync paused` (frame 10774; `designs/renders/103-rider-sync-paused.png`) · `104 Rider · device revoked` (frame 10795; `designs/renders/104-rider-device-revoked.png`) · `105 Rider · stop conflict` (frame 10822; `designs/renders/105-rider-stop-conflict.png`)

**Project:** Chiga · **Slice:** W5-02 · **Frames:** `103 Rider · sync paused`
(id 10774, 400 × 584), `104 Rider · device revoked` (id 10795, 400 × 484) and
`105 Rider · stop conflict` (id 10822, 400 × 512), all on page `05 Rider`.
Scale-2 renders: `103-rider-sync-paused.png` (800 × 1168),
`104-rider-device-revoked.png` (800 × 968) and `105-rider-stop-conflict.png`
(800 × 1024).
**Frame evidence:** audited, measured and overlap-checked per frame in the
W5-02 design gate; exported at scale 2 and inspected 2026-12-18.
**Surface:** `src/Chiga.Worker/public/app.js` rider sync block
(`riderFlushQueue` 401/version pause, `riderHandleRevoked`,
`riderDismissConflict`, `renderRiderPaused`, `renderRiderConflict`,
`renderRiderRevoked`, `riderWipeHandset`), CSS `.rider-sync-paused`,
`.rider-stop-conflict`, `.rider-device-revoked`, `.rider-pause-card`,
`.rider-revoked-card` in `src/Chiga.Worker/public/app.css`; server
`src/Chiga.Core/RiderHandsetStore.cs` (`Sync`, `RevokeDevice`,
`AcknowledgeWipe`, `BuildConflictResult`).

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| `103` header | `ASH-01 · T-1201-A` · `Musah Ibrahim · GT-4521-24` · `Sync · paused · 3 queued` |
| `103` body | `Sync paused` · card `Session · expired` / `Queue kept · 3 events · nothing dropped` / `Sign in` · card `Update · required` / `Reload accepts the new build · queue kept` / `Reload` |
| `103` foot | `Last synced · 12:20` · `3 events queued · paused` |
| `104` header | `ASH-01 · T-1201-A` · `Musah Ibrahim · GT-4521-24` · `Device · revoked` |
| `104` body | `Device revoked` · card `Queue — Cleared` · `Cached trip — Cleared` · `Device id — Dropped` · `Posted events stand` · `Sign in` |
| `104` foot | `Revoked · wipe on next connection` · `3 events unsynced · device_loss` |
| `105` header | `ASH-01 · T-1201-A` · `Musah Ibrahim · GT-4521-24` · `Conflict · Stop 6` |
| `105` body | `Stop 6 · two devices` · card `Sister Efua` / `Recorded` / `10 bags · GH¢120.00 cash · stop 6` · note `Earlier receipt wins · late one kept as a suggestion` · `Dismiss` |
| `105` foot | `Kept as a suggestion` · `Last synced · 12:20` |

## Verdict — `103 Rider · sync paused`

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Paused header and chip | `ASH-01 · T-1201-A` / `Musah Ibrahim · GT-4521-24` / `Sync · paused · {n} queued` | `riderTripHead(`Sync · paused · ${queue} queued`)` over the cached trip header | present |
| Heading | `Sync paused` | same word | present |
| 401 / expired session card | `Session · expired` · `Queue kept · 3 events · nothing dropped` · `Sign in` | a `401` from `/dispatch/rider/sync` sets `pause = 'auth'`; card renders the same title/line; `Sign in` navigates to `/login`; sealed outbox records are untouched and stay `n` | present |
| Out-of-range build card | `Update · required` · `Reload accepts the new build · queue kept` · `Reload` | `clientVersionSupported:false` or `paused:true` (`pauseReason:'version'`) sets `pause = 'version'`; card renders the same title/line; `Reload` reloads the shell against the new build | present |
| Foot | `Last synced · {t}` · `{n} events queued · paused` | `riderState.lastSynced` or `—`; queue length from the sealed outbox | present |
| Both pause cards at once | frame stacks the session card and the update card | code draws one card — the cause that paused this queue | divergence, kept — one cause per pause; both wordings are present |
| Queue kept whole | `Queue kept · 3 events · nothing dropped` | paused responses stop before any local delete; unit test asserts stop 2 stays `to_record` and no device row is written; Playwright asserts the two sealed records remain after both pause causes | present |

## Verdict — `104 Rider · device revoked`

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Revoked header and chip | `Device · revoked` | `riderTripHead('Device · revoked', cached header)` | present |
| Heading | `Device revoked` | same words | present |
| Wipe card | `Queue — Cleared` · `Cached trip — Cleared` · `Device id — Dropped` · `Posted events stand` | `riderWipeHandset(false)` clears sealed outbox, sealed trip, conflict records, vault meta and `deviceId`; posted events stay because nothing on the server is deleted | present |
| `Sign in` | primary action | navigates to `/login` | present |
| Foot | `Revoked · wipe on next connection` · `{n} events unsynced · device_loss` | `lostQueueCount` is the pre-wipe outbox length; label is the frame's own word; server device state label is `Revoked · wipe on next connection` | present |
| Wipe acknowledgement | not drawn (network act) | the handset posts `POST /dispatch/rider/devices/:deviceId/wiped` before the local purge settles; the purge never waits on the acknowledgement | present (contract) |
| Revoke acts on post | not drawn beyond the foot | a sync from a revoked device answers `wipe:true`, `deviceState:'revoked'`, `message:'Device · revoked'`, every queued event refused `device_revoked` and no event applied | present (contract) |

## Verdict — `105 Rider · stop conflict`

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Conflict header and chip | `Conflict · Stop 6` | `riderTripHead(`Conflict · Stop ${sequence}`)` | present |
| Heading | `Stop 6 · two devices` | same words from `conflict.sequence` | present |
| Winner stop card | `Sister Efua` · `Recorded` · `10 bags · GH¢120.00 cash · stop 6` | customer name, `Recorded` state word and the server's `winnerRecordedLabel` | present |
| Suggestion note | `Earlier receipt wins · late one kept as a suggestion` | server `message`; same default in the renderer | present |
| `Dismiss` | primary action | deletes the sealed `conflict.<clientEventId>` record locally and opens the next conflict or the handset; the server suggestion row stands | present |
| Foot | `Kept as a suggestion` · `Last synced · {t}` | same words; `riderState.lastSynced` | present |
| Late event is a suggestion, not a second stop | implicit in `Earlier receipt wins` | server `BuildConflictResult` keeps the winner receipt, appends one `dispatch_rider_stop_suggestions` row (`kept_as_suggestion`), refuses nothing, and replays duplicate without a second row; today's recorded count does not move | present |
| Dismissed conflict stays dismissed | not drawn | local sealed conflict record is deleted; the server suggestion row remains for the owner | present (contract) |

## What the network proves

`node scripts/smoke-rider.mjs` (`RIDER SMOKE PASS`) proves on a fresh tenant:

- `POST /dispatch/rider/sync` rejects anonymous (`401`), no-CSRF (`403 Access ·
  not permitted`), owner (`403`, no `Rider.Stops.Write`) and malformed JSON
  (`400 Sync · unreadable`).
- A stale `clientVersion: '0.9.0'` returns `200` with
  `clientVersionSupported:false`, `paused:true`, `pauseReason:'version'`,
  `queueKept:true`, `message:'Update · required'`,
  `supportedVersions:'1.3.0, 1.4.0'`, `accepted:0`, `results:[]`, `today:null`;
  stop 2 stays `to_record` and no device row is written.
- A `1.4.0` sync registers `dev-01`, records stop 2 cash `8 bags · GH¢96.00`
  and stop 5 skip (`Owner absent`) — `accepted:2`, `results` carry `recorded`
  and `skipped`, today reads `3 of 12 stops recorded` with cash `216.00` and
  MoMo `24.00`. `GET /dispatch/devices` lists one active device
  (`R-001 Musah Ibrahim`, label `Musah handset`, `web`, `1.4.0`); supervisor
  reads the list, rider and QA are refused `403`.
- Replaying the same sync answers `duplicate:2`, `accepted:0` and unchanged
  today. A second device `dev-02` posting the same stop answers
  `conflicts:1`, result `stop_outcome_conflict` / `Stop 2 · two devices` /
  `Earlier receipt wins · late one kept as a suggestion`, winner `dev-01`,
  `winnerRecordedLabel: 8 bags · GH¢96.00 cash · stop 2`; its replay answers
  `conflicts:1`, `duplicate:1` (one suggestion row); today does not move.
- Supervisor revoke `dev-02` with `{ wipe:true }` returns `status:'revoked'`,
  `stateLabel:'Revoked · wipe on next connection'`, `wipeRequested:true`.
  A sync from `dev-02` answers `deviceState:'revoked'`, `wipe:true`,
  `queueKept:false`, `message:'Device · revoked'`, the queued stop 9 event
  refused `device_revoked`, `today:null`, and stop 9 stays uncaptured.
  `POST /dispatch/rider/devices/dev-02/wiped` returns `wiped` / `Wiped`
  (idempotent on repeat; `409 Device · not revoked` on an active device;
  a wiped device syncs as `deviceState:'wiped'`, `wipe:false`;
  re-register `422 Device · revoked`; revoke again `409 Device · already
  wiped`).
- Owner revoke `dev-01` with `{ wipe:false }` stores `Revoked` with
  `wipeRequested:false`; its next sync refuses the event with `wipe:false`.
  The final device list is 3 devices — 1 active, 1 revoked, 1 wiped.
- `tests/Chiga.Tests/RiderSyncTests.cs` (5 tests, 122 total) proves the same
  store paths plus append-only refusal/replay (`evt-lose-6` writes exactly one
  suggestion row), device label/limit refusals (`Device · id required`,
  `Device · label too long`) and the `401`-equivalent pause semantics.

## What the browser proves

`node scripts/run-pwa-tests.mjs` (7 Playwright tests, all passing):

- With two events sealed offline and the sync endpoint answering `401`, the
  handset shows `Sync · paused · 2 queued`, `Sync paused`,
  `Session · expired`, `Queue kept · 2 events · nothing dropped`, `Sign in` and
  `2 events queued · paused`, sends `clientVersion: '1.4.0'` and a `dev-` id,
  and keeps the two sealed records. After unlock, an unsupported-version reply
  shows `Update · required`, `Reload accepts the new build · queue kept` and
  `Reload`, still with two sealed records.
- A conflict reply shows `Conflict · Stop 1`, `Stop 1 · two devices`,
  `Sister Efua`, `Recorded`, `10 bags · GH¢120.00 cash · stop 1` and
  `Earlier receipt wins · late one kept as a suggestion`; the late event is
  stored as a sealed `conflict.` record (not an outbox event); `Dismiss`
  clears it and returns to `1 of 2 stops recorded` with Sister Efua
  `Recorded`.
- A revoked reply (`wipe:true`, `deviceState:'revoked'`) shows
  `Device · revoked`, `Device revoked`, `Queue` / `Cached trip` / `Device id`
  `Cleared`/`Dropped`, `Posted events stand`,
  `Revoked · wipe on next connection`, `1 events unsynced · device_loss` and
  `Sign in`; the handset posts the wipe ack to
  `/dispatch/rider/devices/<deviceId>/wiped` and leaves IndexedDB `meta` and
  `records` empty.

## Divergences and deferred deliberately

- Frame `103` stacks the `Session · expired` card and the `Update · required`
  card on one phone; the PWA draws the one card that caused the pause. Both
  wordings, the chip and both footer lines are present.
- The wipe acknowledgement is a network act with no drawn control; it runs
  after the server's revoked sync and never blocks the local purge.
- The desktop devices screen (`66`) is the supervisor's view of the same
  server records; the rider handset only knows its own state (`104`).
- The owner's decision on the pending credit request (`102`, `W3-04`) is
  separate from the conflict suggestion (`105`).

## Missing and invented

- **Missing:** none at the W5-02 scope; the interactive sign-in screen remains the access UI slice.
- **Invented:** none. Pause shows the one card that caused it (frame 103 stacks both states); the wipe acknowledgement is a network act with no drawn control.
