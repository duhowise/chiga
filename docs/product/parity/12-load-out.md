# 12 Load-out — parity with `12 Load-out` (frame 3684)

**Frames:** `12 Load-out` (frame 3684; `designs/renders/12.png`)

**Project:** Chiga · **Slice:** W3-01, completed by W3-04 decision · **Scope:** design-slice plus the
route-version snapshot, FEFO batch allocation, load-out document and credit
reservation gate. The credit-override decision is live from W3-04; the
interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
the `12 Load-out` frame (page `02 Supervisor`); PNG `designs/renders/12.png`
(2896 × 2248, scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST
/api/v1/tenants/:tenant/dispatch/load-outs` and `GET
/api/v1/tenants/:tenant/dispatch/load-outs/:tripNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/LoadOutStore.cs`;
decision route `POST /api/v1/tenants/:tenant/approvals/credit/:requestNo/decision`
in `src/Chiga.Core/ApprovalStore.cs`; smoke `node scripts/smoke-approvals.mjs`;
tests `ApprovalTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Load-out · T-1201-A` · `Musah Ibrahim · GT-4521-24 · ASH-01 Ashaiman · 1 Dec 2026` · chip `Cut-off · 06:40` |
| Top cells | `Vehicle` `GT-4521-24` (`Kia truck · 1 000 bags a day`); `Stops` `12` (`ASH-01 Ashaiman · Tuesday`); `Bags planned` `300` (`all from B-0412-A`); `Credit requested` `GH¢240.00` (`20 bags on account`); `Batch` `B-0412-A` (`FEFO · expires 1 Mar 2027`) |
| Stop table | columns `Stop`, `Planned`, `Credit bags`, `Credit`, `Gate`; rows `Maame Serwaa Provisions 25 12 144.00 13 blocked · 12 approved`, `Golden Spoon Chop Bar 30 8 96.00 8 approved · 54.00 left`, then ten `cash at the stop` rows (`Kiosk Ama 20`, `Market Stall 14 24`, `Nii Armah Provisions 12`, `Sister Efua 10`, `Tema Station Kiosk 30`, `Alhaji Fuseini 25`, `Mama Adjei 20`, `Official Town Shop 40`, `Zongo Junction Store 36`, `Community 22 Kiosk 28`); foot `Total` `300` `20` `240.00` |
| Gate card | `Credit gate · GH¢`: `Limit · Maame Serwaa` `200.00`; `Blocked · 13 bags` `156.00`; `Over limit` `100.00` (note `13 bags cannot load on credit`); `Approved · 12 bags` `144.00`; `Still available` `56.00`; `Limit · Golden Spoon` `150.00`; `Approved · 8 bags` `96.00`; `Still available` `54.00`; note `Blocked · loads on payment at the stop` |
| Actions | `Owner approval · 13 bags` (disabled) · `Confirm load-out · 300 bags` (disabled); foot `Gate · at load-out and at the stop` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, route version, rider and vehicle snapshot | yes | `LoadOutResponse` returns `tripNo`, `businessDate`, `routeName`, `routeVersion`, `riderCode`, `riderName`, `vehiclePlate`, `vehicleType`, `vehicleCapacityBags` from the immutable `dispatch_trip_snapshots` row captured for the trip | present (contract) |
| Top cells and batch FEFO | yes | `plannedBags` 300, total credit 20 bags / 240.00 minor, batch row `B-0412-A` 300 bags with expiry and unit cost; batches are released, non-recalled and ordered by expiry then code | present (contract) |
| Stop table and gate words | yes | `stops[]` carries `sequence`, customer, `plannedBags`, `creditBags`, `creditMinor`, `cashBags`, `cashMinor`, `creditLimitMinor`, `creditDays`, `creditRequestBags`, `blockedBags`, `blockedMinor`, `overLimitMinor`, `stillAvailableMinor`, `gateStatus` and `pendingRequestNo`; Maame is `pending_approval` with 12 credit bags, 13 blocked, over `100.00`, available `56.00`; Golden is `approved` with 8 credit bags and `54.00` left; other stops are `cash_at_stop` | present (contract; gate words are assembled from these fields) |
| Gate card and pending request | yes | `creditRequests[]` returns `CR-0001` with limit `200.00`, already on credit 12 bags / `144.00`, requested 13 bags / `156.00`, limit used after `300.00`, over limit `100.00`, status `pending`, source `load_out` | present (contract) |
| `Owner approval · 13 bags` | yes | a pending credit request is created and the load-out is not confirmable; owner `Dispatch.CreditOverride.Decide` + CSRF writes append-only `AD-0001`-style decision and `ReadLoadOut` projects approval to cash at the stop (blocked 0, residual cash, gate `approved`, load-out `ready`/confirmable) or decline to `cash_at_stop` with the limit unchanged; self-approval refused | present (contract); UI button deferred |
| `Confirm load-out · 300 bags` | yes | `POST /dispatch/load-outs/:tripNo/confirm` succeeds only when `status` is `ready`; a pending approval is refused `422 Load-out · approval pending` and a repeat `409 Load-out · already loaded` | present (contract); UI deferred |
| Permissions, CSRF and refusals | no separate frame | reads `Dispatch.LoadOut.Read`; writes `Dispatch.LoadOut.Write` + CSRF; anonymous `401 Session · signed out`; owner/accountant write `403 Access · not permitted`; malformed `400 Load-out · unreadable`; duplicate `409 Load-out · exists`; missing `404 Load-out · not found`; over-limit `422 Load-out · credit limit exceeded`; batch shortage `422 Load-out · batch stock insufficient`; missing price `422 Load-out · price required`; route missing `404 Load-out · route not found` | present |
| Appointment / navigation | yes | `Confirm load-out` links to `05 Daily dispatch` (W3-02); the link is design-only until the UI slice | present (design): frame navigation targets exist |

- **Missing (recorded, owning slice):** interactive screen and controls (UI
  slice). Daily dispatch confirmation target is live from W3-02. Rider offline
  pending capture is W5-01; the request stores `source: offline` for it.
- **Invented:** none. The load-out is one document over the immutable trip
  snapshot and the append-only load-out batch reservation; no second stock
  ledger or money ledger is created.

## Rework this forced

- `LoadOutStore.Create` validates every stop and route-version snapshot before
  writing anything, then allocates released batches FEFO and reserves approved
  credit per stop against the customer's dated limit (`configuration_credit_terms`
  when in force, otherwise the customer's carried limit).
- Credit reservations are cumulative across open load-outs: a second load-out
  for the same customer sees the first load-out's reserved credit. A planned
  credit value over the remaining limit is refused `422 Load-out · credit limit
  exceeded` without writing a load-out or trip snapshot.
- A blocked extra credit request leaves the load-out `pending_approval` with a
  `CR-0001` request; `Confirm` refuses it until an owner credit decision
  exists. W3-04 projects an approved request to cash at the stop (13 cash bags
  / 156.00, load-out `ready`, `Confirm` succeeds) and a declined request to
  gate `cash_at_stop` without changing the limit; `smoke-approvals.mjs` proves
  both.
- `node scripts/smoke-loadout.mjs` proves the 300-bag / 20-credit /
  144.00+156.00 arithmetic, `CR-0001`, FEFO `B-0412-A`, over-limit refusal and
  route-version snapshot preservation after a later route version.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
