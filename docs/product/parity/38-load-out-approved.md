# 38 Load-out · approved — parity with `38 Load-out · approved` (frame 4825)

**Frames:** `38 Load-out · approved` (frame 4825; `designs/renders/38.png`)

**Project:** Chiga · **Slice:** W3-01 design, completed by W3-04 decision · **Scope:**
design-slice plus the live approved-load projection. The owner credit-override
decision releases the 13 blocked bags to cash at the stop; the interactive
screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
the `38 Load-out · approved` frame (page `02 Supervisor`); PNG
`designs/renders/38.png` (2896 × 2280, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/dispatch/load-outs/:tripNo`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/LoadOutStore.cs`;
decision route `POST /api/v1/tenants/:tenant/approvals/credit/:requestNo/decision`
in `src/Chiga.Core/ApprovalStore.cs`; smoke `node scripts/smoke-approvals.mjs`;
tests `ApprovalTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Load-out · T-1201-A` · `Musah Ibrahim · GT-4521-24 · ASH-01 Ashaiman · 1 Dec 2026` · chip `Approved 06:52 · loading` |
| Top cells | `Vehicle` `GT-4521-24` (capacity); `Stops` `12`; `Bags planned` `300`; `Cash at the stop` `GH¢156.00` (`13 bags · stop 1`); `On credit` `GH¢240.00` (`20 bags within limits`); `Batch` `B-0412-A` (`FEFO · expires 1 Mar 2027`) |
| Stop table | columns `Stop`, `Planned`, `Credit bags`, `Credit`, `Gate`; Maame `25 12 144.00 12 approved · 13 cash at stop`; Golden `30 8 96.00 8 approved · 54.00 left`; ten `cash at the stop` rows; foot `Total` `300` `20` `240.00` |
| Gate card | `Credit gate · GH¢`: `Limit · Maame Serwaa` `200.00`; `Approved · 12 bags` `144.00`; `Cash at the stop · 13 bags` `156.00`; `Over limit` `0.00`; `Still available` `56.00`; `Limit · Golden Spoon` `150.00`; `Approved · 8 bags` `96.00`; `Still available` `54.00`; `Check 144.00 + 156.00 = 300.00 · 25 bags` |
| Actions | `Approved by owner · 06:52` (spent) · `Confirm load-out · 300 bags` (primary); foot `Credit limits · 2 of 2 stops inside the limit` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Approved header and route/vehicle snapshot | yes | `LoadOutResponse.status`/`confirmable` and the immutable route/rider/vehicle snapshot fields; `status` is `ready` when no stop is blocked and becomes `loaded` on confirm | present (contract) |
| Top cells: cash at stop, on credit and total planned | yes | `cashBags`/`cashMinor` (stop cash + other stops), `creditBags`/`creditMinor` (total trip credit 20 bags / `240.00`) and `plannedBags`; a stop with 12 credit + 13 cash has `creditMinor=14_400` and `cashMinor=15_600` | present (contract) |
| Gate card and over-limit clear | yes | stop `creditLimitMinor`, `creditBags`, `creditMinor`, `cashBags`, `cashMinor`, `blockedBags=0`, `overLimitMinor=0`, `stillAvailableMinor=5_600`; Golden `stillAvailableMinor=5_400` | present (contract) |
| `Check 144.00 + 156.00 = 300.00 · 25 bags` | yes | `checks[]` returns the exact label and value `300.00` (holds) when the approved credit plus cash/blocked amount equals the stop's planned value | present (contract) |
| `Approved by owner · 06:52` / approved state | yes | owner `Dispatch.CreditOverride.Decide` approval writes append-only `AD-0001`-style decision; `LoadOutStore.ReadLoadOut` projects blocked 13 bags to cash at the stop (0 blocked, 13 cash bags / 156.00), status `ready`, confirmable true, request status `approved`; `Confirm` can then load it | present (contract); interactive button UI deferred |
| `Confirm load-out · 300 bags` | yes | `POST .../load-outs/:tripNo/confirm` confirms a `ready` load-out and returns `status: loaded` with `confirmedBy`; it refuses `pending_approval` (`422 Load-out · approval pending`) and repeats (`409 Load-out · already loaded`) | present (contract); UI deferred |
| No over-limit load | no separate frame | approved credit is capped by the customer limit; over-limit planned credit is refused `422 Load-out · credit limit exceeded`; cumulative reservations across load-outs are read before approval | present |
| Navigation to daily dispatch | yes | `Confirm load-out` targets `05 Daily dispatch` in the design; the live daily route is W3-02 and reads the confirmed load-out | present (contract); UI navigation deferred |

- **Missing (recorded, owning slice):** interactive screen and controls (UI
  slice). The `75` money-transfer frame is unrelated and remains W4-01.
- **Invented:** none. The approved arithmetic is the same load-out document and
  one credit reservation per stop; no second ledger or rewritten movement is
  made.

## Rework this forced

- `LoadOutStore` keeps the gate arithmetic explicit: planned credit within the
  dated limit leaves `stillAvailableMinor` (56.00 for Maame, 54.00 for Golden),
  and an extra request creates a pending `CR-0001` rather than silently
  approving over the limit. W3-04 appends the owner decision and projects the
  blocked bags to cash-at-stop; `node scripts/smoke-approvals.mjs` proves the
  approved load-out is `ready`, confirmable, and pays 144.00 credit + 156.00
  cash = 300.00 for the 25-bag stop.
- `LoadOutTests` and `scripts/smoke-loadout.mjs` prove the exact
  `Check 144.00 + 156.00 = 300.00 · 25 bags` label and both stops' headroom;
  the smoke also proves a `ready` load-out can be confirmed and then refuses a
  repeat confirm.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
