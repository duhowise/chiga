# Variance resolution — parity with `Variance resolution` (frame 11958)

**Frames:** `Variance resolution` (frame 11958; `designs/renders/variance-resolution.png`)

**Project:** Chiga · **Slice:** W3-04 · **Scope:** new decision sheet plus the
live owner variance-resolution contract. Interactive form wiring is the UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
the new `Variance resolution` frame (page `06 Documents`); PNG
`designs/renders/variance-resolution.png` (2432 × 1526, scale 2) exported and
inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft` (heights re-pinned with the new frame; 119 frames).
**Worker evidence:** `POST /api/v1/tenants/:tenant/approvals/variance/:tripNo/resolve`
and `GET /api/v1/tenants/:tenant/approvals/decisions/:decisionNo` backed by
`src/Chiga.Core/ApprovalStore.cs`; settlement projection in
`src/Chiga.Core/SettlementStore.cs`; daily projection in
`src/Chiga.Core/DispatchOpsStore.cs`; smoke `node scripts/smoke-approvals.mjs`;
tests `ApprovalTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Variance resolution · T-1201-B` · `Kofi Ansah · GT-8832-22 · ASH-02 Afienya · 1 Dec 2026` · `Posted 18:05 · awaiting owner` |
| Banner | `Awaiting owner` · `Variance −GH₵85.00 · Cash short against Kofi Ansah` |
| Variance card | `Variance · GH₵`: `Value loaded out` `2,640.00`, `Cash collected` `1,900.00`, `MoMo · MTN` `475.00`, `Credit invoiced` `0.00`, `Unsold returned` `180.00`, `Accounted` `2,555.00`, `Variance` `−85.00`; `2,555.00 − (−85.00) = 2,640.00`; `Reason · Cash short · Kofi Ansah` |
| Resolution card | `Resolve as`: `Charged to the rider` (`Recover 85.00 from Kofi Ansah`), `Written off` (`Owner absorbs 85.00`), `Resolved` (`Corrected with evidence`); `Actor` `Auntie Akos · owner`; `Reason · required` `Owner accepts the loss` |
| Checks | `Check · −85.00 variance unchanged` `−85.00`; `Check · 2,555.00 accounted unchanged` `2,555.00` |
| Actions | `Open settlement` · `Open approvals`; note `Append-only decision · reason required · no silent netting` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Variance card | yes | `SettlementStore.Get` returns the posted settlement's `valueLoadedMinor` 264000, `cashMinor` 190000, `momoMinor` 47500, `creditMinor` 0, `unsoldMinor` 18000, `accountedMinor` 255500 and signed `varianceMinor` −8500 | present (contract) |
| Identity and reason | yes | settlement checks include `Check · 2,555.00 accounted − (−85.00) = 2,640.00 loaded`; `varianceReason` `cash_short`, `varianceLabel` `Cash short`, rider `Kofi Ansah` | present (contract) |
| Three resolutions | yes | `POST .../approvals/variance/T-1201-B/resolve` accepts `charged`, `written_off` (also `written off` / `written-off`) or `resolved`; invalid `422 Variance · resolution invalid`, missing `422 Variance · resolution required` | present (contract) |
| Actor and required reason | yes | requires owner `Settlement.Variance.Approve` + CSRF; reason required (`422 Variance · reason required`), optional note; stores actor/time and returns decision `AD-0002`-style document | present (contract) |
| Self-approval refused | no separate frame | when decision actor equals `settled_by`, returns `422 Approval · self approval` and writes no decision | present |
| Append-only and no netting | yes | `approval_decisions` triggers reject update/delete; decision keeps the signed variance and accounted amount unchanged; settlement projection moves to `variance approved` but `varianceMinor` stays −8500 and `accountedMinor` stays 255500; daily status becomes `variance approved` with the same signed variance | present (contract) |
| `Open settlement` / `Open approvals` | yes | `GET /settlement/trips/:tripNo` and `GET /approvals` are readable; interactive navigation is the UI slice | present (contract); UI deferred |
| Repeat resolution | no separate frame | a second resolution returns `409 Variance · already resolved`; a zero-variance settlement returns `422 Variance · not required` | present |

- **Missing:** none at W3-04 contract scope; interactive form controls are the
  UI slice.
- **Invented:** none. Resolution is an append-only decision row; it does not
  rewrite the settlement, create a money movement or net the variance away.

## Rework this forced

- Added the `Variance resolution` document frame to `06 Documents`, linked from
  the `03 Trip settlement` variance action, with three resolution choices,
  actor/reason, two no-netting checks and DOM frame height 764 (re-pinned
  heights).
- `ApprovalStore.ResolveVariance` refuses self-approval and duplicates, writes
  one append-only decision, and `ReadDecision` recomputes the variance/accounted
  checks; `SettlementStore` and `DispatchOpsStore` project `varianceDecisionNo`,
  `resolution`, `approvedBy`, `approvedAt` and status `variance approved`.
- `node scripts/smoke-approvals.mjs` proves `AD-0003` charged on `T-1201-A`,
  signed variance `−36.00` unchanged, accounted `264.00` unchanged, settlement
  status `variance approved`, daily status `variance approved`, and the repeat
  resolution refusal.
