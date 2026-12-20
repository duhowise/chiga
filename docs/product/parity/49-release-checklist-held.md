# 49 Release checklist · held — parity with `49 Release checklist · held` (frame 11672)

**Frames:** `49 Release checklist · held` (frame 11672; `designs/renders/49.png`)

**Project:** Chiga · **Slice:** W2-03 · **Scope:** design-slice plus the held
quarantine state, failing-gate snapshot and re-test/release path. Culture
readings/recall are W2-04; stock transfer is W2-06/W2-07; the screen is
deferred to the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11672 — score 100, 0 findings; PNG `designs/renders/49.png` (2432 × 2880,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/runs/:runNo/hold`,
`GET /api/v1/tenants/:tenant/production/runs/:runNo/release`,
`GET /api/v1/tenants/:tenant/production/runs/:runNo`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/release` and
`POST /api/v1/tenants/:tenant/production/runs/:runNo/reject` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`;
smoke `node scripts/smoke-qa.mjs`; unit tests `QaReleaseTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Release checklist · B-0412-A` · `Run R-0411 · machine M-01 · shift A · operator Yaw Mensah` · `12:26 · Auntie Akos` |
| Chips | `Run` `R-0411 · 495 produced · 6 rejected`; `Sample` `LAB-2026-1201-01 · taken 12:05`; `Status` `Held · turbidity 6.2 NTU` |
| Production | same card; `Rejected · seal leak` `6`; `Good bags` `489`; `Film g/bag` `61.62 · norm 60.00` |
| Valuation · GH¢ | `Good bags to stock` `489`; `Batch cost each` `5.60`; `Batch value` `2,738.40`; `Best before` `1 Mar 2027`; `Shelf life` `90 days`; `FEFO` `before B-0412-B` |
| Release gates · SACHET-01 | `Turbidity` `meter · sample 12:05` `≤ 5 NTU` `6.2 NTU` `fail`; other nine gates `pass`; foot `10 gates` · `sampled at 10 / 50 / 90 % of the run` · `9 pass · 1 fail` |
| Queued · after release | three pending culture tests with same due times; `3 queued` · `fails → recall` · `3 pending` |
| Actions | `Re-test turbidity` · `Open the batch · B-0412-A` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, chips and `Held · turbidity 6.2 NTU` | yes | `QaDecisionResponse.result/status = held`, `reasonCode = turbidity`, `reasonLabel = Turbidity`; checks snapshot holds the failing reading `6.2 NTU`; run status `held`; `GET /runs/:runNo/release` returns the held decision | present (contract) |
| Production and Valuation cards | yes | run fields and issue/cost lines are unchanged by hold; the stamped expiry from a prior release (or the run's existing expiry before release) is preserved on hold and reject | present (FEFO remains W2-04/W3-01) |
| Gate table with `6.2 NTU` / `fail` and `9 pass · 1 fail` | yes | hold accepts optional checks, validates unknown/block/duplicate and snapshots readings/verdicts; frame's 10 gates and 9/1 split are represented in the design identity and returned by `checks[]` | present |
| Queued culture rows and `fails → recall` | yes | culture tests are queued on the decision with `dueAt`; reading them and recalling on failure are W2-04 | present (contract: culture queue and recall raise W2-04) |
| `Re-test turbidity` | yes | release is allowed from `held` with a new passing checklist and sample; a new append-only decision supersedes the held one; the prior held decision remains in storage | present (contract); UI deferred |
| `Open the batch · B-0412-A` | yes | `GET /production/batches/:batchCode` (W2-04) opens the batch trace | present (contract) |
| Hold/reject refusals | yes | missing/unknown reason `QA hold · reason required` / `reason invalid`; invalid status `QA hold · status invalid`; rejected runs refuse release/hold/reject with `status invalid`; malformed `QA hold · unreadable`; `QA reject ·` mirrors hold with terminal `rejected` status | present |
| QA-only authority and no production post | yes | hold/release/reject require `Production.Releases.Manage` + CSRF; production roles cannot post QA (`403 Access · not permitted`); QA cannot post production runs or stage moves | present |

- **Missing (recorded, owning slice):** `Open the batch · B-0412-A` and batch
  traceability (W2-04); culture reading/recall (W2-04); stock transfer
  (W2-06/W2-07); interactive screen (UI slice).
- **Invented:** none. A hold is a new QA decision, never an edit of the prior
  checklist; `held` is the run's quarantine state, and no stock movement is
  fabricated before the stock ledger exists in W2-06/W2-07.

## Rework this forced

- Holding a `qa_hold` or `released` run with a failing gate leaves the run
  `held`, records the failing reading and reason label, preserves expiry, and
  appends a transition row.
- `ReleaseRun` accepts `held` as a lawful pre-state; the costing smoke and
  `QaReleaseTests` prove hold → release → hold → reject and the resulting
  append-only transition history (`6` production rows plus QA decisions).
- W2-03 design verification checks the exact `9 pass · 1 fail` split of the
  held frame, the five hold reason chips and the two held actions; `49.png` was
  re-exported at scale 2 and inspected 2026-12-17.

## Observed

- `dotnet test Chiga.slnx --no-restore` → 73 passed; hold/release/reject chain,
  reason refusals and label snapshots are covered by `QaReleaseTests`.
- `node scripts/smoke-qa.mjs` → `QA SMOKE PASS`; held status, reason label,
  rejected state and QA transition refusals exercised over HTTP.
- `python3 docs/product/parity` records updated with `37-release-checklist.md`
  and `92`/`93` QC spec parity.
- **W2-04 continuation:** the released batch snapshot now exists and
  `GET /production/batches/:batchCode` opens its trace, so `Open the batch ·
  B-0412-A` has a contract target; culture reading and recall close remain
  W2-04/W2-05.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
