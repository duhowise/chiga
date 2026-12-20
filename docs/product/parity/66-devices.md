# 66 Devices · rider handsets — parity with `66 Devices · rider handsets` (frame 5174)

**Frames:** `66 Devices · rider handsets` (frame 5174; `designs/renders/66-devices.png`)

**Project:** Chiga · **Slice:** W5-02 · **Scope:** the rider-handset register,
revoke and wipe-on-next-connection contract. The interactive supervisor screen
lands with the UI slice; the rider handset states that consume revoke/wipe are
`103`–`105`.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 4749 — 0 findings; PNG `designs/renders/66-devices.png` (2896 × 1192,
scale 2) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/dispatch/devices`,
`POST /api/v1/tenants/:tenant/dispatch/devices/:deviceId/revoke`,
`POST /api/v1/tenants/:tenant/dispatch/rider/devices`,
`POST /api/v1/tenants/:tenant/dispatch/rider/devices/:deviceId/wiped` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/RiderHandsetStore.cs`
(`ListDevices`, `RevokeDevice`, `RegisterDevice`, `AcknowledgeWipe`, `Sync`);
smoke `node scripts/smoke-rider.mjs`; unit tests `RiderSyncTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Devices` · `Rider handsets · last seen and wipe` · `As of 18:40 · 2 devices` |
| Table columns | `Device`, `Rider`, `Last seen`, `State` |
| Table rows | `dev-musah-01` · `Musah Abdulai` · `13 Dec 12:20` · `Active`; `dev-kofi-01` · `Kofi Ansah` · `13 Dec 12:18` · `Active` |
| Table foot | `2 devices` · `2 active` |
| Action | `Revoke · wipe on next connection` |
| Rule note | `A revoked device keeps no queue · no cached trip · no old device id` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and count chip | `Devices` / `As of 18:40 · 2 devices` | `RiderDeviceListResponse.total` and `active`/`revoked`/`wiped` counts; the `As of` chip is UI rendering | present (contract) |
| `Device` column | `dev-musah-01` | `deviceId` is the handset-generated `dev-` id (max 80), unique primary key | present |
| `Rider` column | `Musah Abdulai` | `riderCode`/`riderName` resolved from the linked rider (`dispatch_riders.account_login`); a device id belonging to another rider is refused `422 Device · not on rider` | present |
| `Last seen` column | `13 Dec 12:20` | `lastSeenLabel` formatted `d MMM HH:mm` from the last sync/registration/wipe time; `—` before any contact | present |
| `State` column | `Active` | `stateLabel`: `Active` · `Revoked` (no wipe) · `Revoked · wipe on next connection` (`wipeRequested`) · `Wiped` | present |
| Table foot totals | `2 devices` · `2 active` | `total`, `active`, `revoked`, `wiped` computed from the rows (smoke: 3 total · 1 active · 1 revoked · 1 wiped after two revokes and one wipe) | present |
| `Revoke · wipe on next connection` | outline action | `POST /dispatch/devices/:deviceId/revoke` body `{ wipe: true }` sets `status:'revoked'`, `revokedAt`, `revokedBy`, `wipeRequested:true`; `{ wipe: false }` stores `Revoked` with `wipeRequested:false`; repeat `409 Device · already wiped`; unknown `404 Device · not found` | present (contract); UI deferred |
| Rule note | `A revoked device keeps no queue · no cached trip · no old device id` | the next sync from a revoked device answers `deviceState:'revoked'`, `wipe:true`, `message:'Device · revoked'`, refuses every queued event `device_revoked` without applying it, and the handset wipes queue, trip and device id (`104`) | present |
| Wipe acknowledgement | not drawn (network act) | `POST /dispatch/rider/devices/:deviceId/wiped` (`Rider.Stops.Write` + CSRF) sets `status:'wiped'`, `wipedAt`; idempotent on repeat; `409 Device · not revoked` on an active device; a wiped device syncs as `deviceState:'wiped'`, `wipe:false`; re-register is `422 Device · revoked` | present (contract) |
| Device registration | not drawn | `POST /dispatch/rider/devices` registers/re-labels a handset (`201 RiderDeviceResponse`); a sync with a supported version registers the device it names; stale versions register nothing | present (contract) |
| Supervisor can act | page `02 Supervisor` with the supervisor rail and an enabled action | list is permitted to `Dispatch.Riders.Write` or `Dispatch.LoadOut.Read`; revoke to `Dispatch.Riders.Write` or `Dispatch.LoadOut.Write` (the supervisor's dispatch write bridge, same pattern as the settlement write bridge); QA, accountant and rider are refused `403 Access · not permitted`; owner revokes via `Dispatch.Riders.Write` | present |
| Live data | `2 devices` snapshot | smoke reads the live list after one sync (1 active), two devices (2 active), supervisor revoke + wipe (1 wiped), owner no-wipe revoke + new registration (3 total) | present |

- **Missing:** the interactive devices screen is deferred to the UI slice; the
  `As of 18:40` chip and the drawn table's two sample rows are rendering.
- **Invented:** none. The device register is one table keyed by `device_id`; a
  device is a handset, not a login, and revoke does not touch the rider or any
  posted event.

## Rework this forced

- Migration `0026 rider_sync` adds `dispatch_rider_devices` (device id, rider
  code/name, label, platform, app version, status, registered/last-seen,
  revoke and wipe fields) and append-only `dispatch_rider_stop_suggestions`
  (conflict suggestions with winner snapshot) — 93 schema-owned tables.
- `RiderHandsetStore.Sync` registers the calling device, applies events in
  order, keeps the first receipt for a stop, stores a later competing event as
  one append-only suggestion, and refuses a revoked/wiped device before any
  write.
- The devices endpoints were put behind the supervisor bridge
  (`Dispatch.LoadOut.Read` / `Dispatch.LoadOut.Write` or
  `Dispatch.Riders.Write`) so the frame's `02 Supervisor` rail and its
  `Revoke · wipe on next connection` action are real for that role; the
  first pass used `Dispatch.Riders.Write` only and would have shown a
  supervisor an action the server refuses.
- `designs/build.py` now binds the frame's rows, footer, action and note to
  `DEVICE_ROWS`/`DEVICE_FOOT`/`DEVICE_ACTION`/`DEVICE_NOTE` and checks the
  two-active total plus the page placement (623 identities).
