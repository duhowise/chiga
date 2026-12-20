# 54 Recall · RC-0002 — parity with `54 Recall · RC-0002` (frame 12546)

**Frames:** `54 Recall · RC-0002` (frame 12546; `designs/renders/54.png`)

**Project:** Chiga · **Slice:** W2-04 · **Scope:** design-slice plus the second
batch's recall, its own custody partition and value identity. Recall close and
customer credit are W2-05; the stock position is W2-06/W2-07; the interactive
screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10449 (page `06 Documents`, 1216 × 704 logical); PNG
`designs/renders/54.png` (2432 × 1408, scale 2) re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/batches/:batchCode/recalls`
and `GET /api/v1/tenants/:tenant/production/recalls/:recallNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
smoke `node scripts/smoke-batch.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Recall · RC-0002` · `B-0412-B · 489 good bags · raised 2 December 2026` · `Raised 10:12 · Auntie Akos` |
| Report bar | `Batch` `B-0412-B · expires 1 Mar 2027`; `Reason` `Customer complaint`; `Status` `Open · 489 bags` |
| Custody table | columns `Custody · Bags · Value at cost · Action · Stock movement`; rows `Delivered to customers` `16` `92.80` `notify the stop` `no`; `In the depot` `473` `2,743.40` `quarantine` `yes · zero delta`; `On a vehicle` `0` `0.00` `—` `no`; `Already quarantined` `0` `0.00` `—` `no`; footer `489 bags` · `489` · `2,836.20` · `1 quarantine` · `1 movement` |
| Checks | `Check · 16 + 473 = 489 good bags` → `489`; `Check · 489 bags × 5.80 = 2,836.20` → `2,836.20` |
| Actions | `Open the batch` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, batch, expiry, actor, reason | yes | `RecallResponse` returns `RC-0002`, `B-0412-B`, batch expiry, `reason: Customer complaint`, `raisedBy`, `raisedOn`/`raisedAt`; number is sequential per tenant | present (contract) |
| Status | yes | `status: open`, `goodBags: 489`; UI renders `Open · 489 bags` | present |
| Custody rows, values and footer | yes | `BatchStore.RaiseRecall` snapshots its **own** partition: delivered 16, depot 473, vehicle 0, quarantined 0, wasted 0; values use B's own CPGB 580: 9,280 / 274,340 / 0 / 0 minor, total 283,620 (`2,836.20`); quarantine action count 1, movement count 1 | present |
| Checks and value identity | yes | exact checks `Check · 16 + 473 = 489 good bags` and `Check · 489 bags × 5.80 = 2,836.20`; `valueMinor = goodBags × CPGB` and equals the sum of custody row values | present |
| `Open the batch` | yes | `GET /production/batches/B-0412-B` returns the trace with embedded recall; navigation is UI slice | present (contract); UI deferred |
| `Open the stock position` | yes | `GET /stock/position` (W2-06/W2-07) reads the stock lanes and quarantine custody | present (contract) |
| Role, CSRF and refusal gates | yes | recall raise requires `Production.Releases.Manage` + CSRF; missing batch 404; duplicate 409; non-released run 422 | present |

- **Missing (recorded, owning slice):** `Open the stock position` and stock
  custody (W2-06/W2-07); interactive screen (UI slice). No `Notify the stops`
  or `Close the recall` action is drawn on this frame; the recall contract
  still supports notices and W2-05 close for API/UI slices.
- **Invented:** none. The frame proves the recall must never reuse another
  batch's custody figures; every row is computed and snapshot from B's own
  good bags and CPGB.

## Rework this forced

- `BatchStore.RaiseRecall` computes custody from the batch's own allocations
  and snapshots CPGB/currency from its `production_batches` row, so B's recall
  is 16/473 at CPGB 580, never A's 459/30 at 560.
- `BatchRecallTests.Recall_Rows_Value_Each_Batch_At_Its_Own_Cost_And_Carry_Wasted_When_Present`
  releases `B-0412-B` with a different cost line (CPGB 580), allocates 16
  delivered, raises `RC-0002`, and asserts `283,620`, `92.80` and
  `2,743.40`, plus both check labels.
- `scripts/smoke-batch.mjs` creates and releases a second batch `B-0412-B` at
  CPGB 580, allocates 16 delivered to `T-1201-B`, raises `RC-0002` and proves
  `Check · 16 + 473 = 489 good bags` and `Check · 489 bags × 5.80 = 2,836.20`.
- W2-04 checks assert the frame's recall B rows, values, quarantine/movement
  counts and actions (441 identities); `54.png` exported at scale 2 and
  inspected 2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (441 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 78 passed.
- `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS`; `RC-0002` good 489,
  delivered 16, depot 473, CPGB 580, value 283,620, checks
  `Check · 16 + 473 = 489 good bags` and
  `Check · 489 bags × 5.80 = 2,836.20`; fresh-shop health `12/0 · 47 tables ·
  476 KB`.
- `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals · 0
  findings`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
