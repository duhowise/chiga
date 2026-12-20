# 94 Record a vehicle — parity with `94 Record a vehicle` (frame 14264)

**Frames:** `94 Record a vehicle` (frame 14264; `designs/renders/94.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the
vehicle master contract. W0-04 delivered the generic PWA shell; the
interactive form lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 14264 — score 100, 0 findings; PNG `designs/renders/94.png` (2432 × 1200,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/dispatch/vehicles` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/VehicleStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Record a vehicle` · `Owner · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `Draft` · `On submit · GT-4521-24 · Tricycle` |
| Vehicle card | `Vehicle`: `Plate` `GT-4521-24`, `Type` `Tricycle`, `Capacity bags` `320`, `State` `Active` |
| Actions | `Record the vehicle`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `Plate` | yes | `plate` required, trimmed, max 32, unique case-insensitively; `Vehicle · plate required`, `plate too long`, `plate exists` (409) | present |
| `Type` | yes | `type` required, trimmed, max 40; `Vehicle · type required`, `type too long` | present |
| `Capacity bags` | yes | `capacityBags` required positive integer; `Vehicle · capacity invalid` for missing, zero or negative | present |
| `State` | yes | the create request has no state field: a recorded vehicle starts `Active`; `VehicleResponse` returns `active`; the form's `State` control is a read-only/display state for a new record | present (record fact); UI deferred |
| `On submit` banner | yes | banner previews plate and type; the create request carries plate, type and capacity and returns `201 VehicleResponse` | present (design); live preview UI deferred |
| `Record the vehicle` | yes | `POST /dispatch/vehicles`; malformed body `400 Vehicle · unreadable`; permission `Dispatch.Vehicles.Write` + CSRF; returns `201` | present (contract); UI deferred |
| `Cancel` | yes | link target is `48 Routes`; no write | present (design) |
| Permissions, CSRF and refusals | yes | anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; `Vehicle · …` state words on validation | present |

- **Missing:** interactive form rendering and the `State` control's editing
  semantics are deferred; there is no vehicle edit/deactivate endpoint in
  W1-04, so a recorded vehicle remains active for routing. Reading the master
  is available through `GET /dispatch/vehicles` and `GET /dispatch/vehicles/:plate`.
- **Invented:** none. `State` is not accepted as a create input because the
  frame is a new-vehicle form; no capacity unit other than bags or any
  maintenance field was added.

## Rework this forced

- `VehicleStore` validates plate, type and capacity before insert; the plate
  key is case-insensitive unique and capacity must be positive.
- `RouteStore` requires an active vehicle; `TripSnapshotStore` copies plate,
  type and capacity into a trip snapshot so editing a master later cannot
  rewrite a past trip.
- W1-04 added the W1-04 design verification identities (362 total), including
  the four vehicle controls, two actions and the `GT-4521-24 · Tricycle`
  submit banner; frame geometry and text did not change and `94.png` was
  re-exported at scale 2 and inspected 2026-12-17.
