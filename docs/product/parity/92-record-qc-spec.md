# 92 Record a QC spec — parity with `92 Record a QC spec` (frame 13516)

**Frames:** `92 Record a QC spec` (frame 13516; `designs/renders/92.png`)

**Project:** Chiga · **Slice:** W2-03 · **Scope:** design-slice plus the
per-product QC spec create/list/get contract and its gate/culture test rules.
The interactive form is deferred to the UI slice. A spec is current
configuration; a signed release snapshots its own copy.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 13516 — score 100, 0 findings; PNG `designs/renders/92.png` (2432 × 1608,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/production/qc-specs`
and `GET /api/v1/tenants/:tenant/production/qc-specs/:id` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/QcSpecStore.cs`;
smoke `node scripts/smoke-qa.mjs`; unit tests `QaReleaseTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Record a QC spec` · `QA · 1 December 2026 · draft` · `Draft · nothing posted` |
| Banner | `DRAFT` · `On submit · SACHET-01 · Sachet 500 ml QC spec` |
| Spec | `Spec`; `Product` `SACHET-500 · Sachet 500 ml`; `Code` `SACHET-01`; `Name` `Sachet 500 ml QC spec` |
| Tests | `Tests` · `Add test`; columns `Code`, `Name`, `Method and sample`, `Limit`, `Block`, `Incubation`; rows `fill_volume` `Fill volume` `gravimetric · 10 bags at 10/50/90 %` `500 ± 10 ml` `Gate` `—`; `total_coliform` `Total coliform` `pour plate · 22 °C` `0 cfu / 100 ml` `Micro` `24 h`; foot `2 tests` · `1 gate` · `1 queued`; `Remove` |
| Actions | `Record the spec` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, draft chip and banner | yes | create returns `201 QcSpecResponse` with product/display code/name; no partial write on a refusal | present (contract) |
| `Spec` controls: product, code, name | yes | request `{ productSku, code, name, tests[] }`; product must exist in `configuration_products` (`404 QC spec · product not found`); one spec per product (`409 QC spec · exists`) | present (contract) |
| `Tests` editor columns | yes | ordered `tests[]` with `code`, `name`, `method`, `limit`, `block` (`gate`/`micro`), `incubationHours`; each test is snapshotted into the spec response | present |
| Gate/micro rules | yes | at least one test and one gate (`QC spec · tests required`/`gate required`); duplicate codes refused (`test duplicate`); culture tests require positive hours (`test incubation required`); gates must not carry hours (`test incubation not allowed`) | present |
| Footer `2 tests · 1 gate · 1 queued` | yes | response tests carry block/incubation; smoke verifies 13 fixture tests with 10 gates and 3 queued cultures, first culture 24 h, heterotroph 72 h | present (UI computes counts) |
| `Add test` / `Remove` | yes | whole ordered test set is posted; `Remove` disabled on one row is UI behaviour; server accepts one or more tests | present (contract); UI deferred |
| `Record the spec` / `Cancel` | yes | `POST /production/qc-specs`, `Production.Releases.Manage` + CSRF, `201 QcSpecResponse`; production/owner/supervisor `403 Access · not permitted`; anonymous `401 Session · signed out`; malformed body `400 QC spec · unreadable` | present (contract); UI deferred |
| `Product` live choice | yes | product select and banner show the live product (`SACHET-BAG` in Chiga smoke vs frame example `SACHET-500`); the frame's words are the layout example, not a compiled product | divergence kept (live data) |
| Shared states | no separate frame | `QC spec ·` field/rule refusal words, `QC spec · unreadable`, `QC spec · not found`, `QC spec · exists`, `QC spec · product not found`, and permission/CSRF refusals | present |

- **Missing (recorded, owning slice):** interactive form (UI slice); culture
  readings after release (W2-04).
- **Invented:** none. The spec is shop data; no limit, method, incubation or
  sample plan is compiled into the service. Correcting a spec is a separate
  whole-document path (`93 Correct a QC spec`), never a half-old test set.

## Rework this forced

- `QcSpecStore.Create` validates product, code (max 64), name (max 200), test
  code/name/method/limit lengths, block, incubation and gate presence before
  inserting the spec and ordered tests; a refusal writes no rows.
- A product may have only one spec; the duplicate refusal names the existing
  code in operator copy (`QC spec · exists`), while another product has its own
  spec.
- W2-03 design verification checks the six test columns, two sample rows, gate
  /queued footer split, `24 h` culture incubation, correction note and actions;
  `92.png` was re-exported at scale 2 and inspected 2026-12-17.

## Observed

- `dotnet test Chiga.slnx --no-restore` → 73 passed; `QaReleaseTests` covers
  every QC spec validation refusal and whole-set correction.
- `node scripts/smoke-qa.mjs` → `QA SMOKE PASS`; QA creates the 13-test
  `SACHET-01` spec over HTTP, duplicate product is refused, list/get work and
  owner/supervisor writes are refused `403`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
