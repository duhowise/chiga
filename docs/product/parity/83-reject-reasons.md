# 83 Reject reasons — parity with `83 Reject reasons` (frame 13706)

**Frames:** `83 Reject reasons` (frame 13706; `designs/renders/83.png`)

**Project:** Chiga · **Slice:** W2-02 · **Scope:** design-slice plus the fixed
reject-reason vocabulary, label rename and run reject snapshot contract. QA
release is owned by W2-03.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 13706 — score 100, 0 findings; PNG `designs/renders/83.png` (2432 × 1368,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/production/reject-reasons`,
`PUT /api/v1/tenants/:tenant/production/reject-reasons/:code`,
`GET`/`POST /api/v1/tenants/:tenant/production/runs` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`;
smoke `node scripts/smoke-costing.mjs`; unit tests `ProductionCostingTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Reject reasons` · `Production · configured reasons` · chip `4 codes` |
| Codes table | `Codes`; columns `Code`, `Label`, `Counts as loss`, `Action`; rows `seal_leak` `Seal leak` `Yes` `Save`, `underfill` `Underfill` `Yes` `Save`, `puncture` `Puncture` `Yes` `Save`, `other` `Other` `Yes` `Save` |
| Footer | `4 codes` · `4 labels` · `4 count as loss` |
| Action | `Back to the run` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, subtitle and `4 codes` chip | yes | `GET /production/reject-reasons` returns `{ items, total, countAsLoss }`; the four fixed codes are lazily seeded on first read and always returned in fixed order `seal_leak`, `underfill`, `puncture`, `other` | present |
| Codes table fixed codes | yes | code is the immutable key (`seal_leak`, `underfill`, `puncture`, `other`); no create/delete route | present |
| `Label` editable shop data | yes | `PUT /production/reject-reasons/:code` updates `label` (max 200; `Reject reason · label required` / `label too long`); `Reject reason · not found` for an unknown code | present (contract) |
| `Counts as loss` | yes | `countsAsLoss` boolean persisted; list returns the count of loss reasons; defaults are all `true` | present (contract) |
| `Save` per row | yes | `PUT` requires `Production.Runs.Write` + CSRF; returns `RejectReasonResponse`; owner without that write grant is refused `403 Access · not permitted` | present (contract); UI deferred |
| Footer counts | yes | list `total` (4) and `countAsLoss` are computed from stored rows; `4 labels` is the four configured fixed codes | present |
| `Back to the run` | yes | back navigation to the run form; no server write | present (design) |
| Shared states | no separate frame | `Reject reason · unreadable` (`400`); `Reject reason · label required`, `label too long` (`422`); `Reject reason · not found` (`404`); anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted` | present |
| Run reject lines | yes (source: `06`/`22` `Rejected · underfill` / `Rejected · seal leak`) | a run with `bagsRejected > 0` requires reason-coded lines summing to `bagsRejected`; a zero-reject run with lines is refused `Run · rejects disagree`; unknown code, invalid bags, overlong note and missing lines are refused; each stored reject snapshots `code`, `label`, `bags`, `note` | present |

- **Missing (recorded, owning slice):** the interactive reject-reasons screen
  and the run form's reject controls are deferred to the UI slice; QA
  release/hold and released state are present in `37`/`49` and `smoke-qa.mjs`.
- **Invented:** none. The four reject codes are the fixed vocabulary named by
  the frame; labels are shop data and are snapshotted onto posted runs so a
  later rename never rewrites history. There is no separate reject ledger.
- **Divergence kept:** frame 83 draws all four codes already configured with
  `Save`; Chiga seeds those four defaults on first read, so every row uses
  `PUT` and the frame's configured state is the first state. No `POST` create
  path is added because the code list is fixed by the frame and the W2-02
  scope is vocabulary plus rename.

## Rework this forced

- `ProductionStore` lazily seeds `production_reject_reasons` with the four
  fixed codes and default labels; list order is fixed, never dependent on
  SQLite collation.
- Run creation validates reject lines before writing the run. A rejection
  without a reason is refused (`422 Run · reject reason required`), a mismatch
  between line bags and `bagsRejected` is refused (`Run · rejects disagree`),
  unknown codes are refused (`Run · reject reason unknown`), and each stored
  line snapshots the label at submit time.
- Renaming a reason changes future runs only; a posted run keeps its snapshot,
  which the costing smoke proves by relabeling `underfill` → `Short fill`,
  reading `R-0412` as `Underfill`, creating `R-0413` as `Short fill`, and
  restoring the default while `R-0413` keeps its snapshot.
- W2-02 added the reject-reason design verification identities (395 total),
  including the four columns, four rows, footer and back action; frame geometry
  and text did not change, and `83.png`, `06.png` and `22.png` were re-exported
  at scale 2 and inspected 2026-12-17.

## Observed

- `dotnet test Chiga.slnx --no-restore` → 68 passed.
- `node scripts/smoke-costing.mjs` → `COSTING SMOKE PASS`; default four codes
  returned, relabel/snapshot/refusals exercised, and schema measured
  `10 applied · 0 pending · 39 tables · 380 KB` on the fresh costing shop.
- `python3 scripts/copy-audit.py` → 322 state words · 45 refusal literals · 0
  findings.
