# 61 Recall · notices — parity with `61 Recall · notices` (frame 12620)

**Frames:** `61 Recall · notices` (frame 12620; `designs/renders/61.png`)

**Project:** Chiga · **Slice:** W2-04 · **Scope:** design-slice plus the recall
notice register, customer-wide conversational cover, recovery outcomes and
refusals. Recovery close, customer credit/refund, loss at cost and the
day-close blocker are W2-05; the interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10523 (page `06 Documents`, 1216 × 600 logical); PNG
`designs/renders/61.png` (2432 × 1200, scale 2) re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/production/recalls/:recallNo/notices`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
smoke `node scripts/smoke-batch.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Recall · notices` · `RC-0001 · B-0412-A · 2 stops to tell` · chip `As at 2 December 2026 · 17 told` |
| Report bar | `Recall` `RC-0001`; `Register` `19 stops · 459 bags`; `Status` `Open · 2 pending` |
| Table | columns `Stop · Customer · Bags · Told · Recovery · Action`; rows `3` `Kiosk Ama` `20` `not yet` `—` `record the call`; `8` `Alhaji Fuseini` `25` `not yet` `—` `record the call`; footer `19 stops` · `459` · `17 told · 2 pending` · `0 returned` |
| Checks | `Check · 17 told + 2 pending = 19 stops` → `19`; `Check · 414 told bags + 45 pending bags = 459 delivered` → `459` |
| Action | `Back to the recall` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, subtitle, as-of chip | yes | `RecallNoticesResponse` returns `recallNo`, `batchCode`, `asOfDate`, `pending`, `told`; a UI renders `n stops to tell` from `pending`; date counts are the store clock's date | present (contract) |
| Report bar Recall, Register, Status | yes | response returns `stops`, `bags`, `told`, `unreachable`, `pending`, `returnedBags`, `writtenOffBags`; Status is open while pending > 0 | present (contract) |
| Table columns and row values | yes | register rows carry `stopId`, `tripNo`, `stopSeq`, `customerCode`, `customerName`, `phone`, `bags`, `state`, `action`, `returnedBags`, `writtenOffBags`, latest note/actor/time | present |
| Pending rows drawn | yes | `GET` returns the whole register in trip/stop order; the UI slice filters rows whose state is `not yet`/`no phone` (the frame draws the work left); the smoke register has 4 stops and pending subset verified | present (contract; UI filter deferred) |
| `not yet` / `record the call` | yes | state is `not yet` and action `record the call` when the customer master has a phone; the smoke proves two C-014 stops and the C-002 stop | present |
| `no phone` / `record the visit` divergence | yes | where the customer master has no phone (e.g. C-004), state is `no phone` and action is `record the visit`; recorded as a deliberate divergence (the row cannot promise a call) | present (documented) |
| Footer `19 stops`, bags, told/pending, returned | yes | totals computed from all register rows, never only displayed rows: `stops`, `bags`, `told/pending`, `returnedBags` | present |
| Checks | yes | `Check · 17 told + 2 pending = 19 stops` (or adds `+ n unreachable` when present) and `Check · 414 told bags + 45 pending bags = 459 delivered`; values and holds computed from the register | present |
| `Back to the recall` | yes | recall document is readable at `GET /production/recalls/:recallNo`; navigation is UI slice | present (contract); UI deferred |
| Writing notices (`POST`) | frame draws rows | `POST .../notices` takes `{ stopId, outcome, bags, note }`; `told`/`unreachable` cover every stop of that customer in the recall and forbid bags; `returned`/`written_off` require positive bags ≤ remaining delivered bags; refusals return `Recall notice · outcome required/invalid`, `stop required/unknown`, `bags not allowed/required/invalid/exceed`, `note too long`, `recall closed`, malformed 400 | present (contract); UI deferred |
| Role, CSRF and missing state | yes | reads require `Production.Batches.Read`; writes require `Production.Releases.Manage` + CSRF; owner/supervisor writes 403; anonymous 401; missing recall 404 `Recall · not found` | present |

- **Missing (recorded, owning slice):** interactive notice register and the
  filtered pending-row view (UI slice); `Back to the recall` navigation (UI
  slice); recall recovery close/credit (W2-05).
- **Invented:** none. The register is built from `delivered` batch allocation
  rows; a stop with no notice is rendered `not yet`/`no phone` rather than
  stored as a pending status. `no phone`/`record the visit` is a recorded
  divergence for stops without a customer number. Recovery outcomes and
  `returned` counts are frame words (`0 returned`) and supported now; the
  frame's specific 19-stop/17-told/2-pending data is the Ashaiman fixture,
  while runtime smoke exercises the same register rules with 4 stops.

## Rework this forced

- `BatchStore.BuildRegister` reads delivered allocations, notice acts and
  customer phone; it computes each stop's state/action, latest conversational
  outcome (`told`/`unreachable`), returned and written-off sums, and totals.
- `RecordNotice` makes `told`/`unreachable` cover all delivered stops of the
  same customer in the recall (one call answers two deliveries), forbids bags
  on conversational acts, and validates settlement bags against remaining
  delivered bags; refused acts append nothing.
- `BatchRecallTests` proves four-stop register ordering, `not yet`/`no phone`,
  customer-wide told cover, unreachable term in the check, returned and
  written-off recovery, recall strip `60 + 50 + 349 = 459 delivered`,
  `bags exceed`/`bags required`/`bags invalid`/`bags not allowed`/`note too
  long`/`stop unknown` refusals, and no notice append on refusal.
- `scripts/smoke-batch.mjs` exercises the same through workerd, including
  `told` → `unreachable` → `returned 60` → `written_off 50`, and verifies the
  recall summary `customerReturns 60`, `writtenOff 50`, `withCustomers 349`.
- W2-04 checks assert the frame's exact notice columns, two pending rows,
  totals, check labels and action (441 identities); `61.png` exported at scale
  2 and inspected 2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (441 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 78 passed.
- `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS`; initial register
  `4 stops · 459 bags · 0 told · 4 pending`, checks
  `Check · 0 told + 4 pending = 4 stops` and
  `Check · 0 told bags + 459 pending bags = 459 delivered`; after told on a
  C-014 stop both C-014 stops are told; after unreachable on C-002 the check
  reads `Check · 2 told + 1 unreachable + 1 pending = 4 stops`; after 60
  returned and 50 written off the recall strip check is
  `Check · 60 + 50 + 349 = 459 delivered`; fresh-shop health `12/0 · 47 tables
  · 476 KB`.
- `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals · 0
  findings`.

## Continuation — W2-05 (2026-12-17)

Recovery close and customer credit are delivered: `POST .../recalls/:recallNo/close`
requires zero pending stops and settled bags equal to delivered bags, and
`POST .../recalls/:recallNo/credit` posts append-only credit-note/refund rows
from the settled register. Migration `0013 recall credits` adds append-only
triggers on `production_recall_notices`; notice writes after close are refused
with `422 Recall notice · recall closed`. A closed recall raised on the day
with settled bags and no credit blocks day close with `recall_credit_missing`
until credited. See `62-recall-rc-0001-closed.md` and
`77-recall-rc-0001-credited.md`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
