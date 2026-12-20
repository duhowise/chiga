# 19 Rider variance — parity with `19 Rider variance` (frame 10044)

**Project:** Chiga · **Slice:** W3-03/W3-04 contract; W6-05 parity closure · **Scope:**
design-slice plus the settlement and approval read contract that supplies the
variance register; the interactive accountant screen remains the UI slice.

**Frames:** `19 Rider variance` (frame 10044; `designs/renders/19.png`)

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10044 — score 100, 0 findings; PNG `designs/renders/19.png` (2896 × 2208,
scale 2) exported and inspected 2026-12-18 for the W6-05 parity closure.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/dispatch/daily?date=`
(`Dispatch.Summary.Read`) carries per-trip rider, vehicle, loaded, accounted
and signed variance; `GET /api/v1/tenants/:tenant/settlement/trips/:tripNo`
carries the signed (`Settlement.Trips.Read`) variance, reason label and
approval decision; `GET /api/v1/tenants/:tenant/owner/money-view?date=` carries
the gross profit, rider variance and net profit positions. Rules in
`src/Chiga.Core/DispatchOpsStore.cs`, `SettlementStore.cs`,
`ApprovalStore.cs` and `FixtureStore.cs`; coverage in `SettlementTests`,
`ApprovalTests`, `DispatchOpsTests`, `ReportingTests` and the
`smoke-settlement.mjs`/`smoke-approvals.mjs`/`smoke-reporting.mjs` smokes.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Head | `Rider variance · 1 December 2026` · `1 December 2026 · 1 of 2 trips` · chip `−GH¢85.00 · 1 of 2 trips` |
| Rail | Accountant: `Rider variance` selected; `Money` / `Books` / `Tax` / `Read only` groups; footer `Not in this role · production · QA actions` |
| Trip table | Columns `Trip`, `Rider`, `Vehicle`, `Loaded`, `Accounted`, `Variance`, `Reason`, `Approved`; rows `T-1201-A` · `Musah Ibrahim` · `GT-4521-24` · `3,600.00` · `3,600.00` · `0.00` · `—` · `—`; `T-1201-B` · `Kofi Ansah` · `GT-8832-22` · `2,640.00` · `2,555.00` · `−85.00` · `Cash short` · `Auntie Akos 18:12`; foot `2 trips` · `2 riders` · `2 vehicles` · `6,240.00` · `6,155.00` · `−85.00` · `1 reason` |
| `By reason · GH¢` card | `Cash short · 1 trip` `−85.00`; `Cash over` `0.00`; `Unapproved` `0.00`; note `Approval · finance · case by case` |
| `Money · GH¢` card | `Gross profit` `3,036.80`; `Rider variance` `(85.00)`; `Net profit` `2,951.80`; note `Sign · negative rider owes factory` |

## Verdict

| Section / element | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, chip, rail | yes | frame words in the design; rail matches the accountant navigation in `app.js` | present (design) |
| Trip rows and foot | yes | `dispatch/daily` rows expose trip, rider, vehicle, loaded, accounted and signed variance; settlement detail exposes reason and approval decision; totals sum from the rows | present (contract) |
| `Reason` and `Approved` | yes | `varianceReason`/`varianceLabel` and append-only approval decision date/actor (`Auntie Akos 18:12`) come from the settlement and approval read; no second ledger | present (contract) |
| `By reason · GH¢` | yes | `varianceMinor` and `varianceLabel` aggregate the day's signed short/over and unapproved split; notes are frame specification | present (contract) |
| `Money · GH¢` | yes | owner money view / reporting projections carry gross profit, signed rider variance and net profit with the sign rule `negative · rider owes factory` | present (contract) |
| Links | yes | rows open `27 Settlement · T-1201-A` and `03 Trip settlement`; both targets exist as frames | present (design) |

- **Missing:** none at the W6-05 design-and-contract scope; the interactive
  accountant register is the UI slice.
- **Invented:** none. No extra column, filter, or action is drawn; the fixture
  day values match the Ashaiman Tuesday contract.
- **Rework:** the frame was exported at scale 2 and inspected for this closure
  (it had no earlier render/parity record); no frame text changed.
