# 48 Routes — parity with `48 Routes` (frame 3178) and `95 Record a route` (frame 15807)

**Frames:** `48 Routes` (frame 3178; `designs/renders/48.png`) · `95 Record a route` (frame 15807; `designs/renders/95.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the
versioned route, rider/vehicle assignment and ordered-stop contract. W0-04
delivered the generic PWA shell; the interactive configuration screen lands
with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 2512, 13036 — score 100, 0 findings; PNGs `designs/renders/48.png`
(2896 × 2992, scale 2) and `designs/renders/95.png` (2432 × 1848, scale 2)
re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner` for 48, `06 Documents` for 95.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/dispatch/routes`,
`GET /api/v1/tenants/:tenant/dispatch/routes/:name` and
`POST /api/v1/tenants/:tenant/dispatch/routes/:name/versions` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/RouteStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Routes · configuration` · `Ordered stops · rider · vehicle · weekday` · `2 routes · 21 stops · 2 vehicles` |
| Strip | `Routes` `2` `ASH-01 · ASH-02`; `Stops` `21` `12 + 9 · ordered`; `Vehicles` `2` `GT-4521-24 · GT-8832-22`; `Planned bags` `300` `the day's loaded bags` |
| Route columns | `Route`, `Rider`, `Vehicle`, `Weekday`, `Stops`, `First stop`, `Last stop`, `Version` |
| Route rows | `ASH-01 Ashaiman` · `Musah Ibrahim` · `GT-4521-24` · `Tuesday` · `12` · `Maame Serwaa Provisions` · `Community 22 Kiosk` · `v3 · 1 Nov 2026`; `ASH-02 Afienya` · `Kofi Ansah` · `GT-8832-22` · `Tuesday` · `9` · `Sebrepor Cold Store` · `Santeo Kiosk` · `v2 · 1 Nov 2026` |
| Route foot | `2 routes` · `2 riders` · `2 vehicles` · `21` |
| Stops section | `ASH-01 Ashaiman · the ordered stops`; columns `Seq`, `Customer`, `Planned`; 12 rows; foot `12` · `ordered list` · `300` |
| Actions | `Open the load sheet · ASH-01`, `Open customers`, `Record a vehicle`, `Record a route` |
| Linked 95 form | `Record a route` · `Draft · nothing posted`; banner `On submit · ASH-01 Ashaiman · v1`; fields `Name`, `Weekday`, `Rider`, `Vehicle`, `Effective from`; stops columns `Seq`, `Customer`, `Default bags` with sample rows `1 Maame Serwaa Provisions 12`, `2 Golden Spoon Chop Bar 8`, `3 Ashaiman Lorry Station Kiosk #4 30` (total `50`); actions `Record the route`, `Cancel` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and strip | yes | `RouteListResponse` returns `items`, `total`, `stops`, `vehicles` (distinct latest-version vehicles) and `plannedBags` (sum of latest-version stop `defaultBags`) | present |
| `Route` / `Weekday` | yes | `name` (required, max 120, unique case-insensitively) and `weekday` (`monday`–`sunday`, accepted case-insensitively or lower-case); response returns the lower-case canonical weekday | present |
| `Rider` / `Vehicle` | yes | latest version carries `riderCode`/`riderName` and `vehiclePlate`/`vehicleType`, joined from the W1-04 rider and vehicle masters; both must exist and be active | present |
| `Stops` / `First stop` / `Last stop` | yes | ordered `dispatch_route_stops` by `seq`; the list uses the latest version's count and first/last customer names; each stop has `sequence`, `customerCode`, `customerName`, `defaultBags` | present (derived) |
| `Version` | yes | `dispatch_route_versions` is append-only and monotonically numbered; each version returns `version`, `effectiveFrom`, optional `effectiveTo`, stop list, `createdBy`, `createdAt`; the frame's `v3 · 1 Nov 2026` label is a UI rendering of those facts | present (record facts); UI deferred |
| `Planned bags` | yes | an ordered stop's `defaultBags` is the planned bag count for that customer; route summary sums the latest version's stops | present |
| `Open the load sheet · ASH-01` | yes | link target is drawn; W3-01 `POST /dispatch/load-outs` captures this route version through `TripSnapshotStore`, and later route edits never rewrite the snapshot | present (contract); UI deferred |
| `Open customers` / `Record a vehicle` / `Record a route` | yes | link targets are drawn; `42 Customers`, `94 Record a vehicle` and `95 Record a route` are W1-04 screens; `POST /dispatch/routes` records route plus version `1` | present (design/contract); UI deferred |
| `Record a route` action | yes | `POST /dispatch/routes` with `name`, `weekday`, `riderCode`, `vehiclePlate`, `effectiveFrom`, optional `effectiveTo`, `stops`; returns `201 RouteResponse` | present |
| Version append | yes | `POST /dispatch/routes/:name/versions` appends the next version. A new `effectiveFrom` must be after the latest version's start; an open prior version is closed the day before the new start. A new start inside a closed prior window is refused `Route · version overlaps`; same/earlier start is `Route · version window invalid` | present |
| Linked 95 fields | yes | `Name → name`, `Weekday → weekday`, `Rider → riderCode`, `Vehicle → vehiclePlate`, `Effective from → effectiveFrom`; `stops[].customerCode` and `defaultBags` match `Customer` and `Default bags`; `Seq` is generated in order; optional `effectiveTo` is exposed on the record | present (record facts); UI deferred |
| Linked 95 `Add stop` / row controls | yes | the stops list is posted as an ordered array; the UI's add/remove controls have no separate endpoint | present (design); UI deferred |
| `Record the route` / `Cancel` | yes | `POST` creates the route and version `1`; `Cancel` and both links target `48 Routes`; no edit or delete endpoint exists | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | reads need `Dispatch.LoadOut.Read`, writes need `Dispatch.Routes.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed body `400 Route · unreadable`; refusals `Route · name required`, `name too long`, `weekday required`, `weekday invalid`, `rider required`, `rider not found` (404), `rider inactive`, `vehicle required`, `vehicle not found` (404), `vehicle inactive`, `effective from invalid`, `effective to invalid`, `window invalid`, `stops required`, `stop required`, `stop customer required`, `customer not found` (404), `customer inactive`, `stop bags invalid`, `stop duplicate`, `version window invalid`, `version overlaps`, `name exists` (409), `route not found`/`not found` (404) | present |

- **Missing:** the interactive route screen and 95 form rendering are
  deferred; the `Version` label and weekday display casing are UI formatting
  over present record facts. `TripSnapshotStore` is implemented in Core and
  W3-01 captures its snapshot through `POST /dispatch/load-outs`.
- **Invented:** none. `effectiveTo` is required by the window rule and is
  returned as a record field; `customerName`/`riderName`/`vehicleType` are
  joins for display, not stored duplicates; no load-out or ledger data was
  added to route configuration.

## Rework this forced

- `RouteStore` validates the whole version before writing: active rider,
  active vehicle, a `yyyy-MM-dd` start, optional end ≥ start, at least one
  stop, existing active customers, unique customer per version and
  non-negative default bags.
- Versions are append-only. `AddVersion` closes an open prior version the day
  before the new start and refuses a start inside a closed window, so a
  version's effective window is a real non-overlapping half-open plan.
- `TripSnapshotStore.Capture` copies route version, rider name, vehicle
  plate/type/capacity and customer names/bags into
  `dispatch_trip_snapshots`/`dispatch_trip_snapshot_stops`; `DispatchMastersTests`
  proves that a later rider rename and route version leave the first trip
  snapshot unchanged.
- W1-04 added the W1-04 design verification identities (362 total), including
  all eight route columns, both rows, route foot, three sample stop columns
  and rows, four actions, five route controls, three stop columns, sample stop
  total `50` and the linked load-sheet/customer/vehicle/route placements;
  frame geometry and text did not change and `48.png`/`95.png` were
  re-exported at scale 2 and inspected 2026-12-17.
