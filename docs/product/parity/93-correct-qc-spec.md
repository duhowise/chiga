# 93 Correct a QC spec — parity with `93 Correct a QC spec` (frame 15102)

**Frames:** `93 Correct a QC spec` (frame 15102; `designs/renders/93.png`)

**Project:** Chiga · **Slice:** W2-03 · **Scope:** design-slice plus the
whole-test-set QC spec correction contract, required correction note and
signed-decision snapshot. The interactive form is deferred to the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 15102 — score 100, 0 findings; PNG `designs/renders/93.png` (2432 × 2056,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/production/qc-specs/:id` and
`POST /api/v1/tenants/:tenant/production/qc-specs/:id/corrections` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/QcSpecStore.cs`;
smoke `node scripts/smoke-qa.mjs`; unit tests `QaReleaseTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Correct a QC spec` · `QA · 1 December 2026 · draft` · `Draft · nothing changed` |
| Banner | `DRAFT` · `On submit · SACHET-01 · 2 tests` |
| Spec | `Spec`; `Spec` `SACHET-01 · Sachet 500 ml`; `Product` `SACHET-500 · Sachet 500 ml`; `Code` `SACHET-01`; `Name` `Sachet 500 ml QC spec` |
| Tests | `Tests` · `Add test`; columns `Code`, `Name`, `Method and sample`, `Limit`, `Block`, `Incubation`; rows `fill_volume` `Fill volume` … `Gate` `—`; `total_coliform` `Total coliform` … `Micro` `24 h`; foot `2 tests` · `1 gate` · `1 queued`; `Remove` |
| Correction | `Correction`; `Note` `Seasonal turbidity checks added` |
| Actions | `Correct the spec` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, draft chip and banner | yes | correction returns `200 QcSpecResponse` with `correctionNote` and `correctedAt`, leaving the product/code/name intact | present (contract) |
| `Spec` controls (spec/product/code/name) | yes | `GET /production/qc-specs`/`:id` provides the selected spec; correction request replaces `tests[]` only and keeps identity fields read-only | present (contract) |
| `Tests` whole-set replacement | yes | request `tests[]` replaces the entire ordered test set; validation runs before any delete/insert, so a refusal leaves the old set intact | present |
| Gate/culture rules | yes | same gate/culture/incubation/duplicate rules as `92`; `QC spec · tests required`, `gate required`, `test duplicate`, `test incubation required/not allowed` | present |
| `Correction` note | yes | required non-blank `note`, max 500 (`QC spec · correction note required`/`too long`); stored as `correctionNote` with `correctedAt` | present |
| `Correct the spec` / `Cancel` | yes | `POST /production/qc-specs/:id/corrections`, `Production.Releases.Manage` + CSRF, `200 QcSpecResponse`; malformed `QC spec · unreadable`; unknown id `404 QC spec · not found`; owner/supervisor `403`; `Cancel` navigation only | present (contract); UI deferred |
| `Spec` selection | yes | frame draws one spec; API supports selecting any spec by id and shows its own tests; a spec without a product is refused at create | present (contract) |
| Signed decision snapshot | yes | a release already signed keeps the name, method and limit it was judged on; correction changes current spec only; smoke/tests prove `500 ± 10 ml` remains on the release after correction to `500 ± 5 ml` | present |

- **Missing (recorded, owning slice):** interactive form (UI slice); release
  queue screen (UI slice).
- **Invented:** none. A correction is one document, not an in-place edit of
  some tests; the note is the audit fact behind the change, and old QA
  decisions are never rewritten.

## Rework this forced

- `QcSpecStore.Correct` validates the note and full test set before updating the
  spec header, deleting old tests and inserting the new ordered set; a failed
  correction leaves both header and tests untouched.
- `ProductionStore.ReleaseRun` copies the spec code/name and every selected
  test's name/method/limit into `production_qa_checks`; `ReadDecision` reads the
  snapshot, never the live spec, so reprinting a signed sheet is stable.
- W2-03 design verification checks the correction fields (`Spec`, `Product`,
  `Code`, `Name`), note value, test footer and actions; `93.png` was
  re-exported at scale 2 and inspected 2026-12-17.

## Observed

- `dotnet test Chiga.slnx --no-restore` → 73 passed; correction note, missing
  spec, validation and snapshot tests pass.
- `node scripts/smoke-qa.mjs` → `QA SMOKE PASS`; correction after release
  changes the current spec to `500 ± 5 ml` while the signed decision keeps
  `500 ± 10 ml`; missing note is `422 QC spec · correction note required`.
- `python3 scripts/copy-audit.py` → 376 state words · 48 refusal literals · 0
  findings.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
