# 95 Record a route — parity with `95 Record a route` (frame 13036)

**Frames:** `95 Record a route` (frame 13036; `designs/renders/95.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the
route-with-first-version contract. W0-04 delivered the generic PWA shell; the
interactive form lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 13036 — score 100, 0 findings; PNG `designs/renders/95.png` (2432 × 1848,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/dispatch/routes` and
`POST /api/v1/tenants/:tenant/dispatch/routes/:name/versions` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/RouteStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Record a route` · `Owner · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `Draft` · `On submit · ASH-01 Ashaiman · v1` |
| Route card | `Route`: `Name` `ASH-01 Ashaiman`, `Weekday` `Tuesday`, `Rider` `Musah Ibrahim`, `Vehicle` `GT-4521-24`, `Effective from` `1 Dec 2026` |
| Stops card | `Stops` · `Add stop`; columns `Seq`, `Customer`, `Default bags`; rows `1 Maame Serwaa Provisions 12`, `2 Golden Spoon Chop Bar 8`, `3 Ashaiman Lorry Station Kiosk #4 30`; total `50` |
| Actions | `Record the route`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `Name` | yes | required, trimmed, max 120, unique case-insensitively; `Route · name required`, `name too long`, `name exists` (409) | present |
| `Weekday` | yes | required, `monday`–`sunday`, case-insensitive input stored lower-case; `Route · weekday required`, `weekday invalid` | present |
| `Rider` | yes | select over active riders via `riderCode`; empty `rider required`, unknown `rider not found` (404), inactive `rider inactive` (422); response joins `riderName` | present |
| `Vehicle` | yes | select over active vehicles via `vehiclePlate`; empty `vehicle required`, unknown `vehicle not found` (404), inactive `vehicle inactive` (422); response joins `vehicleType` | present |
| `Effective from` | yes | required `yyyy-MM-dd`; `Route · effective from invalid`; optional `effectiveTo` must be ≥ start (`window invalid`) | present |
| Stops `Seq` | yes | generated as `1..n` in the posted array order; stops are returned ordered by `sequence` | present (generated) |
| Stops `Customer` | yes | select over customers via `customerCode`; empty `stop customer required`, unknown `customer not found` (404), inactive `customer inactive`; duplicate `stop duplicate`; response joins `customerName` | present |
| Stops `Default bags` | yes | non-negative integer `defaultBags`; negative `stop bags invalid`; sample rows sum `12 + 8 + 30 = 50` | present |
| Stops count / `Add stop` | yes | at least one stop required (`stops required`); repeated `stop required`; the form posts the complete ordered stop list, so `Add stop` has no separate endpoint | present (contract); UI deferred |
| `On submit` banner | yes | the banner previews route name and `v1`; the create request writes route + version `1` and returns `201 RouteResponse` | present (design/contract) |
| `Record the route` | yes | `POST /dispatch/routes`; malformed body `400 Route · unreadable`; permission `Dispatch.Routes.Write` + CSRF; returns `201` | present (contract); UI deferred |
| Later versions | yes | `POST /dispatch/routes/:name/versions` appends version `n`; same/earlier start is `version window invalid`, a start inside a closed prior window is `version overlaps`; an open prior version is closed the day before the new start | present |
| `Cancel` | yes | link target is `48 Routes`; no write | present (design) |
| Permissions, CSRF and refusals | yes | anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; all validation refusals use the `Route · …` state words | present |

- **Missing:** the interactive form rendering, `Add stop`/row-removal
  controls and live draft banner preview are deferred; `Effective from` is
  entered as a date (the frame's `1 Dec 2026` is the display form of
  `2026-12-01`). The load sheet opened from `48 Routes` is W3.
- **Invented:** none. Stops carry only sequence, customer and default bags;
  route version windows are the existing effective-dated pattern, not a new
  concept; no day-of-delivery or settlement field was added.

## Rework this forced

- `RouteStore.Create` writes the route identity plus version `1` and its
  ordered stops only after validating every field, rider, vehicle and
  customer; the route name is unique case-insensitively.
- Version append is a real temporal edit: an open prior version closes the
  day before the new `effectiveFrom`; a new version inside a closed window is
  refused `422 Route · version overlaps`; versions are returned newest first
  and never rewritten.
- W1-04 added the W1-04 design verification identities (362 total), including
  the five route controls, three stop columns, three sample stops and total
  `50`, two actions and the `ASH-01 Ashaiman · v1` submit banner; frame
  geometry and text did not change and `95.png` was re-exported at scale 2 and
  inspected 2026-12-17.
